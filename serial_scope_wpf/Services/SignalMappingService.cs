using serial_scope_wpf.Helpers;
using serial_scope_wpf.Models;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 读取并管理 signal mapping 配置（JSON 格式），并提供字段解码方法
    /// </summary>
    public sealed class SignalMappingService
    {
        private readonly SignalMappingRoot _root = new SignalMappingRoot();
        private string _currentConfigPath = string.Empty;

        /// <summary>最近一次加载失败原因（用于状态栏提示）</summary>
        public string LastError { get; private set; } = string.Empty;

        public SignalMappingService()
        {
            // 彻底收敛：不在服务内部推导默认路径，由 ExternalFileManager 提供唯一配置路径来源
        }

        public string CurrentConfigPath => _currentConfigPath;

        /// <summary>
        /// 使用指定路径重新加载映射配置
        /// </summary>
        public bool Reload(string? cfgPath)
        {
            string text = string.Empty;
            try
            {
                LastError = string.Empty;
                if (string.IsNullOrWhiteSpace(cfgPath))
                {
                    DebugLog.WriteLine("[SignalMappingService] Config path is empty, skip reload");
                    LastError = "配置路径为空";
                    return false;
                }

                DebugLog.WriteLine($"[SignalMappingService] Loading config from: {cfgPath}");
                if (!File.Exists(cfgPath))
                {
                    DebugLog.WriteLine($"[SignalMappingService] Config file not found: {cfgPath}");
                    LastError = "配置文件不存在";
                    return false;
                }

                text = File.ReadAllText(cfgPath);
                var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var parsed = JsonSerializer.Deserialize<SignalMappingRoot>(text, opts);
                if (parsed == null)
                {
                    DebugLog.WriteLine($"[SignalMappingService] Failed to parse config: {cfgPath}");
                    LastError = BuildJsonErrorDetail(text, null);
                    return false;
                }

                _root.Mappings.Clear();
                foreach (var mapping in parsed.Mappings)
                {
                    _root.Mappings.Add(mapping);
                }

                _currentConfigPath = cfgPath;
                DebugLog.WriteLine($"[SignalMappingService] Loaded {_root.Mappings.Count} mappings");
                foreach (var mapping in _root.Mappings)
                {
                    DebugLog.WriteLine($"[SignalMappingService] CMD 0x{mapping.Cmd:X2} has {mapping.Fields.Count} fields");
                }

                return true;
            }
            catch (JsonException ex)
            {
                DebugLog.WriteLine($"[SignalMappingService] Json parse error: {ex.Message}");
                LastError = BuildJsonErrorDetail(text, ex);
                return false;
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"[SignalMappingService] Error loading config: {ex.Message}");
                LastError = ex.Message;
                // 忽略配置加载错误，保持程序可用（将使用空映射表）
                return false;
            }
        }

        /// <summary>
        /// 根据 JSON 内容与异常信息推断常见错误原因（便于状态栏提示）
        /// </summary>
        private static string BuildJsonErrorDetail(string text, JsonException? ex)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return "配置解析失败";
            }

            var issues = new List<string>();

            // UTF-8 BOM
            if (text.Length > 0 && text[0] == '\uFEFF')
            {
                issues.Add("包含UTF-8 BOM");
            }

            // 隐藏控制字符
            if (text.Any(c => char.IsControl(c) && c != '\r' && c != '\n' && c != '\t'))
            {
                issues.Add("包含隐藏控制字符");
            }

            // 全角标点
            if (text.Contains('，') || text.Contains('：') || text.Contains('【') || text.Contains('】'))
            {
                issues.Add("包含全角标点(，：【】)");
            }

            // 尾随逗号
            if (Regex.IsMatch(text, @",\s*(\]|\})"))
            {
                issues.Add("存在尾随逗号");
            }

            // 注释
            if (Regex.IsMatch(text, @"//|/\*"))
            {
                issues.Add("包含注释");
            }

            // 键未加双引号
            if (Regex.IsMatch(text, @"(?m)(^|[{,]\s*)([A-Za-z_][A-Za-z0-9_]*)(\s*:)") )
            {
                issues.Add("键未加双引号");
            }

            // 字符串未用双引号
            if (Regex.IsMatch(text, @"'[^'\r\n]*'"))
            {
                issues.Add("字符串使用单引号");
            }

            // 非标准转义
            if (Regex.IsMatch(text, @"\\(?![""/\\bfnrtu])"))
            {
                issues.Add("非标准转义");
            }

            if (issues.Count > 0)
            {
                return $"JSON疑似{string.Join("、", issues)}";
            }

            return ex?.Message ?? "配置解析失败";
        }

        public IReadOnlyList<FieldMapping> GetFieldsForCmd(byte cmd)
        {
            // 尝试直接按字节值匹配
            var mapping = _root.Mappings.FirstOrDefault(m => m.Cmd == cmd);
            if (mapping != null)
            {
                //DebugLog.WriteLine($"[SignalMappingService] Found {mapping.Fields.Count} fields for CMD 0x{cmd:X2} (byte match)");
                return mapping.Fields;
            }

           // DebugLog.WriteLine($"[SignalMappingService] No mapping found for CMD 0x{cmd:X2}");
            return Array.Empty<FieldMapping>();
        }

        /// <summary>
        /// 获取所有配置的字段映射（去重）
        /// </summary>
        public IReadOnlyList<FieldMapping> GetAllFields()
        {
            var allFields = new List<FieldMapping>();
            foreach (var mapping in _root.Mappings)
            {
                allFields.AddRange(mapping.Fields);
            }
            // 按信号名称去重，保留第一个出现的
            return allFields.GroupBy(f => f.Signal).Select(g => g.First()).ToList();
        }

        // 解码单个字段的值为字符串（已应用因子与单位），返回 null 表示不能解码
        public static string? DecodeField(byte[] frameData, FieldMapping field)
        {
            // frameData 包含整个 frame.Data（第0字节为 Cmd），payload 起点在 index 1
            int idx = 1 + field.OffsetByte;
            // 调试日志：仅对 handle 信号打印详细解码过程
            bool debugThis = field.Signal.Contains("blm_handle");
            if (debugThis)
            {
                DebugLog.WriteLine($"[DecodeField] '{field.Signal}' offsetByte={field.OffsetByte}, idx={idx}, type={field.Type}, frameData.Length={frameData.Length}, raw[idx]={(idx < frameData.Length ? $"0x{frameData[idx]:X2}" : "OUT_OF_RANGE")}");
            }
            try
            {
                switch (field.Type.ToLowerInvariant())
                {
                    case "int8":
                        if (idx + 1 <= frameData.Length)
                        {
                            sbyte v = (sbyte)frameData[idx];
                            var result = (v * field.Factor).ToString();
                            //DebugLog.WriteLine($"[DecodeField] int8: raw={v}, factor={field.Factor}, result={result}");
                            return result;
                        }
                        break;
                    case "uint8":
                        if (idx + 1 <= frameData.Length)
                        {
                            byte v = frameData[idx];
                            var result = (v * field.Factor).ToString();
                           // DebugLog.WriteLine($"[DecodeField] uint8: raw={v}, factor={field.Factor}, result={result}");
                            return result;
                        }
                        break;
                    case "bit":
                        if (idx + 1 <= frameData.Length && field.OffsetBit.HasValue && field.OffsetBit.Value >= 0 && field.OffsetBit.Value <= 7)
                        {
                            byte v = frameData[idx];
                            int bitOffset = field.OffsetBit.Value;
                            int bitLength = field.BitLength.HasValue ? Math.Max(1, field.BitLength.Value) : 1;
                            if (bitLength > 8 || bitOffset + bitLength > 8)
                            {
                               // DebugLog.WriteLine($"[DecodeField] bit: invalid bitLength={bitLength} at offset={bitOffset}, only support within single byte");
                                break;
                            }

                            int mask = (1 << bitLength) - 1;
                            int bitValue = (v >> bitOffset) & mask;
                            var result = (bitValue * field.Factor).ToString();
                            //DebugLog.WriteLine($"[DecodeField] bit: byte={v:X2}, bit={bitOffset}, bitLength={bitLength}, bitValue={bitValue}, factor={field.Factor}, result={result}");
                            return result;
                        }
                        break;
                    case "int16":
                    case "uint16":
                        if (idx + 2 <= frameData.Length)
                        {
                            byte b0 = frameData[idx];
                            byte b1 = frameData[idx + 1];
                            ushort raw;
                            if (field.Endianness?.ToUpperInvariant() == "BE")
                                raw = (ushort)((b0 << 8) | b1);
                            else
                                raw = (ushort)((b1 << 8) | b0);

                            string result;
                            if (field.Type.ToLowerInvariant() == "int16")
                            {
                                short sv = (short)raw;
                                result = (sv * field.Factor).ToString();
                               // DebugLog.WriteLine($"[DecodeField] int16: raw={raw}({sv}), factor={field.Factor}, result={result}");
                            }
                            else
                            {
                                result = (raw * field.Factor).ToString();
                               // DebugLog.WriteLine($"[DecodeField] uint16: raw={raw}, factor={field.Factor}, result={result}");
                            }
                            return result;
                        }
                        break;
                    case "int32":
                    case "uint32":
                        if (idx + 4 <= frameData.Length)
                        {
                            byte[] seg = new byte[4];
                            Array.Copy(frameData, idx, seg, 0, 4);
                            if (field.Endianness?.ToUpperInvariant() == "BE")
                            {
                                // seg is big-endian: convert to host (little-endian) if necessary
                                Array.Reverse(seg);
                            }
                            uint raw = BitConverter.ToUInt32(seg, 0);
                            string result;
                            if (field.Type.ToLowerInvariant() == "int32")
                            {
                                result = (((int)raw) * field.Factor).ToString();
                                //DebugLog.WriteLine($"[DecodeField] int32: raw={raw}({(int)raw}), factor={field.Factor}, result={result}");
                            }
                            else
                            {
                                result = (raw * field.Factor).ToString();
                               // DebugLog.WriteLine($"[DecodeField] uint32: raw={raw}, factor={field.Factor}, result={result}");
                            }
                            return result;
                        }
                        break;
                    case "float32":
                        if (idx + 4 <= frameData.Length)
                        {
                            byte[] seg = new byte[4];
                            Array.Copy(frameData, idx, seg, 0, 4);
                            if (field.Endianness?.ToUpperInvariant() == "BE") Array.Reverse(seg);
                            float f = BitConverter.ToSingle(seg, 0);
                            var result = (f * field.Factor).ToString("F3");
                            //DebugLog.WriteLine($"[DecodeField] float32: raw={f}, factor={field.Factor}, result={result}");
                            return result;
                        }
                        break;
                }
            }
            catch (Exception)
            {
                //DebugLog.WriteLine($"[DecodeField] Error decoding field '{field.Signal}': {ex.Message}");
                // ignore
            }

            //DebugLog.WriteLine($"[DecodeField] Failed to decode field '{field.Signal}'");
            return null;
        }
    }
}
