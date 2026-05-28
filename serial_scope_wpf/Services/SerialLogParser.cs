using System.IO;
using System.Text.RegularExpressions;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 简化的串口日志解析器（从 ProtocolTest 迁移的最小实现）
    /// 供回放服务使用：ParseLogFile 返回 SerialFrame 列表
    /// 支持 Hex 帧（55 AA 开头）和 AT 文本帧（+CMD:params 或 AT+CMD 格式）
    /// </summary>
    public class SerialLogParser
    {
        // 兼容单串口 (TX|RX) 和双串口 (CH1|CH2) 两种日志格式
        private readonly Regex _frameRegex = new Regex(@"(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}) - (TX|RX|CH1|CH2) (.+)");
        // 仅匹配时间戳前缀，用于快速提取首尾时间（不解析协议内容）
        private readonly Regex _timestampRegex = new Regex(@"^(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}) - ");
        // 快速匹配方向标识，用于检测日志类型
        private static readonly Regex _directionRegex = new Regex(@"\d{3} - (TX|RX|CH1|CH2) ");

        // AT 上报/响应匹配：+CMD_NAME:param1,param2,...  或  +CMD_NAME（无参数）
        private static readonly Regex _atResponseRegex = new Regex(@"^\+([A-Za-z_][A-Za-z0-9_]*)(?::(.*))?$");
        // AT 发送命令匹配：AT+CMD_NAME=params 或 AT+CMD_NAME? 或 AT+CMD_NAME
        private static readonly Regex _atCommandRegex = new Regex(@"^AT\+([A-Za-z_][A-Za-z0-9_]*)(?:[=?](.*))?$");

        /// <summary>日志类型枚举</summary>
        public enum LogType
        {
            /// <summary>未知（无法识别）</summary>
            Unknown,
            /// <summary>单串口模式日志（TX/RX）</summary>
            SingleSerial,
            /// <summary>双串口监听模式日志（CH1/CH2）</summary>
            DualMonitor
        }

        /// <summary>
        /// 快速检测日志文件类型（单串口 or 双串口）
        /// 只读取文件前 20 行即可判断，毫秒级完成
        /// </summary>
        public LogType DetectLogType(string filePath)
        {
            if (!File.Exists(filePath)) return LogType.Unknown;

            try
            {
                int lineCount = 0;
                foreach (var line in File.ReadLines(filePath))
                {
                    if (++lineCount > 20) break;  // 最多扫描前 20 行

                    var m = _directionRegex.Match(line);
                    if (!m.Success) continue;

                    var dir = m.Groups[1].Value;
                    if (dir == "CH1" || dir == "CH2") return LogType.DualMonitor;
                    if (dir == "TX" || dir == "RX") return LogType.SingleSerial;
                }
            }
            catch { }

            return LogType.Unknown;
        }

        /// <summary>
        /// 快速读取日志文件的首帧和末帧时间戳，不全量解析内容
        /// 只从文件头部和尾部各采样少量行，毫秒级完成
        /// </summary>
        public (DateTime? First, DateTime? Last) GetFirstLastTimestamp(string filePath)
        {
            if (!File.Exists(filePath))
                return (null, null);

            DateTime? first = null;
            DateTime? last = null;

            // 从文件头读取第一个有效时间戳（通常前几行即可）
            foreach (var line in File.ReadLines(filePath))
            {
                var m = _timestampRegex.Match(line);
                if (m.Success && DateTime.TryParse(m.Groups[1].Value, out var ts))
                {
                    first = ts;
                    break;
                }
            }

            // 从文件尾部读取最后一个有效时间戳
            // 读取文件末尾的字节块，逆向查找有效行
            try
            {
                const int TailBytes = 8192; // 尾部8KB足够覆盖多行
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                long fileLen = fs.Length;
                long readStart = Math.Max(0, fileLen - TailBytes);
                fs.Seek(readStart, SeekOrigin.Begin);
                byte[] buffer = new byte[fileLen - readStart];
                fs.ReadExactly(buffer, 0, buffer.Length);

                string tail = System.Text.Encoding.UTF8.GetString(buffer);
                // 按行分割后从后向前查找
                var lines = tail.Split('\n');
                for (int i = lines.Length - 1; i >= 0; i--)
                {
                    var m = _timestampRegex.Match(lines[i].TrimEnd('\r'));
                    if (m.Success && DateTime.TryParse(m.Groups[1].Value, out var ts))
                    {
                        last = ts;
                        break;
                    }
                }
            }
            catch
            {
                // 尾部读取失败时退回全扫描方式（不常见）
            }

            // 如果尾部读取未命中（极小文件），last 退回到 first
            last ??= first;

            return (first, last);
        }

        public List<SerialFrame> ParseLogFile(string filePath)
        {
            var frames = new List<SerialFrame>();

            foreach (var line in File.ReadLines(filePath))
            {
                var frame = ParseLine(line);
                if (frame != null)
                {
                    frames.Add(frame);
                }
            }

            return frames;
        }

        /// <summary>
        /// 解析单行日志（用于分段回放）
        /// </summary>
        public bool TryParseLine(string line, out SerialFrame? frame)
        {
            frame = ParseLine(line);
            return frame != null;
        }

        private SerialFrame? ParseLine(string line)
        {
            var match = _frameRegex.Match(line);
            if (!match.Success)
                return null;

            var timestamp = DateTime.Parse(match.Groups[1].Value);
            var direction = match.Groups[2].Value;
            var payload = match.Groups[3].Value;

            // 根据方向标识设置通道号：CH1=1, CH2=2, TX/RX=0（单串口）
            int channel = direction switch
            {
                "CH1" => 1,
                "CH2" => 2,
                _ => 0
            };

            // 先尝试 AT 文本帧解析（+CMD:params 或 AT+CMD=params）
            var atFrame = TryParseAtLine(payload, timestamp, direction, channel);
            if (atFrame != null)
                return atFrame;

            // 再尝试 Hex 帧解析（55 AA 开头的二进制帧）
            var bytes = ParseHexData(payload);
            if (bytes == null || bytes.Length < 4) return null;
            if (bytes[0] != 0x55 || bytes[1] != 0xAA) return null;

            var frame = new SerialFrame
            {
                Timestamp = timestamp,
                Direction = direction,
                RawData = bytes,
                Channel = channel
            };

            if (!TryParseProtocolYamlFormat(frame)) return null;
            return frame;
        }

        /// <summary>
        /// 尝试将 payload 解析为 AT 文本帧
        /// 支持格式：
        ///   "+WS_DATA:0,4,test"     → CmdName=WS_DATA, AtParams=["0","4","test"]
        ///   "+BLEADDR:24:0a:c4:..."  → CmdName=BLEADDR, AtParams=["24:0a:c4:..."]（冒号后整体作为单参数由信号映射决定拆分）
        ///   "AT+CWMODE=1"            → CmdName=CWMODE, AtParams=["1"]
        ///   "AT+RESTORE"             → CmdName=RESTORE, AtParams=[]
        ///   "OK"                     → 跳过（不生成帧）
        /// </summary>
        private SerialFrame? TryParseAtLine(string payload, DateTime timestamp, string direction, int channel)
        {
            // 跳过纯状态响应（OK / ERROR / FAIL 等）
            var trimmed = payload.Trim();
            if (string.IsNullOrEmpty(trimmed)) return null;
            if (trimmed == "OK" || trimmed == "ERROR" || trimmed == "FAIL" || trimmed == "SEND OK" || trimmed == "SEND FAIL")
                return null;

            string? cmdName = null;
            string? paramsPart = null;

            // 匹配 +CMD_NAME:params（上报/响应格式）
            var atRespMatch = _atResponseRegex.Match(trimmed);
            if (atRespMatch.Success)
            {
                cmdName = atRespMatch.Groups[1].Value;
                paramsPart = atRespMatch.Groups[2].Success ? atRespMatch.Groups[2].Value : null;
            }
            else
            {
                // 匹配 AT+CMD_NAME=params 或 AT+CMD_NAME? 或 AT+CMD_NAME（发送命令格式）
                var atCmdMatch = _atCommandRegex.Match(trimmed);
                if (atCmdMatch.Success)
                {
                    cmdName = atCmdMatch.Groups[1].Value;
                    paramsPart = atCmdMatch.Groups[2].Success ? atCmdMatch.Groups[2].Value : null;
                }
            }

            if (cmdName == null) return null;

            // 解析参数列表：按逗号分隔（注意：参数内部可能包含引号包裹的字符串）
            string[] atParams;
            if (string.IsNullOrEmpty(paramsPart))
            {
                atParams = Array.Empty<string>();
            }
            else
            {
                atParams = SplitAtParams(paramsPart);
            }

            // 将 AT 原始文本编码为 RawData（用于 Trace 显示和日志兼容）
            var rawBytes = System.Text.Encoding.UTF8.GetBytes(trimmed);

            return new SerialFrame
            {
                Timestamp = timestamp,
                Direction = direction,
                RawData = rawBytes,
                Channel = channel,
                CmdName = cmdName,
                AtParams = atParams,
                AtRawLine = trimmed,
                // AT 帧的 Data 和 Cmd 置空/默认，下游通过 IsAtFrame 判断走 AT 解码路径
                Data = rawBytes,
                Length = (ushort)rawBytes.Length,
                Cmd = 0
            };
        }

        /// <summary>
        /// 智能分割 AT 参数：按逗号分隔，但尊重双引号包裹的字符串
        /// 例如: "0,4,\"hello,world\"" → ["0", "4", "hello,world"]
        /// </summary>
        private static string[] SplitAtParams(string paramsPart)
        {
            var result = new List<string>();
            bool inQuote = false;
            int start = 0;

            for (int i = 0; i < paramsPart.Length; i++)
            {
                char c = paramsPart[i];
                if (c == '"')
                {
                    inQuote = !inQuote;
                }
                else if (c == ',' && !inQuote)
                {
                    result.Add(StripQuotes(paramsPart.Substring(start, i - start)));
                    start = i + 1;
                }
            }

            // 添加最后一个参数
            if (start <= paramsPart.Length)
            {
                result.Add(StripQuotes(paramsPart.Substring(start)));
            }

            return result.ToArray();
        }

        /// <summary>去除参数两端的双引号</summary>
        private static string StripQuotes(string s)
        {
            s = s.Trim();
            if (s.Length >= 2 && s[0] == '"' && s[^1] == '"')
                return s[1..^1];
            return s;
        }

        /// <summary>
        /// 高性能 hex 解析：直接逐字符扫描，避免 Split 产生大量临时字符串。
        /// 每帧约 30-50 字节的 hex 字符串，Split 会产生 30-50 个小字符串 × 40B = 1.2-2KB/帧。
        /// 50万帧 × 1.5KB = 750MB GC 压力，是内存爆涨的主要原因。
        /// </summary>
        private byte[]? ParseHexData(string hexData)
        {
            if (string.IsNullOrEmpty(hexData)) return null;

            try
            {
                // 预估字节数：每个 hex 字节占 2 字符 + 1 空格
                int estimatedCount = (hexData.Length + 1) / 3;
                byte[] buffer = new byte[estimatedCount];
                int byteIndex = 0;
                int i = 0;
                int len = hexData.Length;

                while (i < len)
                {
                    // 跳过空格
                    while (i < len && hexData[i] == ' ') i++;
                    if (i >= len) break;

                    // 解析高4位
                    int hi = HexCharToNibble(hexData[i]);
                    if (hi < 0) return null;
                    i++;

                    // 解析低4位
                    if (i >= len) return null;
                    int lo = HexCharToNibble(hexData[i]);
                    if (lo < 0) return null;
                    i++;

                    if (byteIndex >= buffer.Length)
                    {
                        // 极少发生的扩容
                        Array.Resize(ref buffer, buffer.Length * 2);
                    }
                    buffer[byteIndex++] = (byte)((hi << 4) | lo);
                }

                if (byteIndex == 0) return null;
                if (byteIndex != buffer.Length)
                {
                    Array.Resize(ref buffer, byteIndex);
                }
                return buffer;
            }
            catch { return null; }
        }

        /// <summary>单个 hex 字符转 4位数值，无效返回 -1</summary>
        private static int HexCharToNibble(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            return -1;
        }

        private bool TryParseProtocolYamlFormat(SerialFrame frame)
        {
            var data = frame.RawData;
            if (data.Length < 8) return false;

            frame.Length = (ushort)((data[3] << 8) | data[2]);

            byte lengthL = data[2];
            byte lengthH = data[3];
            byte complementL = data[4];
            byte complementH = data[5];

            if (complementL != (byte)~lengthL || complementH != (byte)~lengthH)
                return false;

            var dataStart = 2 + 2 + 2;
            var crcStart = dataStart + frame.Length;
            var expectedTotalLength = crcStart + 2;
            if (data.Length != expectedTotalLength) return false;

            frame.Data = new byte[frame.Length];
            Array.Copy(data, dataStart, frame.Data, 0, frame.Length);
            frame.Crc = (ushort)((data[crcStart + 1] << 8) | data[crcStart]);
            if (frame.Data.Length > 0) frame.Cmd = frame.Data[0];

            frame.FrameType = 0;
            frame.FrameId = 0;
            return true;
        }
    }

    public class SerialFrame
    {
        public DateTime Timestamp { get; set; }
        public string Direction { get; set; } = string.Empty;
        public byte[] RawData { get; set; } = Array.Empty<byte>();
        public byte FrameType { get; set; }
        public byte FrameId { get; set; }
        public ushort Length { get; set; }
        public byte[] Data { get; set; } = Array.Empty<byte>();
        public byte Cmd { get; set; }
        public ushort Crc { get; set; }

        /// <summary>
        /// 通道标识（0=默认/单串口, 1=CH1, 2=CH2）
        /// 双串口监听模式下用于标识数据来源
        /// </summary>
        public int Channel { get; set; }

        // ── AT 模式扩展字段 ──

        /// <summary>
        /// AT 命令名称（AT 模式专用），例如 "WS_DATA"、"BLEADDR"
        /// Hex 模式下为 null 或空字符串
        /// </summary>
        public string? CmdName { get; set; }

        /// <summary>
        /// AT 命令参数列表（AT 模式专用），逗号分隔后的各参数字符串
        /// 例如 "+WS_DATA:0,4,test" → ["0", "4", "test"]
        /// Hex 模式下为 null
        /// </summary>
        public string[]? AtParams { get; set; }

        /// <summary>
        /// AT 原始文本行（AT 模式专用），保存完整的 AT 响应/上报文本
        /// 例如 "+WS_DATA:0,4,test"
        /// </summary>
        public string? AtRawLine { get; set; }

        /// <summary>
        /// 是否为 AT 模式帧（true=AT文本帧, false=Hex二进制帧）
        /// </summary>
        public bool IsAtFrame => !string.IsNullOrEmpty(CmdName);

        public override string ToString()
        {
            if (IsAtFrame)
            {
                return $"{Timestamp:yyyy-MM-dd HH:mm:ss.fff} - {Direction} - AT:{CmdName} Params:{string.Join(",", AtParams ?? Array.Empty<string>())}";
            }
            return $"{Timestamp:yyyy-MM-dd HH:mm:ss.fff} - {Direction} - Cmd:0x{Cmd:X2} Len:{Length} Data:{BitConverter.ToString(Data).Replace("-", " ")}";
        }
    }
}
