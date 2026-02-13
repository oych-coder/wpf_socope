using serial_scope_wpf.Services;
using serial_scope_wpf.Models;
using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using System.IO.Ports;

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

            // 运行串口发送功能测试
            await RunSerialSendTestAsync();

            // 运行信号转换测试
            RunSignalConversionTest();

            // 运行RawSendViewModel列表发送测试
            Console.WriteLine("\n=== RawSendViewModel 列表发送测试 ===");

            try
            {
                // 设置依赖注入
                var testServices = new ServiceCollection();
                testServices.AddLogging(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Debug));
                testServices.AddSingleton<ISerialService, SerialService>();

                var testServiceProvider = testServices.BuildServiceProvider();
                var testSerialService = testServiceProvider.GetRequiredService<ISerialService>();

                // 创建RawSendViewModel实例
                var rawSendViewModel = new serial_scope_wpf.ViewModels.RawSendViewModel(testSerialService);

                Console.WriteLine("1. 添加测试数据到发送列表");

                // 添加一些测试数据
                rawSendViewModel.DataContent = "AA BB CC DD";
                rawSendViewModel.SendType = serial_scope_wpf.Models.SendType.HEX;
                rawSendViewModel.SendCount = 2;
                rawSendViewModel.SendInterval = 100;

                // 添加到列表
                rawSendViewModel.AddToListCommand.Execute(null);

                rawSendViewModel.DataContent = "11 22 33 44";
                rawSendViewModel.SendType = serial_scope_wpf.Models.SendType.HEX;
                rawSendViewModel.SendCount = 1;
                rawSendViewModel.SendInterval = 50;

                // 添加到列表
                rawSendViewModel.AddToListCommand.Execute(null);

                Console.WriteLine($"添加了 {rawSendViewModel.SendItems.Count} 个发送项目");

                // 显示列表内容
                foreach (var item in rawSendViewModel.SendItems)
                {
                    Console.WriteLine($"  项目 {item.Index}: {item.Data}, 类型: {item.Type}, 次数: {item.Count}, 间隔: {item.Interval}ms");
                }

                Console.WriteLine("\n2. 测试顺序发送模式");

                // 设置顺序发送
                rawSendViewModel.IsParallelMode = false;
                rawSendViewModel.StopOnFailure = false;

                // 注意：这里不会实际发送，因为串口没有连接
                // 我们只是测试方法调用是否会死锁
                Console.WriteLine("开始顺序发送测试...");

                var startTime = DateTime.Now;
                var timeoutTask = Task.Delay(5000); // 5秒超时

                // 创建一个Task来包装Execute调用
                var sendTask = Task.Run(() => rawSendViewModel.SendListCommand.Execute(null));

                var completedTask = await Task.WhenAny(sendTask, timeoutTask);

                if (completedTask == timeoutTask)
                {
                    Console.WriteLine("❌ 顺序发送测试超时（可能死锁）");
                }
                else
                {
                    var elapsed = DateTime.Now - startTime;
                    Console.WriteLine($"✓ 顺序发送测试完成，耗时: {elapsed.TotalMilliseconds:F0}ms");
                }

                Console.WriteLine("\n3. 测试并行发送模式");

                // 重置项目状态
                foreach (var item in rawSendViewModel.SendItems)
                {
                    item.Status = serial_scope_wpf.Models.SendStatus.Pending;
                }

                // 设置并行发送
                rawSendViewModel.IsParallelMode = true;
                rawSendViewModel.StopOnFailure = false;

                Console.WriteLine("开始并行发送测试...");

                startTime = DateTime.Now;
                timeoutTask = Task.Delay(5000); // 5秒超时
                sendTask = Task.Run(() => rawSendViewModel.SendListCommand.Execute(null));

                completedTask = await Task.WhenAny(sendTask, timeoutTask);

                if (completedTask == timeoutTask)
                {
                    Console.WriteLine("❌ 并行发送测试超时（可能死锁）");
                }
                else
                {
                    var elapsed = DateTime.Now - startTime;
                    Console.WriteLine($"✓ 并行发送测试完成，耗时: {elapsed.TotalMilliseconds:F0}ms");
                }

                Console.WriteLine("\nRawSendViewModel测试完成");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"RawSendViewModel测试出错: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }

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
                string protocolPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "serial_scope_wpf", "External", "protocol.yaml");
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
                string protocolPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "serial_scope_wpf", "External", "protocol.yaml");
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
                string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "serial_scope_wpf", "External", "Logs", "trace-20260105-17-07-46.txt");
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
                var cmd15Frames = frames.Where(f => f.Cmd == 0x15).ToList();
                var cmdA7Frames = frames.Where(f => f.Cmd == 0xA7).ToList();

                Console.WriteLine($"\nCMD 0x15 (15指令): {cmd15Frames.Count} 帧");
                Console.WriteLine($"CMD 0xA7 (A7指令): {cmdA7Frames.Count} 帧");

                // 解析第一个15指令帧
                if (cmd15Frames.Any())
                {
                    Console.WriteLine("\n--- 解析第一个15指令 (RSSIData) ---");
                    ParseRSSIDataFrame(cmd15Frames.First());
                }

                // 解析第一个A7指令帧
                if (cmdA7Frames.Any())
                {
                    Console.WriteLine("\n--- 解析第一个A7指令 (BLMEventState) ---");
                    ParseBLMEventStateFrame(cmdA7Frames.First());
                }

                    // 小型回放演示（内存版）
                    Console.WriteLine();
                    await RunReplayDemoAsync(logPath);

                Console.WriteLine("\n=== Log文件解析测试完成 ===");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Log解析测试失败: {ex.Message}");
                Console.WriteLine($"堆栈跟踪: {ex.StackTrace}");
            }
        }

        static async Task RunReplayDemoAsync(string logPath)
        {
            Console.WriteLine("\n=== 回放演示（内存版） ===");
            var replay = new ReplayService();
            replay.FrameReady += (frame) =>
            {
                // 仅显示少量信息以示范，订阅者在UI端需通过 Dispatcher 更新界面
                Console.WriteLine($"[REPLAY] {frame.Timestamp:HH:mm:ss.fff} {frame.Direction} Cmd:0x{frame.Cmd:X2} Len:{frame.Data.Length}");
            };

            replay.PlaybackStopped += () => Console.WriteLine("[REPLAY] 播放停止");

            Console.WriteLine("加载回放文件...");
            await replay.LoadAsync(logPath);
            Console.WriteLine("设置速度为 10x 并开始播放（演示 2 秒）...");
            replay.SetSpeed(10.0);
            replay.Start();

            // 播放短时间以验证功能
            await Task.Delay(2000);

            Console.WriteLine("暂停回放...");
            replay.Pause();

            await Task.Delay(500);

            Console.WriteLine("恢复回放并在 2 秒后停止...");
            replay.Resume();
            await Task.Delay(2000);

            replay.Stop();
            Console.WriteLine("回放演示完成。\n");
        }

        /// <summary>
        /// 解析BLMEventState帧数据
        /// </summary>
        private static void ParseBLMEventStateFrame(SerialFrame frame)
        {
            Console.WriteLine("=== 解析BLMEventState帧 (A7指令) ===");

            byte[] data = frame.Data;
            Console.WriteLine($"原始数据 ({data.Length} 字节):");
            for (int i = 0; i < data.Length; i++)
            {
                Console.Write($"{data[i]:X2} ");
                if ((i + 1) % 16 == 0) Console.WriteLine();
            }
            Console.WriteLine();

            // 注意：data[0]是CMD (0xA7)，数据从data[1]开始
            // 跳过CMD字节，从实际数据开始解析
            if (data.Length < 2)
            {
                Console.WriteLine("数据长度不足，无法解析");
                return;
            }

            byte[] actualData = new byte[data.Length - 1];
            Array.Copy(data, 1, actualData, 0, actualData.Length);

            // 解析各个信号 (根据新的DBC定义匹配C结构体)
            Console.WriteLine("解析结果:");

            // 字节0: blmEvent_state_t 前5个字段
            Console.WriteLine("--- 系统状态 (字节0) ---");
            Console.WriteLine($"blm_adv_stat: {GetBit(actualData, 0)}");
            Console.WriteLine($"blm_fob_scan: {GetBit(actualData, 1)}");
            Console.WriteLine($"blm_fob_mode: {GetBits(actualData, 2, 2)}");
            Console.WriteLine($"blm_fob_learn: {GetBits(actualData, 4, 3)}");
            Console.WriteLine($"syste_state: {GetBit(actualData, 7)}");

            // 字节1-27: dev_state[3] - 3个XPbleStatus_t结构体
            Console.WriteLine("--- 设备1状态 (字节1-9) ---");
            Console.WriteLine($"dev1_blm_handle: {actualData[1]}");
            Console.WriteLine($"dev1_blm_role: {GetBit(actualData, 16)}");
            Console.WriteLine($"dev1_blm_connect_state: {GetBit(actualData, 17)}");
            Console.WriteLine($"dev1_blm_indicate_state: {GetBit(actualData, 18)}");
            Console.WriteLine($"dev1_blm_notify_state: {GetBit(actualData, 19)}");
            Console.WriteLine($"dev1_blm_mtu_state: {GetBit(actualData, 20)}");
            Console.WriteLine($"dev1_blm_author_state: {GetBits(actualData, 21, 3)}");
            Console.WriteLine($"dev1_blm_mtu: {actualData[3]} bytes");
            Console.WriteLine($"dev1_blm_disconnect_reason: {actualData[4]}");
            Console.WriteLine($"dev1_blm_upCnt: {GetBits(actualData, 40, 4)}");
            Console.WriteLine($"dev1_blm_downCnt: {GetBits(actualData, 44, 4)}");
            Console.WriteLine($"dev1_blm_crcErrorRate: {actualData[6]}%");
            Console.WriteLine($"dev1_blm_lostPacketRate: {actualData[7]}%");
            Console.WriteLine($"dev1_con_interval: {actualData[8]} ms");
            Console.WriteLine($"dev1_con_latency: {actualData[9]}");
            Console.WriteLine($"dev1_con_timeout: {actualData[10]} ms");

            Console.WriteLine("--- 设备2状态 (字节11-19) ---");
            Console.WriteLine($"dev2_blm_handle: {actualData[11]}");
            Console.WriteLine($"dev2_blm_role: {GetBit(actualData, 96)}");
            Console.WriteLine($"dev2_blm_connect_state: {GetBit(actualData, 97)}");
            Console.WriteLine($"dev2_blm_indicate_state: {GetBit(actualData, 98)}");
            Console.WriteLine($"dev2_blm_notify_state: {GetBit(actualData, 99)}");
            Console.WriteLine($"dev2_blm_mtu_state: {GetBit(actualData, 100)}");
            Console.WriteLine($"dev2_blm_author_state: {GetBits(actualData, 101, 3)}");
            Console.WriteLine($"dev2_blm_mtu: {actualData[13]} bytes");
            Console.WriteLine($"dev2_blm_disconnect_reason: {actualData[14]}");
            Console.WriteLine($"dev2_blm_upCnt: {GetBits(actualData, 120, 4)}");
            Console.WriteLine($"dev2_blm_downCnt: {GetBits(actualData, 124, 4)}");
            Console.WriteLine($"dev2_blm_crcErrorRate: {actualData[16]}%");
            Console.WriteLine($"dev2_blm_lostPacketRate: {actualData[17]}%");
            Console.WriteLine($"dev2_con_interval: {actualData[18]} ms");
            Console.WriteLine($"dev2_con_latency: {actualData[19]}");
            Console.WriteLine($"dev2_con_timeout: {actualData[20]} ms");

            Console.WriteLine("--- 设备3状态 (字节21-29) ---");
            Console.WriteLine($"dev3_blm_handle: {actualData[21]}");
            Console.WriteLine($"dev3_blm_role: {GetBit(actualData, 176)}");
            Console.WriteLine($"dev3_blm_connect_state: {GetBit(actualData, 177)}");
            Console.WriteLine($"dev3_blm_indicate_state: {GetBit(actualData, 178)}");
            Console.WriteLine($"dev3_blm_notify_state: {GetBit(actualData, 179)}");
            Console.WriteLine($"dev3_blm_mtu_state: {GetBit(actualData, 180)}");
            Console.WriteLine($"dev3_blm_author_state: {GetBits(actualData, 181, 3)}");
            Console.WriteLine($"dev3_blm_mtu: {actualData[23]} bytes");
            Console.WriteLine($"dev3_blm_disconnect_reason: {actualData[24]}");
            Console.WriteLine($"dev3_blm_upCnt: {GetBits(actualData, 200, 4)}");
            Console.WriteLine($"dev3_blm_downCnt: {GetBits(actualData, 204, 4)}");
            Console.WriteLine($"dev3_blm_crcErrorRate: {actualData[26]}%");
            Console.WriteLine($"dev3_blm_lostPacketRate: {actualData[27]}%");
            Console.WriteLine($"dev3_con_interval: {actualData[28]} ms");
            Console.WriteLine($"dev3_con_latency: {actualData[29]}");
            Console.WriteLine($"dev3_con_timeout: {actualData[30]} ms");

            // 字节28: linBusStatus
            Console.WriteLine("--- LIN总线状态 (字节28) ---");
            Console.WriteLine($"m_lin_status: {GetBit(actualData, 248)}");
            Console.WriteLine($"l_lin_status: {GetBit(actualData, 249)}");
            Console.WriteLine($"r_lin_status: {GetBit(actualData, 250)}");
            Console.WriteLine($"b_lin_status: {GetBit(actualData, 251)}");
            Console.WriteLine($"antLowPower: {GetBit(actualData, 252)}");
            Console.WriteLine($"isAntLowPower: {GetBit(actualData, 253)}");
            Console.WriteLine($"antShortCircuit: {GetBit(actualData, 254)}");
            Console.WriteLine($"isShortCircuit: {GetBit(actualData, 255)}");

            // 字节29: antVolt
            Console.WriteLine("--- 系统信息 ---");
            Console.WriteLine($"antVolt: {actualData[29]} V");

            // 字节30: chipRstReason + heartBeat
            Console.WriteLine($"chipRstReason: {GetBits(actualData, 264, 4)}");
            Console.WriteLine($"heartBeat: {GetBits(actualData, 268, 4)}");

            // 字节31: mbl_sw_ver
            Console.WriteLine($"mbl_sw_ver: {actualData[31]}");

            // 字节32: userRstReason
            Console.WriteLine($"userRstReason: {actualData[32]}");

            // 字节33: extral_info
            Console.WriteLine("--- 额外信息 (字节33) ---");
            Console.WriteLine($"antHighPower: {GetBit(actualData, 288)}");
            Console.WriteLine($"isAntHighPower: {GetBit(actualData, 289)}");
            Console.WriteLine($"antHighPowerClosed: {GetBit(actualData, 290)}");
            Console.WriteLine($"antLowPowerClosed: {GetBit(actualData, 291)}");
            Console.WriteLine($"adv_cfg_status: {GetBit(actualData, 292)}");
            Console.WriteLine($"scan_cfg_status: {GetBit(actualData, 293)}");
            Console.WriteLine($"uartSendRetryOverflow: {GetBit(actualData, 294)}");
            Console.WriteLine($"anchor_pw_ctrl: {GetBit(actualData, 295)}");

            // 字节34-51: con_obj_mac[3][6]
            Console.WriteLine("--- 连接1 MAC地址 (字节34-39) ---");
            Console.WriteLine($"conn1_mac: {actualData[39]:X2}:{actualData[38]:X2}:{actualData[37]:X2}:{actualData[36]:X2}:{actualData[35]:X2}:{actualData[34]:X2}");

            Console.WriteLine("--- 连接2 MAC地址 (字节40-45) ---");
            Console.WriteLine($"conn2_mac: {actualData[45]:X2}:{actualData[44]:X2}:{actualData[43]:X2}:{actualData[42]:X2}:{actualData[41]:X2}:{actualData[40]:X2}");

            Console.WriteLine("--- 连接3 MAC地址 (字节46-51) ---");
            Console.WriteLine($"conn3_mac: {actualData[51]:X2}:{actualData[50]:X2}:{actualData[49]:X2}:{actualData[48]:X2}:{actualData[47]:X2}:{actualData[46]:X2}");

            // 字节52-55: trans_infoSend
            Console.WriteLine("--- 传输调试信息 (字节52-55) ---");
            Console.WriteLine($"bleTxupCnt0: {GetBits(actualData, 440, 4)}");
            Console.WriteLine($"bleTxupCnt1: {GetBits(actualData, 444, 4)}");
            Console.WriteLine($"bleTxupCnt2: {GetBits(actualData, 448, 4)}");
            Console.WriteLine($"bleRxdownCnt0: {GetBits(actualData, 452, 4)}");
            Console.WriteLine($"bleRxdownCnt1: {GetBits(actualData, 456, 4)}");
            Console.WriteLine($"bleRxdownCnt2: {GetBits(actualData, 460, 4)}");
            Console.WriteLine($"uartToble_overflow0: {GetBit(actualData, 464)}");
            Console.WriteLine($"uartToble_overflow1: {GetBit(actualData, 465)}");
            Console.WriteLine($"uartToble_overflow2: {GetBit(actualData, 466)}");
            Console.WriteLine($"bleTouart_overflow: {GetBit(actualData, 467)}");
            Console.WriteLine($"mble_XOSC_LF_error: {GetBit(actualData, 468)}");
            Console.WriteLine($"userDis_reason: {GetBits(actualData, 469, 3)}");
        }

        /// <summary>
        /// 解析RSSIData帧数据
        /// </summary>
        private static void ParseRSSIDataFrame(SerialFrame frame)
        {
            Console.WriteLine("=== 解析RSSIData帧 (15指令) ===");

            byte[] data = frame.Data;
            Console.WriteLine($"原始数据 ({data.Length} 字节):");
            for (int i = 0; i < data.Length; i++)
            {
                Console.Write($"{data[i]:X2} ");
                if ((i + 1) % 16 == 0) Console.WriteLine();
            }
            Console.WriteLine();

            // 解析各个信号 (DBC 偏移是相对于 cmd 之后的数据起点)
            Console.WriteLine("解析结果:");

            // 为避免混淆，把去掉第一个 CMD 字节后的有效负载拷贝出来 (payload[0] == 原始 data 的 data[1])
            byte[] payload = new byte[Math.Max(0, data.Length - 1)];
            if (payload.Length > 0) Array.Copy(data, 1, payload, 0, payload.Length);

            // 连接ID信息（在 payload 起始处）
            Console.WriteLine("--- 连接ID信息 ---");
            // 辅助函数：安全读取
            string ReadUInt16Safe(byte[] arr, int idx)
            {
                if (arr != null && arr.Length >= idx + 2) return BitConverter.ToUInt16(arr, idx).ToString();
                return "N/A";
            }
            string ReadByteSafe(byte[] arr, int idx)
            {
                if (arr != null && arr.Length > idx) return arr[idx].ToString();
                return "N/A";
            }
            string ReadRssisafe(byte[] arr, int idx)
            {
                if (arr != null && arr.Length > idx) return DecodeRSSI(arr[idx]) + " dBm";
                return "N/A";
            }

            Console.WriteLine($"conn1_id: {ReadUInt16Safe(payload, 0)}");           // payload[0..1] == D1 00 -> 0x00D1
            Console.WriteLine($"conn2_id: {ReadUInt16Safe(payload, 6)}");           // payload[6..7]
            Console.WriteLine($"conn3_id: {ReadUInt16Safe(payload, 12)}");          // payload[12..13]
            Console.WriteLine($"conn1_8bitID: {ReadByteSafe(payload, 18)}");         // payload[18]
            Console.WriteLine($"conn2_8bitID: {ReadByteSafe(payload, 23)}");         // payload[23]
            Console.WriteLine($"conn3_8bitID: {ReadByteSafe(payload, 28)}");         // payload[28]

            Console.WriteLine("--- 连接1滤波RSSI ---");
            Console.WriteLine($"conn1_filtered_master_rssi: {ReadRssisafe(payload, 2)}");  // payload[2] == C2
            Console.WriteLine($"conn1_filtered_left_rssi: {ReadRssisafe(payload, 3)}");    // payload[3]
            Console.WriteLine($"conn1_filtered_right_rssi: {ReadRssisafe(payload, 4)}");   // payload[4]
            Console.WriteLine($"conn1_filtered_back_rssi: {ReadRssisafe(payload, 5)}");    // payload[5]

            Console.WriteLine("--- 连接2滤波RSSI ---");
            Console.WriteLine($"conn2_filtered_master_rssi: {ReadRssisafe(payload, 8)}");  // payload[8]
            Console.WriteLine($"conn2_filtered_left_rssi: {ReadRssisafe(payload, 9)}");    // payload[9]
            Console.WriteLine($"conn2_filtered_right_rssi: {ReadRssisafe(payload, 10)}");  // payload[10]
            Console.WriteLine($"conn2_filtered_back_rssi: {ReadRssisafe(payload, 11)}");   // payload[11]

            Console.WriteLine("--- 连接3滤波RSSI ---");
            Console.WriteLine($"conn3_filtered_master_rssi: {ReadRssisafe(payload, 14)}"); // payload[14]
            Console.WriteLine($"conn3_filtered_left_rssi: {ReadRssisafe(payload, 15)}");   // payload[15]
            Console.WriteLine($"conn3_filtered_right_rssi: {ReadRssisafe(payload, 16)}");  // payload[16]
            Console.WriteLine($"conn3_filtered_back_rssi: {ReadRssisafe(payload, 17)}");   // payload[17]

            Console.WriteLine("--- 连接1原始RSSI ---");
            Console.WriteLine($"conn1_raw_master_rssi: {ReadRssisafe(payload, 19)}");     // payload[19]
            Console.WriteLine($"conn1_raw_left_rssi: {ReadRssisafe(payload, 20)}");       // payload[20]
            Console.WriteLine($"conn1_raw_right_rssi: {ReadRssisafe(payload, 21)}");      // payload[21]
            Console.WriteLine($"conn1_raw_back_rssi: {ReadRssisafe(payload, 22)}");       // payload[22]

            Console.WriteLine("--- 连接2原始RSSI ---");
            Console.WriteLine($"conn2_raw_master_rssi: {ReadRssisafe(payload, 24)}");     // payload[24]
            Console.WriteLine($"conn2_raw_left_rssi: {ReadRssisafe(payload, 25)}");       // payload[25]
            Console.WriteLine($"conn2_raw_right_rssi: {ReadRssisafe(payload, 26)}");      // payload[26]
            Console.WriteLine($"conn2_raw_back_rssi: {ReadRssisafe(payload, 27)}");       // payload[27]

            Console.WriteLine("--- 连接3原始RSSI ---");
            Console.WriteLine($"conn3_raw_master_rssi: {ReadRssisafe(payload, 30)}");     // payload[30]
            Console.WriteLine($"conn3_raw_left_rssi: {ReadRssisafe(payload, 31)}");       // payload[31]
            Console.WriteLine($"conn3_raw_right_rssi: {ReadRssisafe(payload, 32)}");      // payload[32]
            Console.WriteLine($"conn3_raw_back_rssi: {ReadRssisafe(payload, 33)}");       // payload[33]
        }

        /// <summary>
        /// 解码RSSI值 (直接显示8位有符号数)
        /// </summary>
        private static int DecodeRSSI(byte rawValue)
        {
            // 直接将字节当作有符号8位数显示
            return (sbyte)rawValue;
        }

        /// <summary>
        /// 获取指定位的值
        /// </summary>
        private static int GetBit(byte[] data, int bitPosition)
        {
            int byteIndex = bitPosition / 8;
            int bitIndex = bitPosition % 8;
            if (byteIndex >= data.Length) return 0;
            return (data[byteIndex] & (1 << bitIndex)) != 0 ? 1 : 0;
        }

        /// <summary>
        /// 获取指定位范围的值
        /// </summary>
        private static int GetBits(byte[] data, int startBit, int length)
        {
            int value = 0;
            for (int i = 0; i < length; i++)
            {
                int bit = GetBit(data, startBit + i);
                value |= bit << i;
            }
            return value;
        }

        /// <summary>
        /// 串口发送功能自动化测试
        /// </summary>
        static async Task RunSerialSendTestAsync()
        {
            Console.WriteLine("\n3. 串口发送功能测试");
            Console.WriteLine("====================");

            // 设置依赖注入
            var services = new ServiceCollection();
            services.AddLogging(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Information));
            services.AddSingleton<ISerialService, SerialService>();

            var serviceProvider = services.BuildServiceProvider();
            var serialService = serviceProvider.GetRequiredService<ISerialService>();

            try
            {
                // 1. 获取可用串口
                Console.WriteLine("1. 获取可用串口...");
                var ports = serialService.GetAvailablePorts();
                Console.WriteLine($"找到 {ports.Length} 个串口:");
                foreach (var port in ports)
                {
                    Console.WriteLine($"  - {port.DisplayName}");
                }

                if (ports.Length == 0)
                {
                    Console.WriteLine("没有找到可用的串口，跳过发送测试");
                    return;
                }

                // 2. 连接串口COM15
                Console.WriteLine("\n2. 连接串口: COM15");
                bool connected = await serialService.ConnectAsync("COM15", 115200, Parity.None, 8, StopBits.One);
                Console.WriteLine($"连接结果: {(connected ? "成功" : "失败")}");

                if (!connected)
                {
                    Console.WriteLine("无法连接串口COM15，跳过发送测试");
                    return;
                }

                // 设置接收事件处理
                serialService.DataReceived += (sender, data) =>
                {
                    Console.WriteLine($"[接收] {data.Length} 字节: {BitConverter.ToString(data)}");
                    string ascii = System.Text.Encoding.ASCII.GetString(data);
                    Console.WriteLine($"[接收] ASCII: '{ascii}'");
                };

                // 3. 测试ASCII发送
                Console.WriteLine("\n3. 测试ASCII发送");
                string asciiData = "Hello World";
                Console.WriteLine($"发送ASCII数据: '{asciiData}'");
                bool asciiResult = await serialService.SendStringAsync(asciiData);
                Console.WriteLine($"ASCII发送结果: {(asciiResult ? "成功" : "失败")}");

                await Task.Delay(100); // 等待一下

                // 4. 测试HEX发送
                Console.WriteLine("\n4. 测试HEX发送");
                byte[] hexData = new byte[] { 0xAA, 0x55, 0x01, 0x02, 0x03 };
                Console.WriteLine($"发送HEX数据: {BitConverter.ToString(hexData)}");
                bool hexResult = await serialService.SendDataAsync(hexData);
                Console.WriteLine($"HEX发送结果: {(hexResult ? "成功" : "失败")}");

                await Task.Delay(100); // 等待一下

                // 5. 测试多次发送
                Console.WriteLine("\n5. 测试多次发送");
                for (int i = 0; i < 3; i++)
                {
                    byte[] testData = new byte[] { (byte)(0x10 + i), 0x20, 0x30 };
                    Console.WriteLine($"发送包 {i + 1}: {BitConverter.ToString(testData)}");
                    bool result = await serialService.SendDataAsync(testData);
                    Console.WriteLine($"结果: {(result ? "成功" : "失败")}");
                    await Task.Delay(200);
                }

                // 6. 断开连接
                Console.WriteLine("\n6. 断开串口连接");
                await serialService.DisconnectAsync();
                Console.WriteLine("串口已断开");

                Console.WriteLine("\n串口发送功能测试完成");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"串口发送测试出错: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }
        }

        static void RunSignalConversionTest()
        {
            Console.WriteLine("\n=== 信号转换测试 ===");

            try
            {
                // 测试8位有符号信号的转换逻辑
                int signalLength = 8;
                int physicalValue = -50;

                // 模拟OnSignalActualValueChanged中的逻辑
                int rawValue = physicalValue; // 假设scale=1, offset=0

                // 对于有符号数
                int maxValue = (1 << signalLength) - 1;  // 255
                int minValue = -(1 << (signalLength - 1)); // -128

                Console.WriteLine($"原始rawValue: {rawValue}");
                Console.WriteLine($"maxValue: {maxValue}, minValue: {minValue}");

                // 确保在范围内
                if (rawValue > maxValue) rawValue = maxValue;
                if (rawValue < minValue) rawValue = minValue;

                Console.WriteLine($"范围检查后rawValue: {rawValue}");

                // 转换为无符号表示
                rawValue &= ((1 << signalLength) - 1);
                Console.WriteLine($"无符号转换后rawValue: {rawValue}");

                // 显示十六进制
                string rawHex = rawValue.ToString("X2");
                Console.WriteLine($"RawHex: {rawHex}");

                // 测试反向转换（OnSignalRawHexChanged中的逻辑）
                Console.WriteLine("\n--- 反向转换测试 ---");
                int parsedValue = Convert.ToInt32(rawHex, 16);
                Console.WriteLine($"从Hex解析的值: {parsedValue}");

                // 检查是否需要符号扩展
                if ((parsedValue & (1 << (signalLength - 1))) != 0)
                {
                    parsedValue |= ~((1 << signalLength) - 1);
                    Console.WriteLine($"符号扩展后: {parsedValue}");
                }

                Console.WriteLine($"最终物理值: {parsedValue}");

                Console.WriteLine("✓ 信号转换测试完成");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"信号转换测试出错: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }
        }
    }
}