using serial_scope_wpf.Services;
using serial_scope_wpf.Models;
using System.IO;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 协议解析器测试类
    /// </summary>
    public static class ProtocolParserTest
    {
        /// <summary>
        /// 运行协议解析器测试
        /// </summary>
        public static async Task RunTestAsync()
        {
            Console.WriteLine("开始协议解析器测试...");

            var parser = new ProtocolParser();
            var yamlProtocolFile = @"d:\Project\DIY_Project\02_serialOscilloscope\serial_scope\serial_scope_wpf\Configs\frames\example_protocol_v2.yaml";
            Console.WriteLine($"尝试加载YAML协议文件: {yamlProtocolFile}");
            Console.WriteLine($"文件是否存在: {File.Exists(yamlProtocolFile)}");

            // 加载协议定义
            var loadResult = await parser.LoadProtocolDefinitionAsync(yamlProtocolFile);
            Console.WriteLine($"协议定义加载: {(loadResult ? "成功" : "失败")}");

            if (!loadResult)
            {
                Console.WriteLine("无法加载协议定义文件");
                return;
            }

            // 显示加载的帧定义
            Console.WriteLine("\n加载的帧定义:");
            foreach (var frame in parser.GetAllFrameDefinitions())
            {
                Console.WriteLine($"帧: {frame.Name} (ID: 0x{frame.IdHex}, DLC: {frame.Dlc}) - {frame.Comment}");
                foreach (var signal in frame.Signals)
                {
                    Console.WriteLine($"  信号: {signal.Name} [{signal.StartBit}:{signal.Length}] 缩放:{signal.Scale}, 偏移:{signal.Offset} {signal.Unit}");
                }
            }

            // 测试数据解析
            Console.WriteLine("\n测试数据解析:");

            // BLE心跳帧测试数据: 帧ID=0x01, 状态=1, 电池=80%, RSSI=-50, 温度=25°C
            // 原始值计算:
            // 状态: 1, 电池: 80, RSSI: -50 -> 206 (256+(-50)), 温度: (25+40)/0.5 = 130
            var testData1 = new byte[] { 0x01, 0x01, 0x50, 0xCE, 0x82, 0xFF }; // 包含校验和

            var frame1 = parser.ParseFrame(testData1);
            if (frame1 != null)
            {
                Console.WriteLine($"解析帧: {frame1.FrameName} (校验: {(frame1.IsValid ? "OK" : "Error")})");
                foreach (var signal in frame1.Signals)
                {
                    Console.WriteLine($"  {signal.Name}: {signal.PhysicalValue:F2} {signal.Unit} (原始: {signal.RawValue})");
                }
            }

            // 传感器数据帧测试
            var testData2 = new byte[] { 0x02, 0x10, 0x00, 0x20, 0x00, 0x30, 0x00, 0x40, 0x00, 0xFF };
            var frame2 = parser.ParseFrame(testData2);
            if (frame2 != null)
            {
                Console.WriteLine($"解析帧: {frame2.FrameName} (校验: {(frame2.IsValid ? "OK" : "Error")})");
                foreach (var signal in frame2.Signals)
                {
                    Console.WriteLine($"  {signal.Name}: {signal.PhysicalValue:F3} {signal.Unit} (原始: {signal.RawValue})");
                }
            }

            Console.WriteLine("协议解析器测试完成!");
        }
    }
}