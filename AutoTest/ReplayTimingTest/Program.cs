using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using serial_scope_wpf.Services;

namespace ReplayTimingTest
{
    internal static class Program
    {
        private const int DefaultTimeoutMs = 5000;

        private static async Task<int> Main(string[] args)
        {
            try
            {
                DebugLog.WriteLine("=== Replay Timing Tests ===");

                await TestContinuousReplayAsync();
                await TestStepReplayWithGapAsync();
                await TestHighFrameReplayAsync();

                DebugLog.WriteLine("All replay timing tests passed.");
                return 0;
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"Replay timing tests failed: {ex.Message}");
                DebugLog.WriteLine(ex.StackTrace);
                return 1;
            }
        }

        private static async Task TestContinuousReplayAsync()
        {
            DebugLog.WriteLine("\n[Case1] 连续回放测试（逐帧）");

            string logFile = CreateTempLogFile(BuildFrames(200, DateTime.Now, 5));

            var replay = new ReplayService();
            int frameCount = 0;
            var stopped = new TaskCompletionSource<bool>();

            replay.FrameReady += _ => Interlocked.Increment(ref frameCount);
            replay.PlaybackStopped += () => stopped.TrySetResult(true);

            await replay.LoadAsync(logFile);
            replay.SetSpeed(200); // 加速播放
            replay.SetStepMilliseconds(0);
            replay.Start();

            await WaitWithTimeoutAsync(stopped.Task, DefaultTimeoutMs, "连续回放超时");

            int expected = replay.GetFrameCount();
            Assert(frameCount == expected, $"连续回放帧数不匹配: expected {expected}, got {frameCount}");
            DebugLog.WriteLine($"✓ 连续回放完成，帧数 {frameCount}");
        }

        private static async Task TestStepReplayWithGapAsync()
        {
            DebugLog.WriteLine("\n[Case2] 步进回放 + 空档快进测试");

            var frames = new List<SerialFrame>();
            var start = DateTime.Now;

            frames.AddRange(BuildFrames(30, start, 10));
            frames.AddRange(BuildFrames(20, start.AddMilliseconds(2000), 10)); // 中间空档

            string logFile = CreateTempLogFile(frames);

            var replay = new ReplayService();
            int frameCount = 0;
            var stopped = new TaskCompletionSource<bool>();

            replay.FrameReady += _ => Interlocked.Increment(ref frameCount);
            replay.PlaybackStopped += () => stopped.TrySetResult(true);

            await replay.LoadAsync(logFile);
            replay.SetSpeed(50); // 加速播放
            replay.SetStepMilliseconds(100);
            replay.Start();

            await WaitWithTimeoutAsync(stopped.Task, DefaultTimeoutMs, "步进回放超时");

            int expected = replay.GetFrameCount();
            Assert(frameCount == expected, $"步进回放帧数不匹配: expected {expected}, got {frameCount}");
            DebugLog.WriteLine($"✓ 步进回放完成，帧数 {frameCount}");
        }

        private static async Task TestHighFrameReplayAsync()
        {
            DebugLog.WriteLine("\n[Case3] 高帧数压力测试（2分钟时长，16倍速率）");

            const int durationSeconds = 120;
            const int intervalMs = 5;
            int totalFrames = (durationSeconds * 1000) / intervalMs;
            string logFile = CreateTempLogFile(BuildFrames(totalFrames, DateTime.Now, intervalMs));

            var replay = new ReplayService();
            int frameCount = 0;
            var stopped = new TaskCompletionSource<bool>();

            replay.FrameReady += _ => Interlocked.Increment(ref frameCount);
            replay.PlaybackStopped += () => stopped.TrySetResult(true);

            await replay.LoadAsync(logFile);
            replay.SetSpeed(16); // 16倍速率
            replay.SetStepMilliseconds(0);

            var originalOut = Console.Out;
            try
            {
                Console.SetOut(TextWriter.Null); // 压制回放日志输出
                replay.Start();
                await WaitWithTimeoutAsync(stopped.Task, DefaultTimeoutMs * 6, "高帧数回放超时");
            }
            finally
            {
                Console.SetOut(originalOut);
            }

            int expected = replay.GetFrameCount();
            Assert(frameCount == expected, $"高帧数回放帧数不匹配: expected {expected}, got {frameCount}");
            DebugLog.WriteLine($"✓ 高帧数回放完成，帧数 {frameCount}");
        }

        private static async Task WaitWithTimeoutAsync(Task task, int timeoutMs, string message)
        {
            var completed = await Task.WhenAny(task, Task.Delay(timeoutMs));
            if (completed != task)
            {
                throw new TimeoutException(message);
            }
        }

        private static List<SerialFrame> BuildFrames(int count, DateTime start, int intervalMs)
        {
            var frames = new List<SerialFrame>();
            for (int i = 0; i < count; i++)
            {
                frames.Add(new SerialFrame
                {
                    Timestamp = start.AddMilliseconds(i * intervalMs),
                    Direction = "RX",
                    RawData = BuildRawFrameBytes((byte)(i % 255))
                });
            }
            return frames;
        }

        private static string CreateTempLogFile(IEnumerable<SerialFrame> frames)
        {
            string folder = Path.Combine(Path.GetTempPath(), "ReplayTimingTest");
            Directory.CreateDirectory(folder);
            string filePath = Path.Combine(folder, $"replay_{Guid.NewGuid():N}.log");

            var lines = frames.Select(f => $"{f.Timestamp:yyyy-MM-dd HH:mm:ss.fff} - {f.Direction} {ToHex(f.RawData)}");
            File.WriteAllLines(filePath, lines);

            return filePath;
        }

        private static string ToHex(byte[] data)
        {
            return string.Join(" ", data.Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));
        }

        private static byte[] BuildRawFrameBytes(byte cmd)
        {
            // 55 AA | LenL LenH | ~LenL ~LenH | Data... | CRC_L CRC_H
            const byte header0 = 0x55;
            const byte header1 = 0xAA;
            const ushort length = 1; // 仅包含命令字节
            byte lenL = (byte)(length & 0xFF);
            byte lenH = (byte)((length >> 8) & 0xFF);
            byte compL = (byte)~lenL;
            byte compH = (byte)~lenH;

            return new byte[]
            {
                header0, header1,
                lenL, lenH,
                compL, compH,
                cmd,
                0x00, 0x00 // CRC
            };
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }
    }
}
