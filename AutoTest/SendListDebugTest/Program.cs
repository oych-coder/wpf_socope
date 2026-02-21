using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using serial_scope_wpf.Services;
using serial_scope_wpf.ViewModels;
using serial_scope_wpf.Models;

namespace SendListDebugTest
{
    class Program
    {
        static async Task Main(string[] args)
        {
            DebugLog.WriteLine("SendList 调试测试 - 模拟用户操作");
            DebugLog.WriteLine("===============================");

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

                DebugLog.WriteLine("1. 模拟用户添加项目到列表");

                // 添加第一个项目
                rawSendViewModel.DataContent = "AA BB CC DD";
                rawSendViewModel.SendType = SendType.HEX;
                rawSendViewModel.SendCount = 1;
                rawSendViewModel.SendInterval = 100;
                rawSendViewModel.AddToListCommand.Execute(null);

                // 添加第二个项目
                rawSendViewModel.DataContent = "11 22 33 44";
                rawSendViewModel.SendType = SendType.HEX;
                rawSendViewModel.SendCount = 1;
                rawSendViewModel.SendInterval = 200;
                rawSendViewModel.AddToListCommand.Execute(null);

                DebugLog.WriteLine($"添加了 {rawSendViewModel.SendItems.Count} 个项目:");
                for (int i = 0; i < rawSendViewModel.SendItems.Count; i++)
                {
                    var item = rawSendViewModel.SendItems[i];
                    DebugLog.WriteLine($"  项目 {item.Index}: 数据='{item.Data}', 选中={item.IsSelected}, 状态={item.StatusText}");
                }

                DebugLog.WriteLine("\n2. 模拟用户手动取消选择第一个项目");
                rawSendViewModel.SendItems[0].IsSelected = false;

                DebugLog.WriteLine("当前选中状态:");
                for (int i = 0; i < rawSendViewModel.SendItems.Count; i++)
                {
                    var item = rawSendViewModel.SendItems[i];
                    DebugLog.WriteLine($"  项目 {item.Index}: 选中={item.IsSelected}");
                }

                DebugLog.WriteLine("\n3. 连接串口并执行列表发送");
                var connectResult = await serialService.ConnectAsync("COM15", 115200);
                DebugLog.WriteLine($"连接结果: {connectResult}");

                if (connectResult)
                {
                    DebugLog.WriteLine("执行列表发送 (应该只发送选中的项目)...");
                    await rawSendViewModel.TestSendListAsync();

                    DebugLog.WriteLine("\n发送结果:");
                    for (int i = 0; i < rawSendViewModel.SendItems.Count; i++)
                    {
                        var item = rawSendViewModel.SendItems[i];
                        DebugLog.WriteLine($"  项目 {item.Index}: 状态={item.StatusText}, 选中={item.IsSelected}");
                    }

                    // 断开连接
                    await serialService.DisconnectAsync();
                }
                else
                {
                    DebugLog.WriteLine("串口连接失败，执行未连接状态的列表发送测试...");

                    // 重置状态
                    foreach (var item in rawSendViewModel.SendItems)
                    {
                        item.Status = SendStatus.Pending;
                    }

                    DebugLog.WriteLine("执行列表发送...");
                    await rawSendViewModel.TestSendListAsync();

                    DebugLog.WriteLine("\n发送结果 (未连接状态):");
                    for (int i = 0; i < rawSendViewModel.SendItems.Count; i++)
                    {
                        var item = rawSendViewModel.SendItems[i];
                        DebugLog.WriteLine($"  项目 {item.Index}: 状态={item.StatusText}, 选中={item.IsSelected}");
                    }
                }

                DebugLog.WriteLine("\n4. 验证逻辑");
                var selectedItems = rawSendViewModel.SendItems.Where(item => item.IsSelected && item.Status == SendStatus.Pending).ToList();
                DebugLog.WriteLine($"找到 {selectedItems.Count} 个待发送的选中项目");

                if (selectedItems.Count == 0)
                {
                    DebugLog.WriteLine("⚠️  没有找到待发送的选中项目，这可能是用户问题的原因");
                    DebugLog.WriteLine("   可能的原因:");
                    DebugLog.WriteLine("   - 项目没有被选中 (IsSelected = false)");
                    DebugLog.WriteLine("   - 项目状态不是 Pending");
                    DebugLog.WriteLine("   - 项目已经被发送过了");
                }

                DebugLog.WriteLine("\n测试完成");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"测试过程中发生异常: {ex.Message}");
                DebugLog.WriteLine(ex.StackTrace);
            }

            DebugLog.WriteLine("\n按任意键退出...");
            Console.ReadKey();
        }
    }
}