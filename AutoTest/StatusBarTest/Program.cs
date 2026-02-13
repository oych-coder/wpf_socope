using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using serial_scope_wpf.Services;
using serial_scope_wpf.ViewModels;
using System.Windows;

namespace StatusBarTest
{
    class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            // 创建WPF应用程序实例以支持Dispatcher
            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            Task.Run(async () =>
            {
                await RunTestAsync();
                app.Dispatcher.Invoke(() => app.Shutdown());
            });

            app.Run();
        }

        static async Task RunTestAsync()
        {
            Console.WriteLine("MainViewModel 状态栏计数器和显示数据测试");
            Console.WriteLine("=======================================");

            try
            {
                // 创建MainViewModel实例
                var mainViewModel = new MainViewModel();

                Console.WriteLine("1. 初始状态检查");
                Console.WriteLine($"RxCount: {mainViewModel.RxCount}");
                Console.WriteLine($"TxCount: {mainViewModel.TxCount}");
                Console.WriteLine($"RawSend DisplayData长度: {mainViewModel.SendReplayViewModel.RawSendViewModel.DisplayData.Length}");

                Console.WriteLine("\n2. 模拟串口连接");
                // 连接到虚拟串口（会失败，但可以测试事件注册）
                mainViewModel.ConnectCommand.Execute(null);
                await Task.Delay(100); // 等待连接尝试完成

                Console.WriteLine("连接状态: " + (mainViewModel.IsConnected ? "已连接" : "未连接"));

                Console.WriteLine("\n3. 测试属性访问和初始化");
                // 直接测试属性访问
                Console.WriteLine($"SendReplayViewModel != null: {mainViewModel.SendReplayViewModel != null}");
                Console.WriteLine($"RawSendViewModel != null: {mainViewModel.SendReplayViewModel?.RawSendViewModel != null}");

                // 测试DisplayData的初始状态
                var rawSendVM = mainViewModel.SendReplayViewModel.RawSendViewModel;
                Console.WriteLine($"初始DisplayData: '{rawSendVM.DisplayData}'");

                // 手动调用AddReceivedData和AddSentData方法
                Console.WriteLine("\n4. 手动调用数据添加方法");
                var testData = new byte[] { 0x55, 0xAA, 0x04, 0x00, 0xFB, 0xFF, 0x01, 0x02, 0x03, 0x04, 0x12, 0x34 };

                rawSendVM.AddReceivedData(testData);
                await Task.Delay(50); // 等待UI更新

                Console.WriteLine("调用AddReceivedData后:");
                Console.WriteLine($"DisplayData长度: {rawSendVM.DisplayData.Length}");
                Console.WriteLine($"DisplayData内容: {rawSendVM.DisplayData}");

                rawSendVM.AddSentData(testData);
                await Task.Delay(50); // 等待UI更新

                Console.WriteLine("调用AddSentData后:");
                Console.WriteLine($"DisplayData长度: {rawSendVM.DisplayData.Length}");
                var lines = rawSendVM.DisplayData.Split('\n');
                Console.WriteLine($"DisplayData行数: {lines.Length}");
                if (lines.Length >= 2)
                {
                    Console.WriteLine("最后两行内容:");
                    Console.WriteLine(lines[^3]); // 倒数第三行
                    Console.WriteLine(lines[^2]); // 倒数第二行
                }

                Console.WriteLine("\n5. 测试ASCII模式显示");
                rawSendVM.IsDisplayAsciiMode = true;

                // 测试ASCII数据
                var asciiData = System.Text.Encoding.ASCII.GetBytes("Hello World!");
                rawSendVM.AddReceivedData(asciiData);
                await Task.Delay(50);

                Console.WriteLine("ASCII模式DisplayData内容预览:");
                var asciiPreview = rawSendVM.DisplayData;
                if (asciiPreview.Length > 300)
                    asciiPreview = asciiPreview.Substring(asciiPreview.Length - 300);
                Console.WriteLine(asciiPreview);

                Console.WriteLine("\n测试完成");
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