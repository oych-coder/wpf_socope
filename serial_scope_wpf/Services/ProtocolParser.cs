using serial_scope_wpf.Models;
using System.IO;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 协议解析器实现
    /// </summary>
    public sealed class ProtocolParser : IProtocolParser
    {
        private readonly Dictionary<int, FrameDefinition> _frameDefinitions = new();

        /// <summary>加载协议定义文件</summary>
        public async Task<bool> LoadProtocolDefinitionAsync(string filePath)
        {
            try
            {
                if (!File.Exists(filePath))
                    return false;

                var extension = Path.GetExtension(filePath).ToLower();
                if (extension == ".yaml" || extension == ".yml")
                {
                    return await LoadYamlProtocolDefinitionAsync(filePath);
                }
                else
                {
                    // 尝试自动检测YAML格式
                    var content = await File.ReadAllTextAsync(filePath);
                    if (content.TrimStart().StartsWith("version:", StringComparison.OrdinalIgnoreCase) ||
                        content.Contains("frames:"))
                    {
                        return LoadYamlProtocolDefinitionFromContent(content);
                    }
                    else
                    {
                        return false; // 不支持的格式
                    }
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>加载YAML协议定义文件</summary>
        private async Task<bool> LoadYamlProtocolDefinitionAsync(string filePath)
        {
            try
            {
                var content = await File.ReadAllTextAsync(filePath);
                return LoadYamlProtocolDefinitionFromContent(content);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>从内容加载YAML协议定义</summary>
        private bool LoadYamlProtocolDefinitionFromContent(string content)
        {
            try
            {
                var deserializer = new DeserializerBuilder()
                    .WithNamingConvention(UnderscoredNamingConvention.Instance)
                    .Build();

                var yamlProtocol = deserializer.Deserialize<YamlProtocolDefinition>(content);
                if (yamlProtocol == null || yamlProtocol.Frames == null)
                    return false;

                _frameDefinitions.Clear();

                foreach (var kvp in yamlProtocol.Frames)
                {
                    var yamlFrame = kvp.Value;
                    var frameDef = new FrameDefinition
                    {
                        Name = kvp.Key,
                        IdHex = yamlFrame.Id.ToString("X2"),
                        Id = yamlFrame.Id,
                        Dlc = yamlFrame.Dlc,
                        Comment = yamlFrame.Description,
                        ChecksumType = yamlFrame.Checksum,
                        IsPeriodic = false,
                        PeriodMs = 0
                    };

                    // 转换信号定义
                    foreach (var signalKvp in yamlFrame.Signals)
                    {
                        var yamlSignal = signalKvp.Value;
                        var signalDef = new SignalDefinition
                        {
                            Name = signalKvp.Key,
                            StartBit = yamlSignal.StartBit,
                            Length = yamlSignal.Length,
                            Endianness = yamlSignal.Endianness == "big" ? 1 : 0,
                            Scale = yamlSignal.Scale,
                            Offset = yamlSignal.Offset,
                            Min = yamlSignal.Min,
                            Max = yamlSignal.Max,
                            Unit = yamlSignal.Unit,
                            Comment = yamlSignal.Description,
                            IsSigned = yamlSignal.Min < 0,
                            EnumValues = yamlSignal.Enum
                        };

                        frameDef.Signals.Add(signalDef);
                    }

                    _frameDefinitions[frameDef.Id] = frameDef;
                }

                return _frameDefinitions.Count > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>解析接收到的数据帧</summary>
        public ProtocolFrame? ParseFrame(byte[] data)
        {
            if (data.Length < 2)
                return null;

            // 假设第一个字节是帧ID
            var frameId = data[0];
            if (!_frameDefinitions.TryGetValue(frameId, out var frameDef))
                return null;

            var frame = new ProtocolFrame
            {
                FrameId = frameId,
                FrameName = frameDef.Name,
                RawData = data,
                Timestamp = DateTime.Now,
                IsValid = ValidateChecksum(data, frameDef)
            };

            // 解析信号
            foreach (var signalDef in frameDef.Signals)
            {
                var signal = DecodeSignal(data, signalDef);
                if (signal != null)
                {
                    frame.Signals.Add(signal);
                }
            }

            return frame;
        }

        /// <summary>解码信号值</summary>
        private ProtocolSignal? DecodeSignal(byte[] data, SignalDefinition signalDef)
        {
            try
            {
                // 提取位域值
                long rawValue = ExtractBits(data, signalDef.StartBit, signalDef.Length, signalDef.Endianness == 1);

                // 应用符号扩展（如果是带符号数）
                if (signalDef.IsSigned && (rawValue & (1L << (signalDef.Length - 1))) != 0)
                {
                    rawValue -= (1L << signalDef.Length);
                }

                // 应用缩放和偏移
                var physicalValue = rawValue * signalDef.Scale + signalDef.Offset;

                // 检查范围
                var isInRange = physicalValue >= signalDef.Min && physicalValue <= signalDef.Max;

                // 获取枚举描述
                var enumDesc = signalDef.EnumValues?.GetValueOrDefault((int)rawValue) ?? string.Empty;

                return new ProtocolSignal
                {
                    Name = signalDef.Name,
                    RawValue = rawValue,
                    PhysicalValue = physicalValue,
                    Unit = signalDef.Unit,
                    EnumDescription = enumDesc,
                    IsInRange = isInRange
                };
            }
            catch
            {
                return null;
            }
        }

        /// <summary>提取位域值</summary>
        private long ExtractBits(byte[] data, int startBit, int length, bool isBigEndian)
        {
            long result = 0;
            int bitPos = 0;

            for (int i = 0; i < length; i++)
            {
                int byteIndex = (startBit + i) / 8;
                int bitIndex = (startBit + i) % 8;

                if (byteIndex >= data.Length)
                    break;

                int bitValue = (data[byteIndex] >> bitIndex) & 1;
                result |= (long)bitValue << bitPos;
                bitPos++;
            }

            return result;
        }

        /// <summary>根据帧ID获取帧定义</summary>
        public FrameDefinition? GetFrameDefinition(int frameId)
        {
            return _frameDefinitions.GetValueOrDefault(frameId);
        }

        /// <summary>获取所有帧定义</summary>
        public IEnumerable<FrameDefinition> GetAllFrameDefinitions()
        {
            return _frameDefinitions.Values;
        }

        /// <summary>验证帧校验和</summary>
        public bool ValidateChecksum(byte[] data, FrameDefinition frameDef)
        {
            // 简单的校验和实现，最后一个字节为校验和
            if (data.Length < 2)
                return false;

            byte checksum = 0;
            for (int i = 0; i < data.Length - 1; i++)
            {
                checksum += data[i];
            }

            return checksum == data[data.Length - 1];
        }
    }
}