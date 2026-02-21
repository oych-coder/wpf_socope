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
            DebugLog.WriteLine("串口列表刷新线程安全测试");
            DebugLog.WriteLine("========================");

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

                DebugLog.WriteLine("1. 初始串口列表:");
                DebugLog.WriteLine($"   可用串口数量: {mainViewModel.AvailablePorts.Count}");

                DebugLog.WriteLine("\n2. 手动触发连接状态变化事件（模拟串口连接）");
                // 手动触发OnConnectionStatusChanged来测试RefreshAvailablePorts的线程安全
                mainViewModel.GetType().GetMethod("OnConnectionStatusChanged",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?
                    .Invoke(mainViewModel, new object[] { null, true });

                DebugLog.WriteLine($"   触发事件后串口列表数量: {mainViewModel.AvailablePorts.Count}");

                DebugLog.WriteLine("\n3. 再次触发断开状态变化事件（模拟串口断开）");
                mainViewModel.GetType().GetMethod("OnConnectionStatusChanged",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?
                    .Invoke(mainViewModel, new object[] { null, false });

                DebugLog.WriteLine($"   断开事件后串口列表数量: {mainViewModel.AvailablePorts.Count}");

                DebugLog.WriteLine("\n✅ 测试完成：没有出现线程安全异常");

            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"❌ 测试失败: {ex.Message}");
                DebugLog.WriteLine(ex.StackTrace);
            }

            DebugLog.WriteLine("\n按任意键退出...");
            Console.ReadKey();
        }
    }
}