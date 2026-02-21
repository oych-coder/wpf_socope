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
            DebugLog.WriteLine("RawSendViewModel 列表发送自动化测试");
            DebugLog.WriteLine("====================================");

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

                DebugLog.WriteLine("1. 添加测试数据到发送列表");

                // 测试HEX数据长度自动计算
                rawSendViewModel.DataContent = "AA BB CC DD";
                rawSendViewModel.SendType = serial_scope_wpf.Models.SendType.HEX;
                DebugLog.WriteLine($"HEX数据 'AA BB CC DD' 自动计算长度: {rawSendViewModel.DataLength}");

                rawSendViewModel.SendCount = 2;
                rawSendViewModel.SendInterval = 100;
                rawSendViewModel.AddToListCommand.Execute(null);

                // 测试ASCII数据长度自动计算
                rawSendViewModel.DataContent = "Hello";
                rawSendViewModel.SendType = serial_scope_wpf.Models.SendType.ASCII;
                DebugLog.WriteLine($"ASCII数据 'Hello' 自动计算长度: {rawSendViewModel.DataLength}");

                rawSendViewModel.SendCount = 1;
                rawSendViewModel.SendInterval = 50;
                rawSendViewModel.AddToListCommand.Execute(null);

                DebugLog.WriteLine($"添加了 {rawSendViewModel.SendItems.Count} 个发送项目");

                // 显示列表内容
                foreach (var item in rawSendViewModel.SendItems)
                {
                    DebugLog.WriteLine($"  项目 {item.Index}: {item.Data}, 类型: {item.Type}, 次数: {item.Count}, 间隔: {item.Interval}ms, 状态: {item.Status}");
                }

                DebugLog.WriteLine("\n2. 测试顺序发送模式");

                // 开始顺序发送测试
                DebugLog.WriteLine("开始顺序发送测试...");

                var startTime = DateTime.Now;
                var timeoutTask = Task.Delay(5000); // 5秒超时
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

                DebugLog.WriteLine("\n3. 测试串口未连接时的发送（模拟用户问题）");

                // 重置项目状态
                foreach (var item in rawSendViewModel.SendItems)
                {
                    item.Status = serial_scope_wpf.Models.SendStatus.Pending;
                    DebugLog.WriteLine($"重置项目 {item.Index} 状态为: {item.Status}");
                }

                // 确保串口未连接
                await serialService.DisconnectAsync();

                DebugLog.WriteLine("串口已断开，开始测试未连接状态下的发送...");

                // 手动检查SendListAsync的逻辑
                var pendingItems = rawSendViewModel.SendItems.Where(item => item.Status == serial_scope_wpf.Models.SendStatus.Pending).ToList();
                DebugLog.WriteLine($"找到 {pendingItems.Count} 个待发送项目");

                startTime = DateTime.Now;
                timeoutTask = Task.Delay(5000); // 5秒超时
                sendTask = Task.Run(async () => {
                    DebugLog.WriteLine("SendListCommand.Execute 开始执行");
                    await rawSendViewModel.TestSendListAsync();
                    DebugLog.WriteLine("SendListCommand.Execute 执行完成");
                });

                completedTask = await Task.WhenAny(sendTask, timeoutTask);

                if (completedTask == timeoutTask)
                {
                    DebugLog.WriteLine("❌ 未连接状态发送测试超时（死锁！）");
                }
                else
                {
                    var elapsed = DateTime.Now - startTime;
                    DebugLog.WriteLine($"✓ 未连接状态发送测试完成，耗时: {elapsed.TotalMilliseconds:F0}ms");

                    // 显示发送结果
                    DebugLog.WriteLine("发送结果:");
                    foreach (var item in rawSendViewModel.SendItems)
                    {
                        DebugLog.WriteLine($"  项目 {item.Index}: 状态 {item.Status}");
                    }
                }

                DebugLog.WriteLine("\n4. 测试勾选列过滤功能");

                // 重置所有项目状态
                foreach (var item in rawSendViewModel.SendItems)
                {
                    item.Status = serial_scope_wpf.Models.SendStatus.Pending;
                    item.IsSelected = true; // 默认全选
                }

                // 取消选择第一个项目
                rawSendViewModel.SendItems[0].IsSelected = false;
                DebugLog.WriteLine("取消选择项目 1，现在只有项目 2 被选中");

                // 测试只发送选中的项目
                var selectedItems = rawSendViewModel.SendItems.Where(item => item.IsSelected).ToList();
                DebugLog.WriteLine($"选中项目数量: {selectedItems.Count}");

                startTime = DateTime.Now;
                timeoutTask = Task.Delay(5000);
                sendTask = Task.Run(async () => {
                    DebugLog.WriteLine("SendListCommand.Execute 开始执行（只发送选中项目）");
                    await rawSendViewModel.TestSendListAsync();
                    DebugLog.WriteLine("SendListCommand.Execute 执行完成");
                });

                completedTask = await Task.WhenAny(sendTask, timeoutTask);

                if (completedTask == timeoutTask)
                {
                    DebugLog.WriteLine("❌ 勾选列过滤测试超时");
                }
                else
                {
                    var elapsed = DateTime.Now - startTime;
                    DebugLog.WriteLine($"✓ 勾选列过滤测试完成，耗时: {elapsed.TotalMilliseconds:F0}ms");

                    // 验证结果：项目1应该还是Pending（未发送），项目2应该是Failed（发送失败）
                    DebugLog.WriteLine("发送结果验证:");
                    foreach (var item in rawSendViewModel.SendItems)
                    {
                        var expectedStatus = item.IsSelected ? "Failed" : "Pending";
                        var actualStatus = item.Status.ToString();
                        var checkMark = expectedStatus == actualStatus ? "✓" : "❌";
                        DebugLog.WriteLine($"  项目 {item.Index}: 期望 {expectedStatus}, 实际 {actualStatus} {checkMark}");
                    }
                }

                DebugLog.WriteLine("\nRawSendViewModel测试完成");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"测试出错: {ex.Message}");
                DebugLog.WriteLine(ex.StackTrace);
            }

            DebugLog.WriteLine("\n按任意键退出...");
            Console.ReadKey();
        }
    }
}