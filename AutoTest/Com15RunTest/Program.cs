using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using serial_scope_wpf.Services;
using serial_scope_wpf.ViewModels;
using serial_scope_wpf.Models;

namespace Com15RunTest
{
    class Program
    {
        static async Task<int> Main(string[] args)
        {
            DebugLog.WriteLine("Com15RunTest: 将尝试连接 COM15 并运行 LoopCount=2 的列表循环发送测试");
            try
            {
                var services = new ServiceCollection();
                services.AddLogging(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Information));
                services.AddSingleton<ISerialService, SerialService>();
                var provider = services.BuildServiceProvider();
                var serialService = provider.GetRequiredService<ISerialService>();

                // 连接 COM15（波特率 115200）
                DebugLog.WriteLine("尝试连接 COM15...");
                bool connected = await serialService.ConnectAsync("COM15", 115200);
                DebugLog.WriteLine($"连接 COM15 结果: {connected}");
                if (!connected)
                {
                    DebugLog.WriteLine("无法连接 COM15，测试终止。");
                    return 2;
                }

                var vm = new RawSendViewModel(serialService);
                // 添加两个发送项，并默认选中
                vm.DataContent = "AA BB CC DD";
                vm.SendType = SendType.HEX;
                vm.SendInterval = 200; // 每项间隔 200ms，用于观察
                vm.AddToListCommand.Execute(null);

                vm.DataContent = "11 22 33 44";
                vm.SendType = SendType.HEX;
                vm.SendInterval = 300; // 第二项间隔 300ms
                vm.AddToListCommand.Execute(null);

                DebugLog.WriteLine("已添加 2 个选中项：");
                foreach (var it in vm.SendItems)
                {
                    DebugLog.WriteLine($"  Index={it.Index}, Data={it.Data}, Interval={it.Interval}, Status={it.Status}");
                }

                // 手动通过 SerialService 发送一次每个项的数据以验证底层串口发送是否可用
                DebugLog.WriteLine("尝试通过 SerialService 手动发送每个项以验证底层串口...");
                foreach (var it in vm.SendItems)
                {
                    var hex = System.Text.RegularExpressions.Regex.Replace(it.Data, "\\s+", "");
                    if (hex.Length % 2 != 0)
                    {
                        DebugLog.WriteLine($"  Item {it.Index} 数据长度不合法: {it.Data}");
                        continue;
                    }
                    var bytes = new byte[hex.Length / 2];
                    for (int j = 0; j < bytes.Length; j++)
                    {
                        bytes[j] = Convert.ToByte(hex.Substring(j * 2, 2), 16);
                    }
                    var ok = await serialService.SendDataAsync(bytes);
                    DebugLog.WriteLine($"  手动发送 Item {it.Index} 结果: {ok}");
                    await Task.Delay(50);
                }

                // 设置循环次数为 2 并启动
                vm.LoopCount = 2;
                DebugLog.WriteLine($"设置 LoopCount={vm.LoopCount}，开始循环发送...\n先执行一次单次列表发送以验证行为（TestSendListAsync）...");

                // 先执行一次单次列表发送以便观察单次发送是否成功
                await vm.TestSendListAsync();
                // 额外：尝试直接通过反射调用私有 SendListCoreAsync 以观察行为
                var coreMi = typeof(RawSendViewModel).GetMethod("SendListCoreAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (coreMi != null)
                {
                    DebugLog.WriteLine("通过反射调用 SendListCoreAsync（不带 token）...");
                    var taskObjCore = coreMi.Invoke(vm, new object?[] { System.Threading.CancellationToken.None, false });
                    if (taskObjCore is Task coreTask)
                    {
                        await coreTask;
                        DebugLog.WriteLine("反射调用 SendListCoreAsync 完成");
                    }
                }
                DebugLog.WriteLine("单次列表发送完成，当前状态：");
                foreach (var it in vm.SendItems)
                {
                    DebugLog.WriteLine($"  Index={it.Index}, Data={it.Data}, Status={it.Status}");
                }

                // 手动重置状态为 Pending，以便循环发送可以重新发送
                DebugLog.WriteLine("重置所有选中项状态为 Pending...");
                foreach (var it in vm.SendItems.Where(i => i.IsSelected))
                {
                    it.Status = serial_scope_wpf.Models.SendStatus.Pending;
                }
                DebugLog.WriteLine("重置后状态：");
                foreach (var it in vm.SendItems)
                {
                    DebugLog.WriteLine($"  Index={it.Index}, Data={it.Data}, Status={it.Status}");
                }

                // 通过公开的命令触发循环发送（ViewModel 内部方法是 private），先尝试命令
                DebugLog.WriteLine("调用 SendListCommand.Execute(null) 启动循环发送...");
                var startTime = DateTime.Now;
                vm.SendListCommand.Execute(null);

                // 等待短时间观察是否启动
                DebugLog.WriteLine("等待循环发送开始...");
                var startWait = 0;
                while (!vm.IsSending && startWait < 50) // 等待5秒
                {
                    await Task.Delay(100);
                    startWait++;
                    if (startWait % 10 == 0)
                    {
                        DebugLog.WriteLine($"等待启动中... {startWait * 100}ms");
                    }
                }

                if (!vm.IsSending)
                {
                    DebugLog.WriteLine("命令执行后仍未检测到 IsSending=true，可能是异步命令未启动或立即完成");
                    DebugLog.WriteLine("尝试通过反射直接调用 SendListAsync...");
                    // 反射调用 private Task SendListAsync()
                    var mi = typeof(RawSendViewModel).GetMethod("SendListAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    if (mi != null)
                    {
                        var taskObj = mi.Invoke(vm, null);
                        if (taskObj is Task task)
                        {
                            DebugLog.WriteLine("私有方法已调用，等待完成...");
                            await task;
                            DebugLog.WriteLine("反射调用完成");
                        }
                        else
                        {
                            DebugLog.WriteLine("反射返回值非 Task，无法等待");
                        }
                    }
                    else
                    {
                        DebugLog.WriteLine("未能通过反射找到 SendListAsync 方法");
                    }
                }
                else
                {
                    // 如果命令已启动，则等待完成
                    DebugLog.WriteLine("循环发送已启动，等待完成...");
                    var waitCount = 0;
                    while (vm.IsSending && waitCount < 200) // 最多等待20秒
                    {
                        await Task.Delay(100);
                        waitCount++;
                        if (waitCount % 20 == 0) // 每2秒打印一次
                        {
                            DebugLog.WriteLine($"仍在发送中... {waitCount * 100}ms, IsSending={vm.IsSending}");
                            foreach (var it in vm.SendItems)
                            {
                                DebugLog.WriteLine($"  状态: Index={it.Index}, Status={it.Status}");
                            }
                        }
                    }
                    if (vm.IsSending)
                    {
                        DebugLog.WriteLine("等待超时，强制停止");
                        vm.StopSendCommand.Execute(null);
                        await Task.Delay(500);
                    }
                    DebugLog.WriteLine("循环发送完成");
                }

                var endTime = DateTime.Now;
                var duration = endTime - startTime;
                DebugLog.WriteLine($"总耗时: {duration.TotalMilliseconds}ms");

                DebugLog.WriteLine("循环发送完成，查看最终状态：");
                foreach (var it in vm.SendItems)
                {
                    DebugLog.WriteLine($"  Index={it.Index}, Data={it.Data}, Status={it.Status}");
                }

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