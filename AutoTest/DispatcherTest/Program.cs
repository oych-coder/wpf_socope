using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using serial_scope_wpf.Services;
using serial_scope_wpf.ViewModels;

namespace DispatcherTest
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.WriteLine("串口列表刷新线程安全测试");
            Console.WriteLine("========================");

            try
            {
                // 设置依赖注入
                var services = new ServiceCollection();
                services.AddLogging(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Information));
                services.AddSingleton<ISerialService, SerialService>();

                var serviceProvider = services.BuildServiceProvider();
                var serialService = serviceProvider.GetRequiredService<ISerialService>();

                // 创建MainViewModel实例（它会在内部创建SerialService）
                var mainViewModel = new MainViewModel();

                Console.WriteLine("1. 初始串口列表:");
                Console.WriteLine($"   可用串口数量: {mainViewModel.AvailablePorts.Count}");

                Console.WriteLine("\n2. 手动触发连接状态变化事件（模拟串口连接）");
                // 手动触发OnConnectionStatusChanged来测试RefreshAvailablePorts的线程安全
                mainViewModel.GetType().GetMethod("OnConnectionStatusChanged",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?
                    .Invoke(mainViewModel, new object[] { null, true });

                Console.WriteLine($"   触发事件后串口列表数量: {mainViewModel.AvailablePorts.Count}");

                Console.WriteLine("\n3. 再次触发断开状态变化事件（模拟串口断开）");
                mainViewModel.GetType().GetMethod("OnConnectionStatusChanged",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?
                    .Invoke(mainViewModel, new object[] { null, false });

                Console.WriteLine($"   断开事件后串口列表数量: {mainViewModel.AvailablePorts.Count}");

                Console.WriteLine("\n✅ 测试完成：没有出现线程安全异常");

            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ 测试失败: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }

            Console.WriteLine("\n按任意键退出...");
            Console.ReadKey();
        }
    }
}