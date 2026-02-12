using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using serial_scope_wpf.Models;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 读取并管理 signal mapping 配置（JSON 格式），并提供字段解码方法
    /// 配置位置：External/signal_mappings.json
    /// </summary>
    public sealed class SignalMappingService
    {
        private readonly SignalMappingRoot _root = new SignalMappingRoot();

        public SignalMappingService()
        {
            try
            {
                // 从项目根目录加载配置，而不是从bin目录
                var baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
                // 向上两级：从 bin\Debug\net8.0-windows 到项目根目录
                baseDir = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(baseDir)));
                if (baseDir == null)
                {
                    baseDir = AppDomain.CurrentDomain.BaseDirectory;
                }
                var cfgPath = Path.Combine(baseDir, "External", "signal_mappings.json");
                System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[SignalMappingService] Loading config from: {cfgPath}\n");
                if (File.Exists(cfgPath))
                {
                    var text = File.ReadAllText(cfgPath);
                    var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    var parsed = JsonSerializer.Deserialize<SignalMappingRoot>(text, opts);
                    if (parsed != null) 
                    {
                        _root = parsed;
                        System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[SignalMappingService] Loaded {parsed.Mappings.Count} mappings\n");
                        foreach (var mapping in parsed.Mappings)
                        {
                            System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[SignalMappingService] CMD 0x{mapping.Cmd:X2} has {mapping.Fields.Count} fields\n");
                        }
                    }
                }
                else
                {
                    System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[SignalMappingService] Config file not found: {cfgPath}\n");
                }
            }
            catch (Exception ex)
            {
                System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[SignalMappingService] Error loading config: {ex.Message}\n");
                // 忽略配置加载错误，保持程序可用（将使用空映射表）
            }
        }

        public IReadOnlyList<FieldMapping> GetFieldsForCmd(byte cmd)
        {
            // 尝试直接按字节值匹配
            var mapping = _root.Mappings.FirstOrDefault(m => m.Cmd == cmd);
            if (mapping != null)
            {
                System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[SignalMappingService] Found {mapping.Fields.Count} fields for CMD 0x{cmd:X2} (byte match)\n");
                return mapping.Fields;
            }
            
            System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[SignalMappingService] No mapping found for CMD 0x{cmd:X2}\n");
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
            int idx = 1 + field.Offset;
            System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[DecodeField] Decoding field '{field.Signal}' at offset {field.Offset}, type {field.Type}, frameData.Length={frameData.Length}, idx={idx}\n");
            try
            {
                switch (field.Type.ToLowerInvariant())
                {
                    case "int8":
                        if (idx + 1 <= frameData.Length)
                        {
                            sbyte v = (sbyte)frameData[idx];
                            var result = (v * field.Factor).ToString();
                            System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[DecodeField] int8: raw={v}, factor={field.Factor}, result={result}\n");
                            return result;
                        }
                        break;
                    case "uint8":
                        if (idx + 1 <= frameData.Length)
                        {
                            byte v = frameData[idx];
                            var result = (v * field.Factor).ToString();
                            System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[DecodeField] uint8: raw={v}, factor={field.Factor}, result={result}\n");
                            return result;
                        }
                        break;
                    case "bit":
                        if (idx + 1 <= frameData.Length && field.Bit.HasValue && field.Bit.Value >= 0 && field.Bit.Value <= 7)
                        {
                            byte v = frameData[idx];
                            int bitValue = (v >> field.Bit.Value) & 1;
                            var result = (bitValue * field.Factor).ToString();
                            System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[DecodeField] bit: byte={v:X2}, bit={field.Bit.Value}, bitValue={bitValue}, factor={field.Factor}, result={result}\n");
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
                                System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[DecodeField] int16: raw={raw}({sv}), factor={field.Factor}, result={result}\n");
                            }
                            else
                            {
                                result = (raw * field.Factor).ToString();
                                System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[DecodeField] uint16: raw={raw}, factor={field.Factor}, result={result}\n");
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
                                System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[DecodeField] int32: raw={raw}({(int)raw}), factor={field.Factor}, result={result}\n");
                            }
                            else
                            {
                                result = (raw * field.Factor).ToString();
                                System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[DecodeField] uint32: raw={raw}, factor={field.Factor}, result={result}\n");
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
                            System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[DecodeField] float32: raw={f}, factor={field.Factor}, result={result}\n");
                            return result;
                        }
                        break;
                }
            }
            catch (Exception ex)
            {
                System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[DecodeField] Error decoding field '{field.Signal}': {ex.Message}\n");
                // ignore
            }

            System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[DecodeField] Failed to decode field '{field.Signal}'\n");
            return null;
        }
    }
}
