using serial_scope_wpf.Models;
using System.IO;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// DBC文件解析器接口
    /// </summary>
    public interface IDbcParser
    {
        /// <summary>
        /// 解析DBC文件，返回帧定义字典
        /// </summary>
        Dictionary<string, FrameDefinition> ParseDbcFile(string dbcFilePath);
    }

    /// <summary>
    /// DBC文件解析器实现
    /// </summary>
    public class DbcParser : IDbcParser
    {
        /// <summary>
        /// 解析DBC文件
        /// </summary>
        public Dictionary<string, FrameDefinition> ParseDbcFile(string dbcFilePath)
        {
            var frames = new Dictionary<string, FrameDefinition>();

            try
            {
                var lines = File.ReadAllLines(dbcFilePath);
                var currentMessage = new DbcMessage();

                foreach (var line in lines)
                {
                    var trimmedLine = line.Trim();

                    if (string.IsNullOrWhiteSpace(trimmedLine) || trimmedLine.StartsWith("//"))
                        continue;

                    if (trimmedLine.StartsWith("BO_ "))
                    {
                        // 解析消息定义：BO_ <ID> <Name>: <DLC> <Sender>
                        currentMessage = ParseMessageLine(trimmedLine);
                    }
                    else if (trimmedLine.StartsWith("SG_ ") && !string.IsNullOrEmpty(currentMessage.Name))
                    {
                        // 解析信号定义
                        var signal = ParseSignalLine(trimmedLine);
                        if (signal != null)
                        {
                            if (!frames.ContainsKey(currentMessage.Name))
                            {
                                frames[currentMessage.Name] = ConvertToFrameDefinition(currentMessage);
                            }
                            frames[currentMessage.Name].Signals.Add(signal);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // 记录错误但不中断
                Console.WriteLine($"DBC解析错误: {ex.Message}");
            }

            return frames;
        }

        /// <summary>
        /// 解析消息行：BO_ 0x001 Heartbeat: 8 ECU1 或 BO_ 256 Heartbeat: 8 ECU1
        /// </summary>
        private DbcMessage ParseMessageLine(string line)
        {
            // BO_ <ID> <Name>: <DLC> <Sender>
            var parts = line.Split(new[] { ' ', ':' }, StringSplitOptions.RemoveEmptyEntries);

            string idStr = parts.Length > 1 ? parts[1] : "0";
            uint id = 0;

            // 支持十六进制格式 (0x001) 和十进制格式 (256)
            if (idStr.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                id = Convert.ToUInt32(idStr, 16);
            }
            else
            {
                id = Convert.ToUInt32(idStr);
            }

            return new DbcMessage
            {
                IdHex = id.ToString("X2"),
                Name = parts.Length > 2 ? parts[2] : "Unknown",
                Dlc = parts.Length > 3 ? parts[3] : "8",
                Comment = $"DBC消息: {parts[2]}"
            };
        }

        /// <summary>
        /// 解析信号行：SG_ Status : 0|8@1+ (1,0) [0|255] "" ECU1
        /// </summary>
        private SignalDefinition? ParseSignalLine(string line)
        {
            try
            {
                // SG_ <Name> : <StartBit>|<Length>@<ByteOrder> (<Scale>,<Offset>) [<Min>|<Max>] <Unit> <Receivers>
                var parts = line.Split(new[] { ' ', ':', '|', '@', '(', ',', ')', '[', '|', ']' },
                                     StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length < 8) return null;

                var signalName = parts[1];
                var startBit = int.Parse(parts[2]);
                var length = int.Parse(parts[3]);
                var byteOrder = parts[4].StartsWith("1") ? 1 : 0; // 1=大端, 0=小端

                // 解析缩放和偏移
                var scale = 1.0;
                var offset = 0.0;
                if (parts.Length > 5 && double.TryParse(parts[5], out var s)) scale = s;
                if (parts.Length > 6 && double.TryParse(parts[6], out var o)) offset = o;

                // 解析范围
                var min = 0.0;
                var max = Math.Pow(2, length) - 1;
                if (parts.Length > 8 && double.TryParse(parts[8], out var mn)) min = mn;
                if (parts.Length > 9 && double.TryParse(parts[9], out var mx)) max = mx;

                // 解析单位
                var unit = "";
                if (parts.Length > 10 && parts[10] != "\"\"") unit = parts[10];

                return new SignalDefinition
                {
                    Name = signalName,
                    StartBit = startBit,
                    Length = length,
                    Endianness = byteOrder,
                    Scale = scale,
                    Offset = offset,
                    Min = min,
                    Max = max,
                    Unit = unit,
                    Comment = $"DBC信号: {signalName}",
                    IsSigned = min < 0
                };
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 转换DBC消息为FrameDefinition
        /// </summary>
        private FrameDefinition ConvertToFrameDefinition(DbcMessage dbcMessage)
        {
            return new FrameDefinition
            {
                Name = dbcMessage.Name,
                IdHex = dbcMessage.IdHex,
                Id = Convert.ToUInt32(dbcMessage.IdHex, 16),
                Dlc = int.Parse(dbcMessage.Dlc),
                Comment = dbcMessage.Comment,
                ChecksumType = "none", // DBC不定义校验，由串口协议指定
                IsPeriodic = false,
                PeriodMs = 0,
                Signals = new List<SignalDefinition>()
            };
        }
    }
}