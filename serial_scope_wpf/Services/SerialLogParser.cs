using System.IO;
using System.Text.RegularExpressions;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 简化的串口日志解析器（从 ProtocolTest 迁移的最小实现）
    /// 供回放服务使用：ParseLogFile 返回 SerialFrame 列表
    /// </summary>
    public class SerialLogParser
    {
        // 兼容单串口 (TX|RX) 和双串口 (CH1|CH2) 两种日志格式
        private readonly Regex _frameRegex = new Regex(@"(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}) - (TX|RX|CH1|CH2) (.+)");
        // 仅匹配时间戳前缀，用于快速提取首尾时间（不解析协议内容）
        private readonly Regex _timestampRegex = new Regex(@"^(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}) - ");
        // 快速匹配方向标识，用于检测日志类型
        private static readonly Regex _directionRegex = new Regex(@"\d{3} - (TX|RX|CH1|CH2) ");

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
            var hexData = match.Groups[3].Value;

            var bytes = ParseHexData(hexData);
            if (bytes == null || bytes.Length < 4) return null;
            if (bytes[0] != 0x55 || bytes[1] != 0xAA) return null;

            // 根据方向标识设置通道号：CH1=1, CH2=2, TX/RX=0（单串口）
            int channel = direction switch
            {
                "CH1" => 1,
                "CH2" => 2,
                _ => 0
            };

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

        private byte[]? ParseHexData(string hexData)
        {
            try
            {
                var parts = hexData.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var bytes = new List<byte>();
                foreach (var part in parts)
                {
                    if (byte.TryParse(part, System.Globalization.NumberStyles.HexNumber, null, out byte b))
                        bytes.Add(b);
                    else
                        return null;
                }
                return bytes.ToArray();
            }
            catch { return null; }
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

        public override string ToString()
        {
            return $"{Timestamp:yyyy-MM-dd HH:mm:ss.fff} - {Direction} - Cmd:0x{Cmd:X2} Len:{Length} Data:{BitConverter.ToString(Data).Replace("-", " ")}";
        }
    }
}
