using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using serial_scope_wpf.Services;
using serial_scope_wpf.ViewModels;

namespace RawSendTest
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.WriteLine("RawSendViewModel 列表发送自动化测试");
            Console.WriteLine("====================================");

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

                Console.WriteLine("1. 添加测试数据到发送列表");

                // 测试HEX数据长度自动计算
                rawSendViewModel.DataContent = "AA BB CC DD";
                rawSendViewModel.SendType = serial_scope_wpf.Models.SendType.HEX;
                Console.WriteLine($"HEX数据 'AA BB CC DD' 自动计算长度: {rawSendViewModel.DataLength}");

                rawSendViewModel.SendCount = 2;
                rawSendViewModel.SendInterval = 100;
                rawSendViewModel.AddToListCommand.Execute(null);

                // 测试ASCII数据长度自动计算
                rawSendViewModel.DataContent = "Hello";
                rawSendViewModel.SendType = serial_scope_wpf.Models.SendType.ASCII;
                Console.WriteLine($"ASCII数据 'Hello' 自动计算长度: {rawSendViewModel.DataLength}");

                rawSendViewModel.SendCount = 1;
                rawSendViewModel.SendInterval = 50;
                rawSendViewModel.AddToListCommand.Execute(null);

                Console.WriteLine($"添加了 {rawSendViewModel.SendItems.Count} 个发送项目");

                // 显示列表内容
                foreach (var item in rawSendViewModel.SendItems)
                {
                    Console.WriteLine($"  项目 {item.Index}: {item.Data}, 类型: {item.Type}, 次数: {item.Count}, 间隔: {item.Interval}ms, 状态: {item.Status}");
                }

                Console.WriteLine("\n2. 测试顺序发送模式");

                // 设置顺序发送
                rawSendViewModel.IsParallelMode = false;
                rawSendViewModel.StopOnFailure = false;

                Console.WriteLine("开始顺序发送测试...");

                var startTime = DateTime.Now;
                var timeoutTask = Task.Delay(5000); // 5秒超时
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

                Console.WriteLine("\n4. 测试串口未连接时的发送（模拟用户问题）");

                // 重置项目状态
                foreach (var item in rawSendViewModel.SendItems)
                {
                    item.Status = serial_scope_wpf.Models.SendStatus.Pending;
                    Console.WriteLine($"重置项目 {item.Index} 状态为: {item.Status}");
                }

                // 设置顺序发送模式（避免并行发送的潜在问题）
                rawSendViewModel.IsParallelMode = false;
                rawSendViewModel.StopOnFailure = false;

                // 确保串口未连接
                await serialService.DisconnectAsync();

                Console.WriteLine("串口已断开，开始测试未连接状态下的发送...");

                // 手动检查SendListAsync的逻辑
                var pendingItems = rawSendViewModel.SendItems.Where(item => item.Status == serial_scope_wpf.Models.SendStatus.Pending).ToList();
                Console.WriteLine($"找到 {pendingItems.Count} 个待发送项目");

                startTime = DateTime.Now;
                timeoutTask = Task.Delay(5000); // 5秒超时
                sendTask = Task.Run(async () => {
                    Console.WriteLine("SendListCommand.Execute 开始执行");
                    await rawSendViewModel.TestSendListAsync();
                    Console.WriteLine("SendListCommand.Execute 执行完成");
                });

                completedTask = await Task.WhenAny(sendTask, timeoutTask);

                if (completedTask == timeoutTask)
                {
                    Console.WriteLine("❌ 未连接状态发送测试超时（死锁！）");
                }
                else
                {
                    var elapsed = DateTime.Now - startTime;
                    Console.WriteLine($"✓ 未连接状态发送测试完成，耗时: {elapsed.TotalMilliseconds:F0}ms");

                    // 显示发送结果
                    Console.WriteLine("发送结果:");
                    foreach (var item in rawSendViewModel.SendItems)
                    {
                        Console.WriteLine($"  项目 {item.Index}: 状态 {item.Status}");
                    }
                }

                Console.WriteLine("\nRawSendViewModel测试完成");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"测试出错: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }

            Console.WriteLine("\n按任意键退出...");
            Console.ReadKey();
        }
    }
}