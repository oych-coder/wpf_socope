using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using serial_scope_wpf.Services;
using serial_scope_wpf.Models;

namespace DbcSendTest
{
    class Program
    {
        static async Task Main(string[] args)
        {
            DebugLog.WriteLine("DBC发送功能测试");

            // 创建服务
            var serialService = new SerialService();
            var dbcSender = new DbcSender(serialService);

            // 创建测试帧定义
            var frameDef = new FrameDefinition
            {
                Name = "TestFrame",
                IdHex = "0x123",
                Id = 0x123,
                Dlc = 8,
                Signals = new List<SignalDefinition>
                {
                    new SignalDefinition
                    {
                        Name = "Signal1",
                        StartBit = 0,
                        Length = 8,
                        Endianness = 0, // Intel
                        Scale = 1.0,
                        Offset = 0.0,
                        Min = 0,
                        Max = 255,
                        IsSigned = false
                    },
                    new SignalDefinition
                    {
                        Name = "Signal2",
                        StartBit = 8,
                        Length = 8,
                        Endianness = 0, // Intel
                        Scale = 0.1,
                        Offset = 0.0,
                        Min = 0,
                        Max = 25.5,
                        IsSigned = false
                    }
                }
            };

            // 测试信号值
            var signalValues = new Dictionary<string, double>
            {
                ["Signal1"] = 170, // 0xAA
                ["Signal2"] = 8.5   // 85 * 0.1 = 8.5
            };

            DebugLog.WriteLine("测试单次发送...");
            var success = await dbcSender.SendFrameAsync(frameDef, signalValues);
            DebugLog.WriteLine($"单次发送结果: {success}");

            DebugLog.WriteLine("测试周期发送...");
            success = await dbcSender.StartPeriodicSendAsync(frameDef, signalValues, 1000);
            DebugLog.WriteLine($"启动周期发送结果: {success}");

            // 等待5秒
            await Task.Delay(5000);

            DebugLog.WriteLine("停止周期发送...");
            success = await dbcSender.StopPeriodicSendAsync(frameDef);
            DebugLog.WriteLine($"停止周期发送结果: {success}");

            DebugLog.WriteLine("测试完成");
        }
    }
}