using serial_scope_wpf.Helpers;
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
                        // 过滤DLC为0的虚拟报文，不添加到帧列表
                        if (int.TryParse(currentMessage.Dlc, out int dlc) && dlc == 0)
                        {
                            currentMessage = new DbcMessage(); // 重置为无效消息
                            continue;
                        }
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
                DebugLog.WriteLine($"DBC解析错误: {ex.Message}");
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
                // 移除SG_前缀
                var signalLine = line.Trim();
                if (!signalLine.StartsWith("SG_ "))
                    return null;

                signalLine = signalLine.Substring(4).Trim();

                // 解析信号名称
                var colonIndex = signalLine.IndexOf(':');
                if (colonIndex == -1) return null;

                var signalName = signalLine.Substring(0, colonIndex).Trim();
                var rest = signalLine.Substring(colonIndex + 1).Trim();

                // 解析位信息：StartBit|Length@ByteOrder
                var spaceIndex = rest.IndexOf(' ');
                if (spaceIndex == -1) return null;

                var bitInfo = rest.Substring(0, spaceIndex);
                rest = rest.Substring(spaceIndex + 1).Trim();

                var bitParts = bitInfo.Split(new[] { '|', '@' }, StringSplitOptions.RemoveEmptyEntries);
                if (bitParts.Length < 3) return null;

                var startBit = int.Parse(bitParts[0]);
                var length = int.Parse(bitParts[1]);
                
                // 解析字节序和符号：@ByteOrder[Signed]
                var orderAndSign = bitParts[2];
                var byteOrder = orderAndSign.StartsWith("1") ? 0 : 1; // 1=Intel小端(0), 0=Motorola大端(1)
                var isSigned = orderAndSign.EndsWith("-"); // -表示有符号，+表示无符号

                // 解析因子和偏移：(Scale,Offset)
                var factorStart = rest.IndexOf('(');
                var factorEnd = rest.IndexOf(')');
                if (factorStart == -1 || factorEnd == -1) return null;

                var factorStr = rest.Substring(factorStart + 1, factorEnd - factorStart - 1);
                var factorParts = factorStr.Split(',');
                if (factorParts.Length < 2) return null;

                var scale = double.Parse(factorParts[0]);
                var offset = double.Parse(factorParts[1]);

                rest = rest.Substring(factorEnd + 1).Trim();

                // 解析范围：[Min|Max]
                var rangeStart = rest.IndexOf('[');
                var rangeEnd = rest.IndexOf(']');
                double min = 0, max = Math.Pow(2, length) - 1;

                if (rangeStart != -1 && rangeEnd != -1)
                {
                    var rangeStr = rest.Substring(rangeStart + 1, rangeEnd - rangeStart - 1);
                    var rangeParts = rangeStr.Split('|');
                    if (rangeParts.Length >= 2)
                    {
                        double.TryParse(rangeParts[0], out min);
                        double.TryParse(rangeParts[1], out max);
                    }
                    rest = rest.Substring(rangeEnd + 1).Trim();
                }

                // 解析单位（引号包围的字符串）
                var unit = "";
                var quoteStart = rest.IndexOf('"');
                var quoteEnd = rest.IndexOf('"', quoteStart + 1);
                if (quoteStart != -1 && quoteEnd != -1)
                {
                    unit = rest.Substring(quoteStart + 1, quoteEnd - quoteStart - 1);
                }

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
                    IsSigned = isSigned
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