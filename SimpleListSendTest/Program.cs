using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using serial_scope_wpf.Services;
using serial_scope_wpf.ViewModels;
using serial_scope_wpf.Models;

namespace SimpleListSendTest
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.WriteLine("普通列表发送自动化测试");
            Console.WriteLine("========================");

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

                Console.WriteLine("1. 测试数据长度自动计算");

                // 测试HEX数据
                rawSendViewModel.DataContent = "AA BB CC DD EE FF";
                rawSendViewModel.SendType = SendType.HEX;
                Console.WriteLine($"HEX数据长度: {rawSendViewModel.DataLength} (期望: 6)");

                // 测试ASCII数据
                rawSendViewModel.DataContent = "Hello World";
                rawSendViewModel.SendType = SendType.ASCII;
                Console.WriteLine($"ASCII数据长度: {rawSendViewModel.DataLength} (期望: 11)");

                Console.WriteLine("\n2. 添加项目到发送列表");

                // 添加HEX项目
                rawSendViewModel.DataContent = "11 22 33";
                rawSendViewModel.SendType = SendType.HEX;
                rawSendViewModel.SendCount = 1;
                rawSendViewModel.SendInterval = 50;
                rawSendViewModel.AddToListCommand.Execute(null);

                // 添加ASCII项目
                rawSendViewModel.DataContent = "Test";
                rawSendViewModel.SendType = SendType.ASCII;
                rawSendViewModel.SendCount = 2;
                rawSendViewModel.SendInterval = 100;
                rawSendViewModel.AddToListCommand.Execute(null);

                Console.WriteLine($"列表中有 {rawSendViewModel.SendItems.Count} 个项目:");
                foreach (var item in rawSendViewModel.SendItems)
                {
                    Console.WriteLine($"  项目 {item.Index}: 数据='{item.Data}', 类型={item.Type}, 长度={item.Length}, 次数={item.Count}, 间隔={item.Interval}ms");
                }

                Console.WriteLine("\n3. 测试列表发送（串口未连接）");

                // 确保串口未连接
                await serialService.DisconnectAsync();

                // 设置发送参数
                rawSendViewModel.IsParallelMode = false; // 顺序发送
                rawSendViewModel.StopOnFailure = false;

                Console.WriteLine("开始列表发送...");
                var startTime = DateTime.Now;

                // 使用测试用的公开发送方法，确保异步操作完成
                await rawSendViewModel.TestSendListAsync();

                var elapsed = DateTime.Now - startTime;
                Console.WriteLine($"发送完成，耗时: {elapsed.TotalMilliseconds:F0}ms");

                Console.WriteLine("\n发送结果:");
                foreach (var item in rawSendViewModel.SendItems)
                {
                    Console.WriteLine($"  项目 {item.Index}: {item.Status}");
                }

                // 验证结果
                bool allCompleted = rawSendViewModel.SendItems.All(item =>
                    item.Status == SendStatus.Success || item.Status == SendStatus.Failed);

                if (allCompleted)
                {
                    Console.WriteLine("\n✅ 测试通过：所有项目都已处理完成");
                }
                else
                {
                    Console.WriteLine("\n❌ 测试失败：有些项目未完成处理");
                }

                Console.WriteLine("\n4. 测试清空列表");
                rawSendViewModel.ClearListCommand.Execute(null);
                Console.WriteLine($"清空后列表中有 {rawSendViewModel.SendItems.Count} 个项目");

            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ 测试出错: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }

            Console.WriteLine("\n按任意键退出...");
            Console.ReadKey();
        }
    }
}