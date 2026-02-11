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
                string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "serial_scope_wpf", "Configs", "frames", "trace-20260105-17-07-46.txt");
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

                Console.WriteLine("\n=== Log文件解析测试完成 ===");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Log解析测试失败: {ex.Message}");
                Console.WriteLine($"堆栈跟踪: {ex.StackTrace}");
            }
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

            // 解析各个信号 (根据DBC定义)
            Console.WriteLine("解析结果:");

            // 位信号 (0-31位)
            Console.WriteLine("--- 状态位 (字节0) ---");
            Console.WriteLine($"blm_adv_stat: {GetBit(data, 0)}");
            Console.WriteLine($"blm_fob_scan: {GetBit(data, 1)}");
            Console.WriteLine($"blm_fob_mode: {GetBits(data, 2, 2)}");
            Console.WriteLine($"blm_fob_learn: {GetBits(data, 4, 3)}");
            Console.WriteLine($"syste_state: {GetBit(data, 7)}");

            Console.WriteLine("--- LIN状态 (字节1) ---");
            Console.WriteLine($"lin_main_status: {GetBit(data, 8)}");
            Console.WriteLine($"lin_left_status: {GetBit(data, 9)}");
            Console.WriteLine($"lin_right_status: {GetBit(data, 10)}");
            Console.WriteLine($"lin_back_status: {GetBit(data, 11)}");

            Console.WriteLine("--- 天线状态 (字节1-2) ---");
            Console.WriteLine($"ant_low_power: {GetBit(data, 12)}");
            Console.WriteLine($"is_ant_low_power: {GetBit(data, 13)}");
            Console.WriteLine($"ant_short_circuit: {GetBit(data, 14)}");
            Console.WriteLine($"is_short_circuit: {GetBit(data, 15)}");
            Console.WriteLine($"ant_high_power: {GetBit(data, 16)}");
            Console.WriteLine($"is_ant_high_power: {GetBit(data, 17)}");
            Console.WriteLine($"ant_high_power_closed: {GetBit(data, 18)}");
            Console.WriteLine($"ant_low_power_closed: {GetBit(data, 19)}");

            Console.WriteLine("--- 配置状态 (字节2-3) ---");
            Console.WriteLine($"adv_cfg_status: {GetBit(data, 20)}");
            Console.WriteLine($"scan_cfg_status: {GetBit(data, 21)}");
            Console.WriteLine($"uart_send_retry_overflow: {GetBit(data, 22)}");
            Console.WriteLine($"anchor_pw_ctrl: {GetBit(data, 23)}");

            Console.WriteLine("--- 溢出状态 (字节3) ---");
            Console.WriteLine($"uart_toble_overflow0: {GetBit(data, 24)}");
            Console.WriteLine($"uart_toble_overflow1: {GetBit(data, 25)}");
            Console.WriteLine($"uart_toble_overflow2: {GetBit(data, 26)}");
            Console.WriteLine($"ble_touart_overflow: {GetBit(data, 27)}");
            Console.WriteLine($"mble_xosc_lf_error: {GetBit(data, 28)}");

            // 字节信号
            Console.WriteLine("--- 系统信息 (字节4-8) ---");
            Console.WriteLine($"chip_rst_reason: {GetBits(data, 32, 4)}");
            Console.WriteLine($"heart_beat: {GetBits(data, 36, 4)}");
            Console.WriteLine($"user_dis_reason: {GetBits(data, 40, 3)}");
            Console.WriteLine($"ant_volt: {data[6]} V");  // 字节6 (48位)
            Console.WriteLine($"mbl_sw_ver: {data[7]}");  // 字节7 (56位)

            Console.WriteLine("--- 设备1信息 (字节8-18) ---");
            Console.WriteLine($"user_rst_reason: {data[8]}");  // 字节8 (64位)
            Console.WriteLine($"dev1_blm_handle: {data[9]}");  // 字节9 (72位)
            Console.WriteLine($"dev1_blm_role: {GetBit(data, 80)}");
            Console.WriteLine($"dev1_blm_connect_state: {GetBit(data, 81)}");
            Console.WriteLine($"dev1_blm_indicate_state: {GetBit(data, 82)}");
            Console.WriteLine($"dev1_blm_notify_state: {GetBit(data, 83)}");
            Console.WriteLine($"dev1_blm_mtu_state: {GetBit(data, 84)}");
            Console.WriteLine($"dev1_blm_author_state: {GetBits(data, 85, 3)}");
            Console.WriteLine($"dev1_blm_mtu: {data[11]} bytes");  // 字节11 (88位)
            Console.WriteLine($"dev1_blm_disconnect_reason: {data[12]}");  // 字节12 (96位)
            Console.WriteLine($"dev1_blm_upCnt: {GetBits(data, 104, 4)}");
            Console.WriteLine($"dev1_blm_downCnt: {GetBits(data, 108, 4)}");
            Console.WriteLine($"dev1_blm_crcErrorRate: {data[14]}%");  // 字节14 (112位)
            Console.WriteLine($"dev1_blm_lostPacketRate: {data[15]}%");  // 字节15 (120位)
            Console.WriteLine($"dev1_con_interval: {data[16]} ms");  // 字节16 (128位)
            Console.WriteLine($"dev1_con_latency: {data[17]}");  // 字节17 (136位)
            Console.WriteLine($"dev1_con_timeout: {data[18]} ms");  // 字节18 (144位)

            Console.WriteLine("--- 设备2信息 (字节19-29) ---");
            Console.WriteLine($"dev2_blm_handle: {data[19]}");  // 字节19 (152位)
            Console.WriteLine($"dev2_blm_role: {GetBit(data, 160)}");
            Console.WriteLine($"dev2_blm_connect_state: {GetBit(data, 161)}");
            Console.WriteLine($"dev2_blm_indicate_state: {GetBit(data, 162)}");
            Console.WriteLine($"dev2_blm_notify_state: {GetBit(data, 163)}");
            Console.WriteLine($"dev2_blm_mtu_state: {GetBit(data, 164)}");
            Console.WriteLine($"dev2_blm_author_state: {GetBits(data, 165, 3)}");
            Console.WriteLine($"dev2_blm_mtu: {data[21]} bytes");  // 字节21 (168位)
            Console.WriteLine($"dev2_blm_disconnect_reason: {data[22]}");  // 字节22 (176位)
            Console.WriteLine($"dev2_blm_upCnt: {GetBits(data, 184, 4)}");
            Console.WriteLine($"dev2_blm_downCnt: {GetBits(data, 188, 4)}");
            Console.WriteLine($"dev2_blm_crcErrorRate: {data[24]}%");  // 字节24 (192位)
            Console.WriteLine($"dev2_blm_lostPacketRate: {data[25]}%");  // 字节25 (200位)
            Console.WriteLine($"dev2_con_interval: {data[26]} ms");  // 字节26 (208位)
            Console.WriteLine($"dev2_con_latency: {data[27]}");  // 字节27 (216位)
            Console.WriteLine($"dev2_con_timeout: {data[28]} ms");  // 字节28 (224位)

            Console.WriteLine("--- 设备3信息 (字节29-39) ---");
            Console.WriteLine($"dev3_blm_handle: {data[29]}");  // 字节29 (232位)
            Console.WriteLine($"dev3_blm_role: {GetBit(data, 240)}");
            Console.WriteLine($"dev3_blm_connect_state: {GetBit(data, 241)}");
            Console.WriteLine($"dev3_blm_indicate_state: {GetBit(data, 242)}");
            Console.WriteLine($"dev3_blm_notify_state: {GetBit(data, 243)}");
            Console.WriteLine($"dev3_blm_mtu_state: {GetBit(data, 244)}");
            Console.WriteLine($"dev3_blm_author_state: {GetBits(data, 245, 3)}");
            Console.WriteLine($"dev3_blm_mtu: {data[31]} bytes");  // 字节31 (248位)
            Console.WriteLine($"dev3_blm_disconnect_reason: {data[32]}");  // 字节32 (256位)
            Console.WriteLine($"dev3_blm_upCnt: {GetBits(data, 264, 4)}");
            Console.WriteLine($"dev3_blm_downCnt: {GetBits(data, 268, 4)}");
            Console.WriteLine($"dev3_blm_crcErrorRate: {data[34]}%");  // 字节34 (272位)
            Console.WriteLine($"dev3_blm_lostPacketRate: {data[35]}%");  // 字节35 (280位)
            Console.WriteLine($"dev3_con_interval: {data[36]} ms");  // 字节36 (288位)
            Console.WriteLine($"dev3_con_latency: {data[37]}");  // 字节37 (296位)
            Console.WriteLine($"dev3_con_timeout: {data[38]} ms");  // 字节38 (304位)

            Console.WriteLine("--- 连接1 MAC地址 (字节39-44) ---");
            Console.WriteLine($"conn1_mac_byte0: {data[39]:X2}");  // 字节39 (312位)
            Console.WriteLine($"conn1_mac_byte1: {data[40]:X2}");  // 字节40 (320位)
            Console.WriteLine($"conn1_mac_byte2: {data[41]:X2}");  // 字节41 (328位)
            Console.WriteLine($"conn1_mac_byte3: {data[42]:X2}");  // 字节42 (336位)
            Console.WriteLine($"conn1_mac_byte4: {data[43]:X2}");  // 字节43 (344位)
            Console.WriteLine($"conn1_mac_byte5: {data[44]:X2}");  // 字节44 (352位)

            Console.WriteLine("--- 连接2 MAC地址 (字节45-50) ---");
            Console.WriteLine($"conn2_mac_byte0: {data[45]:X2}");  // 字节45 (360位)
            Console.WriteLine($"conn2_mac_byte1: {data[46]:X2}");  // 字节46 (368位)
            Console.WriteLine($"conn2_mac_byte2: {data[47]:X2}");  // 字节47 (376位)
            Console.WriteLine($"conn2_mac_byte3: {data[48]:X2}");  // 字节48 (384位)
            Console.WriteLine($"conn2_mac_byte4: {data[49]:X2}");  // 字节49 (392位)
            Console.WriteLine($"conn2_mac_byte5: {data[50]:X2}");  // 字节50 (400位)

            Console.WriteLine("--- 连接3 MAC地址 (字节51-56) ---");
            Console.WriteLine($"conn3_mac_byte0: {data[51]:X2}");  // 字节51 (408位)
            Console.WriteLine($"conn3_mac_byte1: {data[52]:X2}");  // 字节52 (416位)
            Console.WriteLine($"conn3_mac_byte2: {data[53]:X2}");  // 字节53 (424位)
            Console.WriteLine($"conn3_mac_byte3: {data[54]:X2}");  // 字节54 (432位)
            Console.WriteLine($"conn3_mac_byte4: {data[55]:X2}");  // 字节55 (440位)
            Console.WriteLine($"conn3_mac_byte5: {data[56]:X2}");  // 字节56 (448位)

            Console.WriteLine("--- BLE计数器 (字节57-59) ---");
            Console.WriteLine($"ble_txup_cnt0: {GetBits(data, 456, 4)}");  // 456位
            Console.WriteLine($"ble_txup_cnt1: {GetBits(data, 460, 4)}");  // 460位
            Console.WriteLine($"ble_txup_cnt2: {GetBits(data, 464, 4)}");  // 464位
            Console.WriteLine($"ble_rxdown_cnt0: {GetBits(data, 468, 4)}");  // 468位
            Console.WriteLine($"ble_rxdown_cnt1: {GetBits(data, 472, 4)}");  // 472位
            Console.WriteLine($"ble_rxdown_cnt2: {GetBits(data, 476, 4)}");  // 476位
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

            // 解析各个RSSI信号 (根据DBC定义，8位有符号数，公式：value = raw + (-127))
            Console.WriteLine("解析结果 (RSSI值，单位：dBm):");

            Console.WriteLine("--- 连接1滤波RSSI ---");
            Console.WriteLine($"conn1_filtered_master_rssi: {DecodeRSSI(data[2])} dBm");  // 16位
            Console.WriteLine($"conn1_filtered_left_rssi: {DecodeRSSI(data[3])} dBm");    // 24位
            Console.WriteLine($"conn1_filtered_right_rssi: {DecodeRSSI(data[4])} dBm");   // 32位
            Console.WriteLine($"conn1_filtered_back_rssi: {DecodeRSSI(data[5])} dBm");    // 40位

            Console.WriteLine("--- 连接2滤波RSSI ---");
            Console.WriteLine($"conn2_filtered_master_rssi: {DecodeRSSI(data[7])} dBm");  // 56位
            Console.WriteLine($"conn2_filtered_left_rssi: {DecodeRSSI(data[8])} dBm");    // 64位
            Console.WriteLine($"conn2_filtered_right_rssi: {DecodeRSSI(data[9])} dBm");   // 72位
            Console.WriteLine($"conn2_filtered_back_rssi: {DecodeRSSI(data[10])} dBm");   // 80位

            Console.WriteLine("--- 连接3滤波RSSI ---");
            Console.WriteLine($"conn3_filtered_master_rssi: {DecodeRSSI(data[12])} dBm"); // 96位
            Console.WriteLine($"conn3_filtered_left_rssi: {DecodeRSSI(data[13])} dBm");   // 104位
            Console.WriteLine($"conn3_filtered_right_rssi: {DecodeRSSI(data[14])} dBm");  // 112位
            Console.WriteLine($"conn3_filtered_back_rssi: {DecodeRSSI(data[15])} dBm");   // 120位

            Console.WriteLine("--- 连接1原始RSSI ---");
            Console.WriteLine($"conn1_raw_master_rssi: {DecodeRSSI(data[17])} dBm");     // 136位
            Console.WriteLine($"conn1_raw_left_rssi: {DecodeRSSI(data[18])} dBm");       // 144位
            Console.WriteLine($"conn1_raw_right_rssi: {DecodeRSSI(data[19])} dBm");      // 152位
            Console.WriteLine($"conn1_raw_back_rssi: {DecodeRSSI(data[20])} dBm");       // 160位

            Console.WriteLine("--- 连接2原始RSSI ---");
            Console.WriteLine($"conn2_raw_master_rssi: {DecodeRSSI(data[22])} dBm");     // 176位
            Console.WriteLine($"conn2_raw_left_rssi: {DecodeRSSI(data[23])} dBm");       // 184位
            Console.WriteLine($"conn2_raw_right_rssi: {DecodeRSSI(data[24])} dBm");      // 192位
            Console.WriteLine($"conn2_raw_back_rssi: {DecodeRSSI(data[25])} dBm");       // 200位

            Console.WriteLine("--- 连接3原始RSSI ---");
            Console.WriteLine($"conn3_raw_master_rssi: {DecodeRSSI(data[27])} dBm");     // 216位
            Console.WriteLine($"conn3_raw_left_rssi: {DecodeRSSI(data[28])} dBm");       // 224位
            Console.WriteLine($"conn3_raw_right_rssi: {DecodeRSSI(data[29])} dBm");      // 232位
            Console.WriteLine($"conn3_raw_back_rssi: {DecodeRSSI(data[30])} dBm");       // 240位

            Console.WriteLine("--- BLE计数器 ---");
            Console.WriteLine($"ble_txup_cnt0: {GetBits(data, 456, 4)}");     // 456位
            Console.WriteLine($"ble_txup_cnt1: {GetBits(data, 460, 4)}");     // 460位
            Console.WriteLine($"ble_txup_cnt2: {GetBits(data, 464, 4)}");     // 464位
            Console.WriteLine($"ble_rxdown_cnt0: {GetBits(data, 468, 4)}");   // 468位
            Console.WriteLine($"ble_rxdown_cnt1: {GetBits(data, 472, 4)}");   // 472位
            Console.WriteLine($"ble_rxdown_cnt2: {GetBits(data, 476, 4)}");   // 476位
        }

        /// <summary>
        /// 解码RSSI值 (8位有符号数，公式：value = raw + (-127))
        /// </summary>
        private static int DecodeRSSI(byte rawValue)
        {
            // DBC定义：(1,-127) 表示 value = raw * 1 + (-127)
            return (sbyte)rawValue - 127;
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
    }
}