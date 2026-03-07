using serial_scope_wpf.Helpers;
using System.Collections.Concurrent;
using System.IO;
using System.Text;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 串口协议帧日志服务（仅记录 RX/TX 原始帧）
    /// </summary>
    public sealed class SerialFrameLogService : IDisposable
    {
        private const long DefaultSerialFrameMaxBytes = 100L * 1024L * 1024L;
        private readonly string _logDirectory;
        private readonly object _serialFrameLogLock = new();
        private readonly BlockingCollection<SerialFrameLogItem> _serialFrameLogQueue = new();
        private readonly CancellationTokenSource _serialFrameLogCts = new();
        private readonly Task _serialFrameLogTask;
        private long _serialFrameLogSequence;
        private string _serialFrameLogCurrentPath = string.Empty;

        public SerialFrameLogService()
        {
            // 使用External目录下的Logs文件夹
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _logDirectory = Path.Combine(baseDir, "External", "replayLogs");

            if (!Directory.Exists(_logDirectory))
            {
                Directory.CreateDirectory(_logDirectory);
                DebugLog.WriteLine($"Created log directory: {_logDirectory}");
            }

            _serialFrameLogTask = Task.Run(ProcessSerialFrameLogQueueAsync);
        }

        /// <summary>初始化协议帧日志文件路径（后台写入队列使用）</summary>
        public void InitializeSerialFrameLogPath(string filePath)
        {
            if (!string.IsNullOrWhiteSpace(filePath))
            {
                _serialFrameLogCurrentPath = filePath;
            }
        }

        /// <summary>
        /// 将协议帧收发记录加入后台队列（按时间戳排序写入）
        /// </summary>
        public void EnqueueSerialFrameRecord(string direction, byte[] data, DateTime timestamp, long maxFileBytes)
        {
            var item = new SerialFrameLogItem
            {
                Direction = direction,
                Data = data?.ToArray() ?? Array.Empty<byte>(),
                Timestamp = timestamp,
                MaxFileBytes = maxFileBytes,
                Sequence = Interlocked.Increment(ref _serialFrameLogSequence)
            };

            _serialFrameLogQueue.Add(item);
        }

        /// <summary>获取默认协议帧日志文件路径</summary>
        public string GetDefaultSerialFrameLogFilePath()
        {
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var fileName = $"serial_frame_{timestamp}.txt";
            return Path.Combine(_logDirectory, fileName);
        }

        private string RotateSerialFrameLogIfNeeded(string filePath, long maxFileBytes)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(filePath))
                {
                    return GetDefaultSerialFrameLogFilePath();
                }

                var info = new FileInfo(filePath);
                if (!info.Exists)
                {
                    return filePath;
                }

                if (info.Length >= maxFileBytes)
                {
                    return GetDefaultSerialFrameLogFilePath();
                }

                return filePath;
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"SerialFrameLogService.RotateSerialFrameLogIfNeeded failed | {ex}");
                return filePath;
            }
        }

        private string FormatSerialFrameRecord(string direction, byte[] data, DateTime timestamp)
        {
            var timeStr = timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff");
            var dir = direction.ToUpperInvariant();
            var dataHex = BitConverter.ToString(data).Replace("-", " ");
            return $"{timeStr} - {dir} {dataHex}";
        }

        private async Task ProcessSerialFrameLogQueueAsync()
        {
            var buffer = new List<SerialFrameLogItem>();
            var token = _serialFrameLogCts.Token;

            while (!token.IsCancellationRequested)
            {
                try
                {
                    var first = _serialFrameLogQueue.Take(token);
                    buffer.Add(first);

                    await Task.Delay(10, token).ConfigureAwait(false);

                    while (_serialFrameLogQueue.TryTake(out var next))
                    {
                        buffer.Add(next);
                    }

                    buffer.Sort((a, b) =>
                    {
                        int cmp = a.Timestamp.CompareTo(b.Timestamp);
                        return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
                    });

                    foreach (var item in buffer)
                    {
                        WriteSerialFrameRecord(item);
                    }

                    buffer.Clear();
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    DebugLog.WriteLine($"SerialFrameLogService.ProcessSerialFrameLogQueueAsync failed | {ex}");
                }
            }
        }

        private void WriteSerialFrameRecord(SerialFrameLogItem item)
        {
            lock (_serialFrameLogLock)
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(_serialFrameLogCurrentPath))
                    {
                        _serialFrameLogCurrentPath = GetDefaultSerialFrameLogFilePath();
                    }

                    var targetPath = RotateSerialFrameLogIfNeeded(
                        _serialFrameLogCurrentPath,
                        item.MaxFileBytes > 0 ? item.MaxFileBytes : DefaultSerialFrameMaxBytes);
                    _serialFrameLogCurrentPath = targetPath;

                    var line = FormatSerialFrameRecord(item.Direction, item.Data, item.Timestamp);
                    File.AppendAllText(targetPath, line + Environment.NewLine, Encoding.UTF8);
                }
                catch (Exception ex)
                {
                    DebugLog.WriteLine($"SerialFrameLogService.WriteSerialFrameRecord failed | {ex}");
                }
            }
        }

        public void Dispose()
        {
            _serialFrameLogCts.Cancel();
            _serialFrameLogCts.Dispose();
            _serialFrameLogQueue.CompleteAdding();
            _serialFrameLogTask.Wait();
        }

        private sealed class SerialFrameLogItem
        {
            public string Direction { get; set; } = string.Empty;
            public byte[] Data { get; set; } = Array.Empty<byte>();
            public DateTime Timestamp { get; set; }
            public long MaxFileBytes { get; set; }
            public long Sequence { get; set; }
        }
    }
}
