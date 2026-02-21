using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using serial_scope_wpf.Services;
using serial_scope_wpf.ViewModels;
using serial_scope_wpf.Models;

namespace DbcLoopSendTest
{
    class Program
    {
        static async Task<int> Main(string[] args)
        {
            DebugLog.WriteLine("DbcLoopSendTest: 测试DBC发送页面的循环发送功能");
            try
            {
                var services = new ServiceCollection();
                services.AddLogging(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Information));
                services.AddSingleton<ISerialService, SerialService>();
                services.AddSingleton<IDbcSender, DbcSender>();
                services.AddSingleton<IDbcParser, DbcParser>();
                services.AddSingleton<IProtocolParser, ProtocolParser>();
                services.AddSingleton<ExternalFileManager>();
                var provider = services.BuildServiceProvider();

                var serialService = provider.GetRequiredService<ISerialService>();
                var dbcSender = provider.GetRequiredService<IDbcSender>();
                var externalFileManager = provider.GetRequiredService<ExternalFileManager>();

                // 连接串口（假设COM15可用）
                DebugLog.WriteLine("尝试连接 COM15...");
                bool connected = await serialService.ConnectAsync("COM15", 115200);
                DebugLog.WriteLine($"连接 COM15 结果: {connected}");
                if (!connected)
                {
                    DebugLog.WriteLine("无法连接 COM15，测试终止。");
                    return 2;
                }

                var vm = new DbcSendViewModel(serialService, dbcSender, externalFileManager);

                // 手动添加一个测试DBC消息（因为实际加载DBC文件比较复杂）
                var testMessage = new DbcMessage
                {
                    Name = "TestMessage",
                    IdHex = "0x123",
                    Dlc = "8"
                };
                vm.DbcMessages.Add(new DbcMessageViewModel(testMessage));

                // 检查是否有DBC消息
                DebugLog.WriteLine($"DBC消息数量: {vm.DbcMessages.Count}");
                if (vm.DbcMessages.Count == 0)
                {
                    DebugLog.WriteLine("没有DBC消息，测试终止。");
                    return 3;
                }

                // 选择第一个消息并添加到发送列表
                var firstMessage = vm.DbcMessages.First();
                DebugLog.WriteLine($"选择消息: {firstMessage.Name}, ID: {firstMessage.IdHex}, DLC: {firstMessage.Dlc}");

                vm.AddSendFrameCommand.Execute(firstMessage);

                if (vm.SendFrames.Count == 0)
                {
                    DebugLog.WriteLine("添加发送帧失败，测试终止。");
                    return 4;
                }

                var frame = vm.SendFrames.First();
                frame.IsSelected = true; // 选中帧
                frame.PeriodMs = "200"; // 设置间隔200ms

                DebugLog.WriteLine($"添加的发送帧: {frame.MessageName}, 间隔: {frame.PeriodMs}ms, 选中: {frame.IsSelected}");

                // 测试单次发送
                DebugLog.WriteLine("测试单次发送...");
                vm.SendOnceCommand.Execute(null);
                await Task.Delay(500); // 等待发送完成
                DebugLog.WriteLine($"单次发送后状态: {frame.Status}, 已发: {frame.SentCount}");

                // 测试循环发送 LoopCount=2
                DebugLog.WriteLine("测试循环发送 LoopCount=2...");
                vm.LoopCount = 2;
                var startTime = DateTime.Now;

                // 执行循环发送命令
                vm.SendListLoopCommand.Execute(null);

                // 等待完成（简单的等待逻辑）
                await Task.Delay(2000); // 等待2秒，应该足够完成2次循环

                var endTime = DateTime.Now;
                var duration = endTime - startTime;
                DebugLog.WriteLine($"循环发送耗时: {duration.TotalMilliseconds}ms");
                DebugLog.WriteLine($"循环发送后状态: {frame.Status}, 已发: {frame.SentCount}");

                // 测试停止功能
                DebugLog.WriteLine("测试停止功能...");
                vm.LoopCount = 5; // 设置为5次循环
                vm.SendListLoopCommand.Execute(null);
                await Task.Delay(300); // 等待开始
                vm.StopListLoopCommand.Execute(null); // 停止
                await Task.Delay(500); // 等待停止完成
                DebugLog.WriteLine($"停止测试后状态: {frame.Status}, 已发: {frame.SentCount}");

                // 断开串口
                await serialService.DisconnectAsync();
                DebugLog.WriteLine("已断开 COM15。");

                return 0;
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"测试异常: {ex}");
                return 1;
            }
        }
    }
}