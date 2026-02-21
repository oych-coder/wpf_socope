using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using serial_scope_wpf.Services;
using serial_scope_wpf.ViewModels;
using serial_scope_wpf.Models;

namespace SendListTest
{
    class Program
    {
        static async Task Main(string[] args)
        {
            DebugLog.WriteLine("发送列表功能完善测试");
            DebugLog.WriteLine("====================");

            try
            {
                // 设置依赖注入
                var services = new ServiceCollection();
                services.AddLogging(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Information));
                services.AddSingleton<ISerialService, SerialService>();

                var serviceProvider = services.BuildServiceProvider();
                var serialService = serviceProvider.GetRequiredService<ISerialService>();

                // 创建RawSendViewModel实例
                var rawSendViewModel = new RawSendViewModel(serialService);

                DebugLog.WriteLine("1. 测试序号自动重新编号");

                // 添加3个项目
                rawSendViewModel.DataContent = "11 22";
                rawSendViewModel.SendType = SendType.HEX;
                rawSendViewModel.SendCount = 1;
                rawSendViewModel.SendInterval = 50;
                rawSendViewModel.AddToListCommand.Execute(null);

                rawSendViewModel.DataContent = "33 44";
                rawSendViewModel.SendType = SendType.HEX;
                rawSendViewModel.SendCount = 1;
                rawSendViewModel.SendInterval = 50;
                rawSendViewModel.AddToListCommand.Execute(null);

                rawSendViewModel.DataContent = "55 66";
                rawSendViewModel.SendType = SendType.HEX;
                rawSendViewModel.SendCount = 1;
                rawSendViewModel.SendInterval = 50;
                rawSendViewModel.AddToListCommand.Execute(null);

                DebugLog.WriteLine("添加3个项目后的序号:");
                foreach (var item in rawSendViewModel.SendItems)
                {
                    DebugLog.WriteLine($"  项目 {item.Index}: {item.Data}");
                }

                // 选中第2个项目并删除
                rawSendViewModel.SendItems[1].IsSelected = true;
                rawSendViewModel.DeleteSelectedCommand.Execute(null);

                DebugLog.WriteLine("删除第2个项目后的序号:");
                foreach (var item in rawSendViewModel.SendItems)
                {
                    DebugLog.WriteLine($"  项目 {item.Index}: {item.Data}");
                }

                DebugLog.WriteLine("\n2. 测试列表发送（串口未连接）");

                // 重置项目状态
                foreach (var item in rawSendViewModel.SendItems)
                {
                    item.Status = SendStatus.Pending;
                }

                // 确保串口未连接
                await serialService.DisconnectAsync();

                DebugLog.WriteLine("开始列表发送测试...");
                var startTime = DateTime.Now;

                // 执行发送
                await rawSendViewModel.TestSendListAsync();

                var elapsed = DateTime.Now - startTime;
                DebugLog.WriteLine($"列表发送完成，耗时: {elapsed.TotalMilliseconds:F0}ms");

                DebugLog.WriteLine("\n列表发送结果:");
                foreach (var item in rawSendViewModel.SendItems)
                {
                    DebugLog.WriteLine($"  项目 {item.Index}: {item.Status}");
                }

                // 验证结果
                bool allCompleted = rawSendViewModel.SendItems.All(item =>
                    item.Status == SendStatus.Success || item.Status == SendStatus.Failed);

                if (allCompleted)
                {
                    DebugLog.WriteLine("\n✅ 测试通过：列表发送功能正常");
                }
                else
                {
                    DebugLog.WriteLine("\n❌ 测试失败：有些项目未完成处理");
                }

            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"❌ 测试出错: {ex.Message}");
                DebugLog.WriteLine(ex.StackTrace);
            }

            DebugLog.WriteLine("\n按任意键退出...");
            Console.ReadKey();
        }
    }
}