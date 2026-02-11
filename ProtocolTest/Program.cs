using serial_scope_wpf.Services;
using serial_scope_wpf.Models;
using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace ProtocolTest
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.WriteLine("YAML协议定义测试程序");
            Console.WriteLine("========================");

            // 运行YAML格式测试
            await RunYamlProtocolTestAsync();

            // 运行Log文件解析测试
            await RunLogParserTestAsync();

            Console.WriteLine("\n按任意键退出...");
            Console.ReadKey();
        }

        static async Task RunYamlProtocolTestAsync()
        {
            // 设置依赖注入
            var services = new ServiceCollection();
            services.AddLogging(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Information));
            services.AddSingleton<IProtocolParser, ProtocolParser>();
            services.AddSingleton<ISignalDecoder, SignalDecoder>();

            var serviceProvider = services.BuildServiceProvider();
            var parser = serviceProvider.GetRequiredService<IProtocolParser>();
            var decoder = serviceProvider.GetRequiredService<ISignalDecoder>();

            try
            {
                // 1. 加载YAML协议定义
                Console.WriteLine("1. 加载YAML协议定义...");
                string protocolPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "serial_scope_wpf", "Configs", "frames", "protocol.yaml");
                protocolPath = Path.GetFullPath(protocolPath);

                if (!File.Exists(protocolPath))
                {
                    Console.WriteLine($"协议文件不存在: {protocolPath}");
                    return;
                }

                await parser.LoadProtocolDefinitionAsync(protocolPath);
                Console.WriteLine($"✓ 成功加载协议定义: {protocolPath}\n");

                // 2. 显示加载的帧信息
                Console.WriteLine("2. 加载的帧信息:");
                var frames = parser.GetAllFrameDefinitions();
                foreach (var frame in frames)
                {
                    Console.WriteLine($"  帧: {frame.Name} (ID: 0x{frame.Id:X2}, DLC: {frame.Dlc})");
                    Console.WriteLine($"    描述: {frame.Comment}");
                    Console.WriteLine($"    校验: {frame.ChecksumType}");
                    Console.WriteLine($"    信号数量: {frame.Signals.Count}");

                    foreach (var signal in frame.Signals)
                    {
                        Console.WriteLine($"      - {signal.Name}: {signal.StartBit}:{signal.Length}位, {signal.Unit}, {signal.Comment}");
                        if (signal.EnumValues != null && signal.EnumValues.Any())
                        {
                            Console.WriteLine($"        枚举: {string.Join(", ", signal.EnumValues.Select(e => $"{e.Key}={e.Value}"))}");
                        }
                    }
                    Console.WriteLine();
                }

                // 3. 测试数据解析
                Console.WriteLine("3. 测试数据解析:");

                // BLE心跳包测试数据: 0x01, 0x01, 0x50, 0xCE, 0x82
                // 帧ID: 0x01, 设备状态: 1, 电池: 40%, RSSI: -50, 温度: 25°C, 校验和: 0x82
                byte[] heartbeatData = new byte[] { 0x01, 0x01, 0x50, 0xCE, 0x82 };
                var parsedFrame = parser.ParseFrame(heartbeatData);

                if (parsedFrame != null)
                {
                    Console.WriteLine($"✓ 成功解析帧: {parsedFrame.FrameName}");
                    Console.WriteLine($"  校验结果: {(parsedFrame.IsValid ? "通过" : "失败")}");

                    foreach (var signal in parsedFrame.Signals)
                    {
                        string enumDesc = string.IsNullOrEmpty(signal.EnumDescription) ? "" : $" ({signal.EnumDescription})";
                        Console.WriteLine($"  {signal.Name}: {signal.PhysicalValue:F2} {signal.Unit}{enumDesc}");
                    }
                }
                else
                {
                    Console.WriteLine("✗ 解析失败");
                }

                Console.WriteLine();

                // 传感器数据测试
                // 帧ID: 0x02, 加速度数据, 校验和
                byte[] sensorData = new byte[] {
                    0x02, // 帧ID
                    0x00, 0xFA, // Accel_X: 250 (0.25g)
                    0x00, 0x64, // Accel_Y: 100 (0.1g)
                    0x03, 0xE8, // Accel_Z: 1000 (1.0g)
                    0x00, 0x00, // Gyro_X: 0
                    0x00, 0x00, // Gyro_Y: 0
                    0x00, 0x00, // Gyro_Z: 0
                    0x00  // CRC8校验和占位符
                };

                // 计算简单校验和 (累加和)
                byte checksum = 0;
                for (int i = 0; i < sensorData.Length - 1; i++)
                {
                    checksum += sensorData[i];
                }
                sensorData[sensorData.Length - 1] = checksum;

                parsedFrame = parser.ParseFrame(sensorData);
                if (parsedFrame != null)
                {
                    Console.WriteLine($"✓ 成功解析传感器数据帧: {parsedFrame.FrameName}");
                    Console.WriteLine($"  校验结果: {(parsedFrame.IsValid ? "通过" : "失败")}");

                    foreach (var signal in parsedFrame.Signals)
                    {
                        Console.WriteLine($"  {signal.Name}: {signal.PhysicalValue:F3} {signal.Unit}");
                    }
                }

                Console.WriteLine("\n=== YAML协议测试完成 ===");

                // 4. 测试帧同步器
                await TestFrameSynchronizerAsync(serviceProvider);

            }
            catch (Exception ex)
            {
                Console.WriteLine($"YAML测试过程中发生错误: {ex.Message}");
                Console.WriteLine($"堆栈跟踪: {ex.StackTrace}");
            }
        }

        static async Task TestFrameSynchronizerAsync(ServiceProvider serviceProvider)
        {
            Console.WriteLine("\n4. 测试帧同步器 (新协议格式):");

            try
            {
                var parser = serviceProvider.GetRequiredService<IProtocolParser>();

                // 加载协议定义
                string protocolPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "serial_scope_wpf", "Configs", "frames", "protocol.yaml");
                protocolPath = Path.GetFullPath(protocolPath);

                // 直接加载YAML协议定义
                var deserializer = new DeserializerBuilder()
                    .WithNamingConvention(UnderscoredNamingConvention.Instance)
                    .Build();

                var yamlContent = await File.ReadAllTextAsync(protocolPath);
                var protocolDef = deserializer.Deserialize<YamlProtocolDefinition>(yamlContent);

                var synchronizer = new FrameSynchronizer(protocolDef.Protocol);

                // 测试帧格式: 55 AA length_L length_H ~length_L ~length_H cmd data... crc16_l crc16_h
                // 示例: cmd=0x01, data=[0x12, 0x34], length=3
                // 数据部分: 03 00 FC FF 01 12 34
                // Modbus CRC16 of [03 00 FC FF 01 12 34] = ?

                // 先计算正确的CRC16
                byte[] testData = new byte[] { 0x03, 0x00, 0xFC, 0xFF, 0x01, 0x12, 0x34 };
                var crc = CalculateModbusCrc16(testData);
                Console.WriteLine($"计算得CRC16: {crc[0]:X2} {crc[1]:X2}");

                byte[] testFrame = new byte[] {
                    0x55, 0xAA,  // 帧头
                    0x03, 0x00,  // length_L=3, length_H=0
                    0xFC, 0xFF,  // ~length_L, ~length_H
                    0x01,        // cmd
                    0x12, 0x34,  // data
                    crc[0], crc[1]  // CRC16
                };

                Console.WriteLine($"测试帧数据: {BitConverter.ToString(testFrame)}");
                Console.WriteLine($"帧格式: 55 AA 03 00 FC FF 01 12 34 4B 8F");

                // 测试帧同步
                var extractedFrames = synchronizer.ProcessData(testFrame).ToList();

                if (extractedFrames.Count > 0)
                {
                    Console.WriteLine($"✓ 帧同步成功，提取到 {extractedFrames.Count} 个帧");
                    for (int i = 0; i < extractedFrames.Count; i++)
                    {
                        var frame = extractedFrames[i];
                        Console.WriteLine($"  帧 {i + 1}: {BitConverter.ToString(frame)} (长度: {frame.Length})");

                        // 尝试解析帧内容
                        var parsedFrame = parser.ParseFrame(frame);
                        if (parsedFrame != null)
                        {
                            Console.WriteLine($"    解析结果: {parsedFrame.FrameName}, 校验: {(parsedFrame.IsValid ? "通过" : "失败")}");
                        }
                    }
                }
                else
                {
                    Console.WriteLine("✗ 帧同步失败，未提取到有效帧");
                }

                // 测试无效帧（CRC错误）
                byte[] invalidFrame = new byte[] {
                    0x55, 0xAA,  // 帧头
                    0x03, 0x00,  // length_L=3, length_H=0
                    0xFC, 0xFF,  // ~length_L, ~length_H
                    0x01,        // cmd
                    0x12, 0x34,  // data
                    0x00, 0x00   // 错误的CRC
                };

                Console.WriteLine($"\n测试无效帧: {BitConverter.ToString(invalidFrame)}");
                var invalidExtracted = synchronizer.ProcessData(invalidFrame).ToList();

                if (invalidExtracted.Count == 0)
                {
                    Console.WriteLine("✓ 无效帧正确被过滤（CRC校验失败）");
                }
                else
                {
                    Console.WriteLine($"✗ 无效帧未被过滤，提取到 {invalidExtracted.Count} 个帧");
                }

                Console.WriteLine("\n=== 帧同步器测试完成 ===");

            }
            catch (Exception ex)
            {
                Console.WriteLine($"帧同步器测试错误: {ex.Message}");
                Console.WriteLine($"堆栈跟踪: {ex.StackTrace}");
            }
        }

        /// <summary>
        /// 计算 Modbus CRC16 校验和
        /// </summary>
        private static byte[] CalculateModbusCrc16(byte[] data)
        {
            ushort crc = 0xFFFF;
            for (int i = 0; i < data.Length; i++)
            {
                crc ^= data[i];
                for (int j = 0; j < 8; j++)
                {
                    if ((crc & 0x0001) != 0)
                    {
                        crc >>= 1;
                        crc ^= 0xA001;
                    }
                    else
                    {
                        crc >>= 1;
                    }
                }
            }

            // 返回小端格式的CRC16
            return new byte[] { (byte)(crc & 0xFF), (byte)(crc >> 8) };
        }

        static async Task RunLogParserTestAsync()
        {
            Console.WriteLine("\n4. 串口Log文件解析测试");
            Console.WriteLine("========================");

            try
            {
                // 创建Log解析器
                var logParser = new SerialLogParser();

                // Log文件路径
                string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "serial_scope_wpf", "Configs", "frames", "trace-20260205-15-02-45.txt");
                logPath = Path.GetFullPath(logPath);

                if (!File.Exists(logPath))
                {
                    Console.WriteLine($"Log文件不存在: {logPath}");
                    return;
                }

                Console.WriteLine($"解析Log文件: {logPath}");

                // 解析Log文件
                var frames = logParser.ParseLogFile(logPath);

                Console.WriteLine($"成功解析 {frames.Count} 个帧");

                // 分析帧类型和CMD分布
                var cmdStats = new Dictionary<byte, (int txCount, int rxCount)>();
                var frameTypeStats = new Dictionary<byte, int>();

                foreach (var frame in frames)
                {
                    // 统计帧类型
                    if (!frameTypeStats.ContainsKey(frame.FrameType))
                        frameTypeStats[frame.FrameType] = 0;
                    frameTypeStats[frame.FrameType]++;

                    // 统计CMD
                    if (!cmdStats.ContainsKey(frame.Cmd))
                        cmdStats[frame.Cmd] = (0, 0);

                    var stats = cmdStats[frame.Cmd];
                    if (frame.Direction == "TX")
                        cmdStats[frame.Cmd] = (stats.txCount + 1, stats.rxCount);
                    else
                        cmdStats[frame.Cmd] = (stats.txCount, stats.rxCount + 1);
                }

                // 显示帧类型统计
                Console.WriteLine("\n帧类型统计:");
                foreach (var kvp in frameTypeStats.OrderBy(x => x.Key))
                {
                    Console.WriteLine($"  0x{kvp.Key:X2}: {kvp.Value} 帧");
                }

                // 显示CMD统计
                Console.WriteLine("\nCMD统计 (TX/RX):");
                foreach (var kvp in cmdStats.OrderBy(x => x.Key))
                {
                    var stats = kvp.Value;
                    Console.WriteLine($"  0x{kvp.Key:X2}: {stats.txCount}/{stats.rxCount}");
                }

                // 显示前10个帧的详细信息
                Console.WriteLine("\n前10个帧详情:");
                for (int i = 0; i < Math.Min(10, frames.Count); i++)
                {
                    var frame = frames[i];
                    Console.WriteLine($"  {i + 1}. {frame.Timestamp:HH:mm:ss.fff} {frame.Direction} Type:0x{frame.FrameType:X2} Cmd:0x{frame.Cmd:X2} DataLen:{frame.Data.Length}");
                }

                // 验证16指令与A7指令的关系
                var cmd16Frames = frames.Where(f => f.Cmd == 0x16).ToList();
                var cmdA7Frames = frames.Where(f => f.Cmd == 0xA7).ToList();

                Console.WriteLine($"\nCMD 0x16 (16指令): {cmd16Frames.Count} 帧");
                Console.WriteLine($"CMD 0xA7 (A7指令): {cmdA7Frames.Count} 帧");

                if (cmd16Frames.Any() && cmdA7Frames.Any())
                {
                    Console.WriteLine("\n验证16指令与A7指令关系:");
                    Console.WriteLine("16指令 (TX) 示例:");
                    var tx16 = cmd16Frames.FirstOrDefault(f => f.Direction == "TX");
                    if (tx16 != null)
                    {
                        Console.WriteLine($"  {tx16}");
                    }

                    Console.WriteLine("A7指令 (RX) 示例:");
                    var rxA7 = cmdA7Frames.FirstOrDefault(f => f.Direction == "RX");
                    if (rxA7 != null)
                    {
                        Console.WriteLine($"  {rxA7}");
                    }
                }

                Console.WriteLine("\n=== Log文件解析测试完成 ===");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Log解析测试失败: {ex.Message}");
                Console.WriteLine($"堆栈跟踪: {ex.StackTrace}");
            }
        }
    }
}