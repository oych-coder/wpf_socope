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
            DebugLog.WriteLine("YAML协议定义测试程序");
            DebugLog.WriteLine("========================");

            // 运行YAML格式测试
            await RunYamlProtocolTestAsync();

            // 运行Log文件解析测试
            await RunLogParserTestAsync();

            // 运行串口发送功能测试
            await RunSerialSendTestAsync();

            // 运行信号转换测试
            RunSignalConversionTest();

            // 运行RawSendViewModel列表发送测试
            DebugLog.WriteLine("\n=== RawSendViewModel 列表发送测试 ===");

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

                DebugLog.WriteLine("1. 添加测试数据到发送列表");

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

                DebugLog.WriteLine($"添加了 {rawSendViewModel.SendItems.Count} 个发送项目");

                // 显示列表内容
                foreach (var item in rawSendViewModel.SendItems)
                {
                    DebugLog.WriteLine($"  项目 {item.Index}: {item.Data}, 类型: {item.Type}, 次数: {item.Count}, 间隔: {item.Interval}ms");
                }

                DebugLog.WriteLine("\n2. 测试顺序发送模式");

                // 设置顺序发送
                rawSendViewModel.IsParallelMode = false;
                rawSendViewModel.StopOnFailure = false;

                // 注意：这里不会实际发送，因为串口没有连接
                // 我们只是测试方法调用是否会死锁
                DebugLog.WriteLine("开始顺序发送测试...");

                var startTime = DateTime.Now;
                var timeoutTask = Task.Delay(5000); // 5秒超时

                // 创建一个Task来包装Execute调用
                var sendTask = Task.Run(() => rawSendViewModel.SendListCommand.Execute(null));

                var completedTask = await Task.WhenAny(sendTask, timeoutTask);

                if (completedTask == timeoutTask)
                {
                    DebugLog.WriteLine("❌ 顺序发送测试超时（可能死锁）");
                }
                else
                {
                    var elapsed = DateTime.Now - startTime;
                    DebugLog.WriteLine($"✓ 顺序发送测试完成，耗时: {elapsed.TotalMilliseconds:F0}ms");
                }

                DebugLog.WriteLine("\n3. 测试并行发送模式");

                // 重置项目状态
                foreach (var item in rawSendViewModel.SendItems)
                {
                    item.Status = serial_scope_wpf.Models.SendStatus.Pending;
                }

                // 设置并行发送
                rawSendViewModel.IsParallelMode = true;
                rawSendViewModel.StopOnFailure = false;

                DebugLog.WriteLine("开始并行发送测试...");

                startTime = DateTime.Now;
                timeoutTask = Task.Delay(5000); // 5秒超时
                sendTask = Task.Run(() => rawSendViewModel.SendListCommand.Execute(null));

                completedTask = await Task.WhenAny(sendTask, timeoutTask);

                if (completedTask == timeoutTask)
                {
                    DebugLog.WriteLine("❌ 并行发送测试超时（可能死锁）");
                }
                else
                {
                    var elapsed = DateTime.Now - startTime;
                    DebugLog.WriteLine($"✓ 并行发送测试完成，耗时: {elapsed.TotalMilliseconds:F0}ms");
                }

                DebugLog.WriteLine("\nRawSendViewModel测试完成");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"RawSendViewModel测试出错: {ex.Message}");
                DebugLog.WriteLine(ex.StackTrace);
            }

            DebugLog.WriteLine("\n按任意键退出...");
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
                DebugLog.WriteLine("1. 加载YAML协议定义...");
                string protocolPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "serial_scope_wpf", "External", "protocol.yaml");
                protocolPath = Path.GetFullPath(protocolPath);

                if (!File.Exists(protocolPath))
                {
                    DebugLog.WriteLine($"协议文件不存在: {protocolPath}");
                    return;
                }

                await parser.LoadProtocolDefinitionAsync(protocolPath);
                DebugLog.WriteLine($"✓ 成功加载协议定义: {protocolPath}\n");

                // 2. 显示加载的帧信息
                DebugLog.WriteLine("2. 加载的帧信息:");
                var frames = parser.GetAllFrameDefinitions();
                foreach (var frame in frames)
                {
                    DebugLog.WriteLine($"  帧: {frame.Name} (ID: 0x{frame.Id:X2}, DLC: {frame.Dlc})");
                    DebugLog.WriteLine($"    描述: {frame.Comment}");
                    DebugLog.WriteLine($"    校验: {frame.ChecksumType}");
                    DebugLog.WriteLine($"    信号数量: {frame.Signals.Count}");

                    foreach (var signal in frame.Signals)
                    {
                        DebugLog.WriteLine($"      - {signal.Name}: {signal.StartBit}:{signal.Length}位, {signal.Unit}, {signal.Comment}");
                        if (signal.EnumValues != null && signal.EnumValues.Any())
                        {
                            DebugLog.WriteLine($"        枚举: {string.Join(", ", signal.EnumValues.Select(e => $"{e.Key}={e.Value}"))}");
                        }
                    }
                    DebugLog.WriteLine();
                }

                // 3. 测试数据解析
                DebugLog.WriteLine("3. 测试数据解析:");

                // BLE心跳包测试数据: 0x01, 0x01, 0x50, 0xCE, 0x82
                // 帧ID: 0x01, 设备状态: 1, 电池: 40%, RSSI: -50, 温度: 25°C, 校验和: 0x82
                byte[] heartbeatData = new byte[] { 0x01, 0x01, 0x50, 0xCE, 0x82 };
                var parsedFrame = parser.ParseFrame(heartbeatData);

                if (parsedFrame != null)
                {
                    DebugLog.WriteLine($"✓ 成功解析帧: {parsedFrame.FrameName}");
                    DebugLog.WriteLine($"  校验结果: {(parsedFrame.IsValid ? "通过" : "失败")}");

                    foreach (var signal in parsedFrame.Signals)
                    {
                        string enumDesc = string.IsNullOrEmpty(signal.EnumDescription) ? "" : $" ({signal.EnumDescription})";
                        DebugLog.WriteLine($"  {signal.Name}: {signal.PhysicalValue:F2} {signal.Unit}{enumDesc}");
                    }
                }
                else
                {
                    DebugLog.WriteLine("✗ 解析失败");
                }

                DebugLog.WriteLine();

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
                    DebugLog.WriteLine($"✓ 成功解析传感器数据帧: {parsedFrame.FrameName}");
                    DebugLog.WriteLine($"  校验结果: {(parsedFrame.IsValid ? "通过" : "失败")}");

                    foreach (var signal in parsedFrame.Signals)
                    {
                        DebugLog.WriteLine($"  {signal.Name}: {signal.PhysicalValue:F3} {signal.Unit}");
                    }
                }

                DebugLog.WriteLine("\n=== YAML协议测试完成 ===");

                // 4. 测试帧同步器
                await TestFrameSynchronizerAsync(serviceProvider);

            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"YAML测试过程中发生错误: {ex.Message}");
                DebugLog.WriteLine($"堆栈跟踪: {ex.StackTrace}");
            }
        }

        static async Task TestFrameSynchronizerAsync(ServiceProvider serviceProvider)
        {
            DebugLog.WriteLine("\n4. 测试帧同步器 (新协议格式):");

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
                DebugLog.WriteLine($"计算得CRC16: {crc[0]:X2} {crc[1]:X2}");

                byte[] testFrame = new byte[] {
                    0x55, 0xAA,  // 帧头
                    0x03, 0x00,  // length_L=3, length_H=0
                    0xFC, 0xFF,  // ~length_L, ~length_H
                    0x01,        // cmd
                    0x12, 0x34,  // data
                    crc[0], crc[1]  // CRC16
                };

                DebugLog.WriteLine($"测试帧数据: {BitConverter.ToString(testFrame)}");
                DebugLog.WriteLine($"帧格式: 55 AA 03 00 FC FF 01 12 34 4B 8F");

                // 测试帧同步
                var extractedFrames = synchronizer.ProcessData(testFrame).ToList();

                if (extractedFrames.Count > 0)
                {
                    DebugLog.WriteLine($"✓ 帧同步成功，提取到 {extractedFrames.Count} 个帧");
                    for (int i = 0; i < extractedFrames.Count; i++)
                    {
                        var frame = extractedFrames[i];
                        DebugLog.WriteLine($"  帧 {i + 1}: {BitConverter.ToString(frame)} (长度: {frame.Length})");

                        // 尝试解析帧内容
                        var parsedFrame = parser.ParseFrame(frame);
                        if (parsedFrame != null)
                        {
                            DebugLog.WriteLine($"    解析结果: {parsedFrame.FrameName}, 校验: {(parsedFrame.IsValid ? "通过" : "失败")}");
                        }
                    }
                }
                else
                {
                    DebugLog.WriteLine("✗ 帧同步失败，未提取到有效帧");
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

                DebugLog.WriteLine($"\n测试无效帧: {BitConverter.ToString(invalidFrame)}");
                var invalidExtracted = synchronizer.ProcessData(invalidFrame).ToList();

                if (invalidExtracted.Count == 0)
                {
                    DebugLog.WriteLine("✓ 无效帧正确被过滤（CRC校验失败）");
                }
                else
                {
                    DebugLog.WriteLine($"✗ 无效帧未被过滤，提取到 {invalidExtracted.Count} 个帧");
                }

                DebugLog.WriteLine("\n=== 帧同步器测试完成 ===");

            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"帧同步器测试错误: {ex.Message}");
                DebugLog.WriteLine($"堆栈跟踪: {ex.StackTrace}");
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
            DebugLog.WriteLine("\n4. 串口Log文件解析测试");
            DebugLog.WriteLine("========================");

            try
            {
                // 创建Log解析器
                var logParser = new SerialLogParser();

                // Log文件路径
                string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "serial_scope_wpf", "External", "Logs", "trace-20260105-17-07-46.txt");
                logPath = Path.GetFullPath(logPath);

                if (!File.Exists(logPath))
                {
                    DebugLog.WriteLine($"Log文件不存在: {logPath}");
                    return;
                }

                DebugLog.WriteLine($"解析Log文件: {logPath}");

                // 解析Log文件
                var frames = logParser.ParseLogFile(logPath);

                DebugLog.WriteLine($"成功解析 {frames.Count} 个帧");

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
                DebugLog.WriteLine("\n帧类型统计:");
                foreach (var kvp in frameTypeStats.OrderBy(x => x.Key))
                {
                    DebugLog.WriteLine($"  0x{kvp.Key:X2}: {kvp.Value} 帧");
                }

                // 显示CMD统计
                DebugLog.WriteLine("\nCMD统计 (TX/RX):");
                foreach (var kvp in cmdStats.OrderBy(x => x.Key))
                {
                    var stats = kvp.Value;
                    DebugLog.WriteLine($"  0x{kvp.Key:X2}: {stats.txCount}/{stats.rxCount}");
                }

                // 显示前10个帧的详细信息
                DebugLog.WriteLine("\n前10个帧详情:");
                for (int i = 0; i < Math.Min(10, frames.Count); i++)
                {
                    var frame = frames[i];
                    DebugLog.WriteLine($"  {i + 1}. {frame.Timestamp:HH:mm:ss.fff} {frame.Direction} Type:0x{frame.FrameType:X2} Cmd:0x{frame.Cmd:X2} DataLen:{frame.Data.Length}");
                }

                // 验证16指令与A7指令的关系
                var cmd16Frames = frames.Where(f => f.Cmd == 0x16).ToList();
                var cmd15Frames = frames.Where(f => f.Cmd == 0x15).ToList();
                var cmdA7Frames = frames.Where(f => f.Cmd == 0xA7).ToList();

                DebugLog.WriteLine($"\nCMD 0x15 (15指令): {cmd15Frames.Count} 帧");
                DebugLog.WriteLine($"CMD 0xA7 (A7指令): {cmdA7Frames.Count} 帧");

                // 解析第一个15指令帧
                if (cmd15Frames.Any())
                {
                    DebugLog.WriteLine("\n--- 解析第一个15指令 (RSSIData) ---");
                    ParseRSSIDataFrame(cmd15Frames.First());
                }

                // 解析第一个A7指令帧
                if (cmdA7Frames.Any())
                {
                    DebugLog.WriteLine("\n--- 解析第一个A7指令 (BLMEventState) ---");
                    ParseBLMEventStateFrame(cmdA7Frames.First());
                }

                    // 小型回放演示（内存版）
                    DebugLog.WriteLine();
                    await RunReplayDemoAsync(logPath);

                DebugLog.WriteLine("\n=== Log文件解析测试完成 ===");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"Log解析测试失败: {ex.Message}");
                DebugLog.WriteLine($"堆栈跟踪: {ex.StackTrace}");
            }
        }

        static async Task RunReplayDemoAsync(string logPath)
        {
            DebugLog.WriteLine("\n=== 回放演示（内存版） ===");
            var replay = new ReplayService();
            replay.FrameReady += (frame) =>
            {
                // 仅显示少量信息以示范，订阅者在UI端需通过 Dispatcher 更新界面
                DebugLog.WriteLine($"[REPLAY] {frame.Timestamp:HH:mm:ss.fff} {frame.Direction} Cmd:0x{frame.Cmd:X2} Len:{frame.Data.Length}");
            };

            replay.PlaybackStopped += () => DebugLog.WriteLine("[REPLAY] 播放停止");

            DebugLog.WriteLine("加载回放文件...");
            await replay.LoadAsync(logPath);
            DebugLog.WriteLine("设置速度为 10x 并开始播放（演示 2 秒）...");
            replay.SetSpeed(10.0);
            replay.Start();

            // 播放短时间以验证功能
            await Task.Delay(2000);

            DebugLog.WriteLine("暂停回放...");
            replay.Pause();

            await Task.Delay(500);

            DebugLog.WriteLine("恢复回放并在 2 秒后停止...");
            replay.Resume();
            await Task.Delay(2000);

            replay.Stop();
            DebugLog.WriteLine("回放演示完成。\n");
        }

        /// <summary>
        /// 解析BLMEventState帧数据
        /// </summary>
        private static void ParseBLMEventStateFrame(SerialFrame frame)
        {
            DebugLog.WriteLine("=== 解析BLMEventState帧 (A7指令) ===");

            byte[] data = frame.Data;
            DebugLog.WriteLine($"原始数据 ({data.Length} 字节):");
            for (int i = 0; i < data.Length; i++)
            {
                Console.Write($"{data[i]:X2} ");
                if ((i + 1) % 16 == 0) DebugLog.WriteLine();
            }
            DebugLog.WriteLine();

            // 注意：data[0]是CMD (0xA7)，数据从data[1]开始
            // 跳过CMD字节，从实际数据开始解析
            if (data.Length < 2)
            {
                DebugLog.WriteLine("数据长度不足，无法解析");
                return;
            }

            byte[] actualData = new byte[data.Length - 1];
            Array.Copy(data, 1, actualData, 0, actualData.Length);

            // 解析各个信号 (根据新的DBC定义匹配C结构体)
            DebugLog.WriteLine("解析结果:");

            // 字节0: blmEvent_state_t 前5个字段
            DebugLog.WriteLine("--- 系统状态 (字节0) ---");
            DebugLog.WriteLine($"blm_adv_stat: {GetBit(actualData, 0)}");
            DebugLog.WriteLine($"blm_fob_scan: {GetBit(actualData, 1)}");
            DebugLog.WriteLine($"blm_fob_mode: {GetBits(actualData, 2, 2)}");
            DebugLog.WriteLine($"blm_fob_learn: {GetBits(actualData, 4, 3)}");
            DebugLog.WriteLine($"syste_state: {GetBit(actualData, 7)}");

            // 字节1-27: dev_state[3] - 3个XPbleStatus_t结构体
            DebugLog.WriteLine("--- 设备1状态 (字节1-9) ---");
            DebugLog.WriteLine($"dev1_blm_handle: {actualData[1]}");
            DebugLog.WriteLine($"dev1_blm_role: {GetBit(actualData, 16)}");
            DebugLog.WriteLine($"dev1_blm_connect_state: {GetBit(actualData, 17)}");
            DebugLog.WriteLine($"dev1_blm_indicate_state: {GetBit(actualData, 18)}");
            DebugLog.WriteLine($"dev1_blm_notify_state: {GetBit(actualData, 19)}");
            DebugLog.WriteLine($"dev1_blm_mtu_state: {GetBit(actualData, 20)}");
            DebugLog.WriteLine($"dev1_blm_author_state: {GetBits(actualData, 21, 3)}");
            DebugLog.WriteLine($"dev1_blm_mtu: {actualData[3]} bytes");
            DebugLog.WriteLine($"dev1_blm_disconnect_reason: {actualData[4]}");
            DebugLog.WriteLine($"dev1_blm_upCnt: {GetBits(actualData, 40, 4)}");
            DebugLog.WriteLine($"dev1_blm_downCnt: {GetBits(actualData, 44, 4)}");
            DebugLog.WriteLine($"dev1_blm_crcErrorRate: {actualData[6]}%");
            DebugLog.WriteLine($"dev1_blm_lostPacketRate: {actualData[7]}%");
            DebugLog.WriteLine($"dev1_con_interval: {actualData[8]} ms");
            DebugLog.WriteLine($"dev1_con_latency: {actualData[9]}");
            DebugLog.WriteLine($"dev1_con_timeout: {actualData[10]} ms");

            DebugLog.WriteLine("--- 设备2状态 (字节11-19) ---");
            DebugLog.WriteLine($"dev2_blm_handle: {actualData[11]}");
            DebugLog.WriteLine($"dev2_blm_role: {GetBit(actualData, 96)}");
            DebugLog.WriteLine($"dev2_blm_connect_state: {GetBit(actualData, 97)}");
            DebugLog.WriteLine($"dev2_blm_indicate_state: {GetBit(actualData, 98)}");
            DebugLog.WriteLine($"dev2_blm_notify_state: {GetBit(actualData, 99)}");
            DebugLog.WriteLine($"dev2_blm_mtu_state: {GetBit(actualData, 100)}");
            DebugLog.WriteLine($"dev2_blm_author_state: {GetBits(actualData, 101, 3)}");
            DebugLog.WriteLine($"dev2_blm_mtu: {actualData[13]} bytes");
            DebugLog.WriteLine($"dev2_blm_disconnect_reason: {actualData[14]}");
            DebugLog.WriteLine($"dev2_blm_upCnt: {GetBits(actualData, 120, 4)}");
            DebugLog.WriteLine($"dev2_blm_downCnt: {GetBits(actualData, 124, 4)}");
            DebugLog.WriteLine($"dev2_blm_crcErrorRate: {actualData[16]}%");
            DebugLog.WriteLine($"dev2_blm_lostPacketRate: {actualData[17]}%");
            DebugLog.WriteLine($"dev2_con_interval: {actualData[18]} ms");
            DebugLog.WriteLine($"dev2_con_latency: {actualData[19]}");
            DebugLog.WriteLine($"dev2_con_timeout: {actualData[20]} ms");

            DebugLog.WriteLine("--- 设备3状态 (字节21-29) ---");
            DebugLog.WriteLine($"dev3_blm_handle: {actualData[21]}");
            DebugLog.WriteLine($"dev3_blm_role: {GetBit(actualData, 176)}");
            DebugLog.WriteLine($"dev3_blm_connect_state: {GetBit(actualData, 177)}");
            DebugLog.WriteLine($"dev3_blm_indicate_state: {GetBit(actualData, 178)}");
            DebugLog.WriteLine($"dev3_blm_notify_state: {GetBit(actualData, 179)}");
            DebugLog.WriteLine($"dev3_blm_mtu_state: {GetBit(actualData, 180)}");
            DebugLog.WriteLine($"dev3_blm_author_state: {GetBits(actualData, 181, 3)}");
            DebugLog.WriteLine($"dev3_blm_mtu: {actualData[23]} bytes");
            DebugLog.WriteLine($"dev3_blm_disconnect_reason: {actualData[24]}");
            DebugLog.WriteLine($"dev3_blm_upCnt: {GetBits(actualData, 200, 4)}");
            DebugLog.WriteLine($"dev3_blm_downCnt: {GetBits(actualData, 204, 4)}");
            DebugLog.WriteLine($"dev3_blm_crcErrorRate: {actualData[26]}%");
            DebugLog.WriteLine($"dev3_blm_lostPacketRate: {actualData[27]}%");
            DebugLog.WriteLine($"dev3_con_interval: {actualData[28]} ms");
            DebugLog.WriteLine($"dev3_con_latency: {actualData[29]}");
            DebugLog.WriteLine($"dev3_con_timeout: {actualData[30]} ms");

            // 字节28: linBusStatus
            DebugLog.WriteLine("--- LIN总线状态 (字节28) ---");
            DebugLog.WriteLine($"m_lin_status: {GetBit(actualData, 248)}");
            DebugLog.WriteLine($"l_lin_status: {GetBit(actualData, 249)}");
            DebugLog.WriteLine($"r_lin_status: {GetBit(actualData, 250)}");
            DebugLog.WriteLine($"b_lin_status: {GetBit(actualData, 251)}");
            DebugLog.WriteLine($"antLowPower: {GetBit(actualData, 252)}");
            DebugLog.WriteLine($"isAntLowPower: {GetBit(actualData, 253)}");
            DebugLog.WriteLine($"antShortCircuit: {GetBit(actualData, 254)}");
            DebugLog.WriteLine($"isShortCircuit: {GetBit(actualData, 255)}");

            // 字节29: antVolt
            DebugLog.WriteLine("--- 系统信息 ---");
            DebugLog.WriteLine($"antVolt: {actualData[29]} V");

            // 字节30: chipRstReason + heartBeat
            DebugLog.WriteLine($"chipRstReason: {GetBits(actualData, 264, 4)}");
            DebugLog.WriteLine($"heartBeat: {GetBits(actualData, 268, 4)}");

            // 字节31: mbl_sw_ver
            DebugLog.WriteLine($"mbl_sw_ver: {actualData[31]}");

            // 字节32: userRstReason
            DebugLog.WriteLine($"userRstReason: {actualData[32]}");

            // 字节33: extral_info
            DebugLog.WriteLine("--- 额外信息 (字节33) ---");
            DebugLog.WriteLine($"antHighPower: {GetBit(actualData, 288)}");
            DebugLog.WriteLine($"isAntHighPower: {GetBit(actualData, 289)}");
            DebugLog.WriteLine($"antHighPowerClosed: {GetBit(actualData, 290)}");
            DebugLog.WriteLine($"antLowPowerClosed: {GetBit(actualData, 291)}");
            DebugLog.WriteLine($"adv_cfg_status: {GetBit(actualData, 292)}");
            DebugLog.WriteLine($"scan_cfg_status: {GetBit(actualData, 293)}");
            DebugLog.WriteLine($"uartSendRetryOverflow: {GetBit(actualData, 294)}");
            DebugLog.WriteLine($"anchor_pw_ctrl: {GetBit(actualData, 295)}");

            // 字节34-51: con_obj_mac[3][6]
            DebugLog.WriteLine("--- 连接1 MAC地址 (字节34-39) ---");
            DebugLog.WriteLine($"conn1_mac: {actualData[39]:X2}:{actualData[38]:X2}:{actualData[37]:X2}:{actualData[36]:X2}:{actualData[35]:X2}:{actualData[34]:X2}");

            DebugLog.WriteLine("--- 连接2 MAC地址 (字节40-45) ---");
            DebugLog.WriteLine($"conn2_mac: {actualData[45]:X2}:{actualData[44]:X2}:{actualData[43]:X2}:{actualData[42]:X2}:{actualData[41]:X2}:{actualData[40]:X2}");

            DebugLog.WriteLine("--- 连接3 MAC地址 (字节46-51) ---");
            DebugLog.WriteLine($"conn3_mac: {actualData[51]:X2}:{actualData[50]:X2}:{actualData[49]:X2}:{actualData[48]:X2}:{actualData[47]:X2}:{actualData[46]:X2}");

            // 字节52-55: trans_infoSend
            DebugLog.WriteLine("--- 传输调试信息 (字节52-55) ---");
            DebugLog.WriteLine($"bleTxupCnt0: {GetBits(actualData, 440, 4)}");
            DebugLog.WriteLine($"bleTxupCnt1: {GetBits(actualData, 444, 4)}");
            DebugLog.WriteLine($"bleTxupCnt2: {GetBits(actualData, 448, 4)}");
            DebugLog.WriteLine($"bleRxdownCnt0: {GetBits(actualData, 452, 4)}");
            DebugLog.WriteLine($"bleRxdownCnt1: {GetBits(actualData, 456, 4)}");
            DebugLog.WriteLine($"bleRxdownCnt2: {GetBits(actualData, 460, 4)}");
            DebugLog.WriteLine($"uartToble_overflow0: {GetBit(actualData, 464)}");
            DebugLog.WriteLine($"uartToble_overflow1: {GetBit(actualData, 465)}");
            DebugLog.WriteLine($"uartToble_overflow2: {GetBit(actualData, 466)}");
            DebugLog.WriteLine($"bleTouart_overflow: {GetBit(actualData, 467)}");
            DebugLog.WriteLine($"mble_XOSC_LF_error: {GetBit(actualData, 468)}");
            DebugLog.WriteLine($"userDis_reason: {GetBits(actualData, 469, 3)}");
        }

        /// <summary>
        /// 解析RSSIData帧数据
        /// </summary>
        private static void ParseRSSIDataFrame(SerialFrame frame)
        {
            DebugLog.WriteLine("=== 解析RSSIData帧 (15指令) ===");

            byte[] data = frame.Data;
            DebugLog.WriteLine($"原始数据 ({data.Length} 字节):");
            for (int i = 0; i < data.Length; i++)
            {
                Console.Write($"{data[i]:X2} ");
                if ((i + 1) % 16 == 0) DebugLog.WriteLine();
            }
            DebugLog.WriteLine();

            // 解析各个信号 (DBC 偏移是相对于 cmd 之后的数据起点)
            DebugLog.WriteLine("解析结果:");

            // 为避免混淆，把去掉第一个 CMD 字节后的有效负载拷贝出来 (payload[0] == 原始 data 的 data[1])
            byte[] payload = new byte[Math.Max(0, data.Length - 1)];
            if (payload.Length > 0) Array.Copy(data, 1, payload, 0, payload.Length);

            // 连接ID信息（在 payload 起始处）
            DebugLog.WriteLine("--- 连接ID信息 ---");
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

            DebugLog.WriteLine($"conn1_id: {ReadUInt16Safe(payload, 0)}");           // payload[0..1] == D1 00 -> 0x00D1
            DebugLog.WriteLine($"conn2_id: {ReadUInt16Safe(payload, 6)}");           // payload[6..7]
            DebugLog.WriteLine($"conn3_id: {ReadUInt16Safe(payload, 12)}");          // payload[12..13]
            DebugLog.WriteLine($"conn1_8bitID: {ReadByteSafe(payload, 18)}");         // payload[18]
            DebugLog.WriteLine($"conn2_8bitID: {ReadByteSafe(payload, 23)}");         // payload[23]
            DebugLog.WriteLine($"conn3_8bitID: {ReadByteSafe(payload, 28)}");         // payload[28]

            DebugLog.WriteLine("--- 连接1滤波RSSI ---");
            DebugLog.WriteLine($"conn1_filtered_master_rssi: {ReadRssisafe(payload, 2)}");  // payload[2] == C2
            DebugLog.WriteLine($"conn1_filtered_left_rssi: {ReadRssisafe(payload, 3)}");    // payload[3]
            DebugLog.WriteLine($"conn1_filtered_right_rssi: {ReadRssisafe(payload, 4)}");   // payload[4]
            DebugLog.WriteLine($"conn1_filtered_back_rssi: {ReadRssisafe(payload, 5)}");    // payload[5]

            DebugLog.WriteLine("--- 连接2滤波RSSI ---");
            DebugLog.WriteLine($"conn2_filtered_master_rssi: {ReadRssisafe(payload, 8)}");  // payload[8]
            DebugLog.WriteLine($"conn2_filtered_left_rssi: {ReadRssisafe(payload, 9)}");    // payload[9]
            DebugLog.WriteLine($"conn2_filtered_right_rssi: {ReadRssisafe(payload, 10)}");  // payload[10]
            DebugLog.WriteLine($"conn2_filtered_back_rssi: {ReadRssisafe(payload, 11)}");   // payload[11]

            DebugLog.WriteLine("--- 连接3滤波RSSI ---");
            DebugLog.WriteLine($"conn3_filtered_master_rssi: {ReadRssisafe(payload, 14)}"); // payload[14]
            DebugLog.WriteLine($"conn3_filtered_left_rssi: {ReadRssisafe(payload, 15)}");   // payload[15]
            DebugLog.WriteLine($"conn3_filtered_right_rssi: {ReadRssisafe(payload, 16)}");  // payload[16]
            DebugLog.WriteLine($"conn3_filtered_back_rssi: {ReadRssisafe(payload, 17)}");   // payload[17]

            DebugLog.WriteLine("--- 连接1原始RSSI ---");
            DebugLog.WriteLine($"conn1_raw_master_rssi: {ReadRssisafe(payload, 19)}");     // payload[19]
            DebugLog.WriteLine($"conn1_raw_left_rssi: {ReadRssisafe(payload, 20)}");       // payload[20]
            DebugLog.WriteLine($"conn1_raw_right_rssi: {ReadRssisafe(payload, 21)}");      // payload[21]
            DebugLog.WriteLine($"conn1_raw_back_rssi: {ReadRssisafe(payload, 22)}");       // payload[22]

            DebugLog.WriteLine("--- 连接2原始RSSI ---");
            DebugLog.WriteLine($"conn2_raw_master_rssi: {ReadRssisafe(payload, 24)}");     // payload[24]
            DebugLog.WriteLine($"conn2_raw_left_rssi: {ReadRssisafe(payload, 25)}");       // payload[25]
            DebugLog.WriteLine($"conn2_raw_right_rssi: {ReadRssisafe(payload, 26)}");      // payload[26]
            DebugLog.WriteLine($"conn2_raw_back_rssi: {ReadRssisafe(payload, 27)}");       // payload[27]

            DebugLog.WriteLine("--- 连接3原始RSSI ---");
            DebugLog.WriteLine($"conn3_raw_master_rssi: {ReadRssisafe(payload, 30)}");     // payload[30]
            DebugLog.WriteLine($"conn3_raw_left_rssi: {ReadRssisafe(payload, 31)}");       // payload[31]
            DebugLog.WriteLine($"conn3_raw_right_rssi: {ReadRssisafe(payload, 32)}");      // payload[32]
            DebugLog.WriteLine($"conn3_raw_back_rssi: {ReadRssisafe(payload, 33)}");       // payload[33]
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
            DebugLog.WriteLine("\n3. 串口发送功能测试");
            DebugLog.WriteLine("====================");

            // 设置依赖注入
            var services = new ServiceCollection();
            services.AddLogging(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Information));
            services.AddSingleton<ISerialService, SerialService>();

            var serviceProvider = services.BuildServiceProvider();
            var serialService = serviceProvider.GetRequiredService<ISerialService>();

            try
            {
                // 1. 获取可用串口
                DebugLog.WriteLine("1. 获取可用串口...");
                var ports = serialService.GetAvailablePorts();
                DebugLog.WriteLine($"找到 {ports.Length} 个串口:");
                foreach (var port in ports)
                {
                    DebugLog.WriteLine($"  - {port.DisplayName}");
                }

                if (ports.Length == 0)
                {
                    DebugLog.WriteLine("没有找到可用的串口，跳过发送测试");
                    return;
                }

                // 2. 连接串口COM15
                DebugLog.WriteLine("\n2. 连接串口: COM15");
                bool connected = await serialService.ConnectAsync("COM15", 115200, Parity.None, 8, StopBits.One);
                DebugLog.WriteLine($"连接结果: {(connected ? "成功" : "失败")}");

                if (!connected)
                {
                    DebugLog.WriteLine("无法连接串口COM15，跳过发送测试");
                    return;
                }

                // 设置接收事件处理
                serialService.DataReceived += (sender, data) =>
                {
                    DebugLog.WriteLine($"[接收] {data.Length} 字节: {BitConverter.ToString(data)}");
                    string ascii = System.Text.Encoding.ASCII.GetString(data);
                    DebugLog.WriteLine($"[接收] ASCII: '{ascii}'");
                };

                // 3. 测试ASCII发送
                DebugLog.WriteLine("\n3. 测试ASCII发送");
                string asciiData = "Hello World";
                DebugLog.WriteLine($"发送ASCII数据: '{asciiData}'");
                bool asciiResult = await serialService.SendStringAsync(asciiData);
                DebugLog.WriteLine($"ASCII发送结果: {(asciiResult ? "成功" : "失败")}");

                await Task.Delay(100); // 等待一下

                // 4. 测试HEX发送
                DebugLog.WriteLine("\n4. 测试HEX发送");
                byte[] hexData = new byte[] { 0xAA, 0x55, 0x01, 0x02, 0x03 };
                DebugLog.WriteLine($"发送HEX数据: {BitConverter.ToString(hexData)}");
                bool hexResult = await serialService.SendDataAsync(hexData);
                DebugLog.WriteLine($"HEX发送结果: {(hexResult ? "成功" : "失败")}");

                await Task.Delay(100); // 等待一下

                // 5. 测试多次发送
                DebugLog.WriteLine("\n5. 测试多次发送");
                for (int i = 0; i < 3; i++)
                {
                    byte[] testData = new byte[] { (byte)(0x10 + i), 0x20, 0x30 };
                    DebugLog.WriteLine($"发送包 {i + 1}: {BitConverter.ToString(testData)}");
                    bool result = await serialService.SendDataAsync(testData);
                    DebugLog.WriteLine($"结果: {(result ? "成功" : "失败")}");
                    await Task.Delay(200);
                }

                // 6. 断开连接
                DebugLog.WriteLine("\n6. 断开串口连接");
                await serialService.DisconnectAsync();
                DebugLog.WriteLine("串口已断开");

                DebugLog.WriteLine("\n串口发送功能测试完成");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"串口发送测试出错: {ex.Message}");
                DebugLog.WriteLine(ex.StackTrace);
            }
        }

        static void RunSignalConversionTest()
        {
            DebugLog.WriteLine("\n=== 信号转换测试 ===");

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

                DebugLog.WriteLine($"原始rawValue: {rawValue}");
                DebugLog.WriteLine($"maxValue: {maxValue}, minValue: {minValue}");

                // 确保在范围内
                if (rawValue > maxValue) rawValue = maxValue;
                if (rawValue < minValue) rawValue = minValue;

                DebugLog.WriteLine($"范围检查后rawValue: {rawValue}");

                // 转换为无符号表示
                rawValue &= ((1 << signalLength) - 1);
                DebugLog.WriteLine($"无符号转换后rawValue: {rawValue}");

                // 显示十六进制
                string rawHex = rawValue.ToString("X2");
                DebugLog.WriteLine($"RawHex: {rawHex}");

                // 测试反向转换（OnSignalRawHexChanged中的逻辑）
                DebugLog.WriteLine("\n--- 反向转换测试 ---");
                int parsedValue = Convert.ToInt32(rawHex, 16);
                DebugLog.WriteLine($"从Hex解析的值: {parsedValue}");

                // 检查是否需要符号扩展
                if ((parsedValue & (1 << (signalLength - 1))) != 0)
                {
                    parsedValue |= ~((1 << signalLength) - 1);
                    DebugLog.WriteLine($"符号扩展后: {parsedValue}");
                }

                DebugLog.WriteLine($"最终物理值: {parsedValue}");

                DebugLog.WriteLine("✓ 信号转换测试完成");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"信号转换测试出错: {ex.Message}");
                DebugLog.WriteLine(ex.StackTrace);
            }
        }
    }
}