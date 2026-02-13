using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using serial_scope_wpf.Services;
using serial_scope_wpf.ViewModels;

namespace DataSentEventTest
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.WriteLine("DataSent事件触发测试");
            Console.WriteLine("====================");

            try
            {
                // 设置依赖注入
                var services = new ServiceCollection();
                services.AddLogging(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Debug));
                services.AddSingleton<ISerialService, SerialService>();

                var serviceProvider = services.BuildServiceProvider();
                var serialService = serviceProvider.GetRequiredService<ISerialService>();

                // 创建RawSendViewModel实例
                var rawSendViewModel = new RawSendViewModel(serialService);

                // 订阅DataSent事件来验证是否被触发
                bool dataSentEventTriggered = false;
                byte[]? sentData = null;

                serialService.DataSent += (sender, data) =>
                {
                    dataSentEventTriggered = true;
                    sentData = data;
                    Console.WriteLine($"✓ DataSent事件被触发，发送了 {data.Length} 字节: {BitConverter.ToString(data)}");
                };

                // 也订阅其他相关事件
                serialService.ConnectionStatusChanged += (sender, connected) =>
                {
                    Console.WriteLine($"连接状态改变: {connected}");
                };

                Console.WriteLine("1. 测试串口未连接时的发送");

                // 添加测试数据
                rawSendViewModel.DataContent = "AA BB CC DD";
                rawSendViewModel.SendType = serial_scope_wpf.Models.SendType.HEX;
                rawSendViewModel.SendCount = 1;
                rawSendViewModel.SendInterval = 0;
                rawSendViewModel.AddToListCommand.Execute(null);

                // 重置事件标志
                dataSentEventTriggered = false;
                sentData = null;

                // 执行发送
                Console.WriteLine("执行TestSendSingleItemAsync...");
                var firstItem = rawSendViewModel.SendItems[0];
                Console.WriteLine($"发送项目: {firstItem.Data}, 类型: {firstItem.Type}, 长度: {firstItem.Length}");

                // 直接测试SerialService.SendDataAsync
                var testData = new byte[] { 0xAA, 0xBB, 0xCC, 0xDD };
                Console.WriteLine($"直接调用SerialService.SendDataAsync，数据: {BitConverter.ToString(testData)}");
                var directSendResult = await serialService.SendDataAsync(testData);
                Console.WriteLine($"直接发送结果: {directSendResult}, DataSent事件触发: {dataSentEventTriggered}");

                // 重置标志
                dataSentEventTriggered = false;

                // 现在通过ViewModel发送
                await rawSendViewModel.TestSendSingleItemAsync(firstItem);

                Console.WriteLine($"DataSent事件是否被触发: {dataSentEventTriggered}");
                if (dataSentEventTriggered)
                {
                    Console.WriteLine($"发送的数据: {BitConverter.ToString(sentData)}");
                }

                Console.WriteLine("\n2. 测试串口连接状态下的发送");

                // 模拟连接串口（这里使用一个不存在的端口来测试）
                Console.WriteLine("尝试连接到COM15...");
                var connectResult = await serialService.ConnectAsync("COM15", 115200);
                Console.WriteLine($"连接结果: {connectResult}");

                if (!connectResult)
                {
                    Console.WriteLine("连接COM15失败，尝试连接到其他可用串口...");

                    // 获取可用端口
                    var availablePorts = serialService.GetAvailablePorts();
                    if (availablePorts.Length > 0)
                    {
                        var port = availablePorts[0].PortName;
                        Console.WriteLine($"尝试连接到 {port}...");
                        connectResult = await serialService.ConnectAsync(port, 115200);
                        Console.WriteLine($"连接结果: {connectResult}");
                    }
                }

                if (connectResult)
                {
                    Console.WriteLine("连接成功，检查串口状态...");

                    // 检查串口状态 - 这里需要访问SerialService的私有字段，暂时注释
                    // var serialPort = serialService.GetType().GetField("_serialPort", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(serialService) as System.IO.Ports.SerialPort;
                    // Console.WriteLine($"串口对象: {serialPort != null}, IsOpen: {serialPort?.IsOpen}");

                    // 重置事件标志
                    dataSentEventTriggered = false;
                    sentData = null;

                    // 直接测试SerialService.SendDataAsync
                    var testData2 = new byte[] { 0xAA, 0xBB, 0xCC, 0xDD };
                    Console.WriteLine($"连接成功后直接调用SerialService.SendDataAsync，数据: {BitConverter.ToString(testData2)}");
                    var directSendResult2 = await serialService.SendDataAsync(testData2);
                    Console.WriteLine($"直接发送结果: {directSendResult2}, DataSent事件触发: {dataSentEventTriggered}");

                    // 重置标志
                    dataSentEventTriggered = false;

                    // 现在通过ViewModel发送
                    Console.WriteLine("在连接状态下执行TestSendSingleItemAsync...");
                    await rawSendViewModel.TestSendSingleItemAsync(firstItem);

                    Console.WriteLine($"DataSent事件是否被触发: {dataSentEventTriggered}");
                    if (dataSentEventTriggered && sentData != null)
                    {
                        Console.WriteLine($"发送的数据: {BitConverter.ToString(sentData)}");
                    }

                    // 断开连接
                    await serialService.DisconnectAsync();
                }

                Console.WriteLine("\n测试完成");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"测试过程中发生异常: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }

            Console.WriteLine("\n按任意键退出...");
            Console.ReadKey();
        }
    }
}