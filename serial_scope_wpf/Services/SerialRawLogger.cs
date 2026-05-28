using serial_scope_wpf.Helpers;
using System.Collections.Concurrent;
using System.IO;
using System.Text;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 串口原始数据日志记录器
    /// 仅在串口数据源模式下工作，将收发的原始字节写入 .txt 文件
    /// 生成的文件格式与 SerialLogParser 兼容，可直接用于回放
    /// 
    /// 单串口模式文件格式（每行）：
    ///   2026-03-07 15:42:35.216 - RX 55 AA 0A 00 F5 FF 01 02 ...
    ///   2026-03-07 15:42:35.220 - TX 55 AA 08 00 F7 FF 01 02 ...
    /// 
    /// 双串口监听模式文件格式（每行）：
    ///   2026-03-07 15:42:35.216 - CH1 55 AA 0A 00 F5 FF 01 02 ...
    ///   2026-03-07 15:42:35.220 - CH2 55 AA 08 00 F7 FF 01 02 ...
    /// </summary>
    public sealed class SerialRawLogger : IDisposable
    {
        private readonly string _logDirectory;
        private readonly BlockingCollection<LogEntry> _queue = new(boundedCapacity: 50_000);
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _writerTask;

        private StreamWriter? _writer;
        private string? _currentFilePath;
        private bool _hasWrittenData;
        private bool _disposed;

        public SerialRawLogger()
        {
            // 日志目录：项目运行目录下的 External/replayLogs/
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _logDirectory = Path.Combine(baseDir, "External", "replayLogs");

            if (!Directory.Exists(_logDirectory))
            {
                Directory.CreateDirectory(_logDirectory);
            }

            // 启动后台写入线程
            _writerTask = Task.Run(ProcessQueueAsync);
        }

        /// <summary>
        /// 开始新的日志会话（串口连接时调用）
        /// 创建新的日志文件，文件名包含时间戳
        /// </summary>
        public void StartSession()
        {
            // 先关闭上一个会话（如果有）
            StopSession();

            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            _currentFilePath = Path.Combine(_logDirectory, $"serial_raw_{timestamp}.txt");
            _hasWrittenData = false;

            // 在后台线程创建文件流（通过特殊队列项触发）
            _queue.Add(new LogEntry { IsStartSession = true, FilePath = _currentFilePath });
        }

        /// <summary>
        /// 停止当前日志会话（串口断开或程序退出时调用）
        /// 如果没有写入任何数据，则删除空文件
        /// </summary>
        public void StopSession()
        {
            // 发送停止信号到后台线程
            _queue.Add(new LogEntry { IsStopSession = true });
        }

        /// <summary>
        /// 记录接收到的原始数据（在串口接收回调中调用，线程安全）
        /// </summary>
        public void LogReceived(byte[] rawData, DateTime timestamp)
        {
            if (_disposed || rawData == null || rawData.Length == 0) return;
            _queue.TryAdd(new LogEntry
            {
                Direction = "RX",
                RawData = rawData,
                Timestamp = timestamp
            });
        }

        /// <summary>
        /// 记录发送的原始数据（在串口发送回调中调用，线程安全）
        /// </summary>
        public void LogSent(byte[] rawData, DateTime timestamp)
        {
            if (_disposed || rawData == null || rawData.Length == 0) return;
            _queue.TryAdd(new LogEntry
            {
                Direction = "TX",
                RawData = rawData,
                Timestamp = timestamp
            });
        }

        /// <summary>
        /// 记录双串口监听模式的通道数据（Direction 为 "CH1" 或 "CH2"）
        /// 生成格式：2026-03-07 15:42:35.216 - CH1 55 AA 0A 00 ...
        /// </summary>
        public void LogChannel(byte[] rawData, DateTime timestamp, string channelLabel)
        {
            if (_disposed || rawData == null || rawData.Length == 0) return;
            _queue.TryAdd(new LogEntry
            {
                Direction = channelLabel,  // "CH1" 或 "CH2"
                RawData = rawData,
                Timestamp = timestamp
            });
        }

        /// <summary>
        /// 记录 AT 文本行（AT 模式专用，直接记录原始文本，不做 hex 转换）
        /// 生成格式：2026-03-07 15:42:35.216 - RX +WS_DATA:0,4,test
        /// </summary>
        public void LogReceivedText(string textLine, DateTime timestamp, string direction = "RX")
        {
            if (_disposed || string.IsNullOrEmpty(textLine)) return;
            _queue.TryAdd(new LogEntry
            {
                Direction = direction,
                Timestamp = timestamp,
                AtTextLine = textLine  // AT 文本行直接记录，不走 hex 转换
            });
        }

        /// <summary>后台线程：从队列中取出日志条目并写入文件</summary>
        private async Task ProcessQueueAsync()
        {
            var token = _cts.Token;

            while (!token.IsCancellationRequested)
            {
                try
                {
                    // 阻塞等待第一条
                    var entry = _queue.Take(token);
                    ProcessEntry(entry);

                    // 继续取出队列中已有的条目（批量处理）
                    while (_queue.TryTake(out var next))
                    {
                        ProcessEntry(next);
                    }

                    // 批量写入后刷新一次
                    _writer?.Flush();
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    DebugLog.WriteLine($"[SerialRawLogger] 后台写入异常: {ex.Message}");
                    await Task.Delay(50, token).ConfigureAwait(false);
                }
            }

            // 退出前处理队列中剩余的条目
            while (_queue.TryTake(out var remaining))
            {
                ProcessEntry(remaining);
            }
            CloseWriter();
        }

        /// <summary>处理单条队列条目</summary>
        private void ProcessEntry(LogEntry entry)
        {
            // 开始新会话：创建文件流
            if (entry.IsStartSession)
            {
                CloseWriter();
                try
                {
                    _writer = new StreamWriter(entry.FilePath!, append: false, encoding: Encoding.UTF8)
                    {
                        AutoFlush = false // 手动控制刷新时机
                    };
                    _currentFilePath = entry.FilePath;
                    _hasWrittenData = false;
                    DebugLog.WriteLine($"[SerialRawLogger] 开始日志会话: {_currentFilePath}");
                }
                catch (Exception ex)
                {
                    DebugLog.WriteLine($"[SerialRawLogger] 创建日志文件失败: {ex.Message}");
                    _writer = null;
                }
                return;
            }

            // 停止会话：关闭文件流，删除空文件
            if (entry.IsStopSession)
            {
                CloseWriter();
                return;
            }

            // 写入数据行
            if (_writer != null)
            {
                // AT 文本行模式：直接写入原始文本
                if (entry.AtTextLine != null)
                {
                    // 格式：2026-03-07 15:42:35.216 - RX +WS_DATA:0,4,test
                    var timeStr = entry.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff");
                    _writer.Write(timeStr);
                    _writer.Write(" - ");
                    _writer.Write(entry.Direction);
                    _writer.Write(' ');
                    _writer.WriteLine(entry.AtTextLine);
                    _hasWrittenData = true;
                }
                else if (entry.RawData != null)
                {
                    // Hex 模式：转换为十六进制字符串
                    // 格式：2026-03-07 15:42:35.216 - RX 55 AA 0A 00 F5 FF ...
                    var timeStr = entry.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff");
                    var hexData = BitConverter.ToString(entry.RawData).Replace("-", " ");
                    _writer.Write(timeStr);
                    _writer.Write(" - ");
                    _writer.Write(entry.Direction);
                    _writer.Write(' ');
                    _writer.WriteLine(hexData);
                    _hasWrittenData = true;
                }
            }
        }

        /// <summary>关闭当前写入流，如果没有写入数据则删除空文件</summary>
        private void CloseWriter()
        {
            if (_writer != null)
            {
                try
                {
                    _writer.Flush();
                    _writer.Dispose();
                }
                catch (Exception ex)
                {
                    DebugLog.WriteLine($"[SerialRawLogger] 关闭文件流异常: {ex.Message}");
                }
                _writer = null;
            }

            // 如果没有写入任何数据，删除空文件
            if (_currentFilePath != null && !_hasWrittenData)
            {
                try
                {
                    if (File.Exists(_currentFilePath))
                    {
                        File.Delete(_currentFilePath);
                        DebugLog.WriteLine($"[SerialRawLogger] 删除空日志文件: {_currentFilePath}");
                    }
                }
                catch (Exception ex)
                {
                    DebugLog.WriteLine($"[SerialRawLogger] 删除空文件失败: {ex.Message}");
                }
            }
            else if (_currentFilePath != null && _hasWrittenData)
            {
                DebugLog.WriteLine($"[SerialRawLogger] 日志已保存: {_currentFilePath}");
            }

            _currentFilePath = null;
            _hasWrittenData = false;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            // 先停止当前会话
            StopSession();

            // 通知后台线程退出
            _cts.Cancel();
            _queue.CompleteAdding();

            // 等待后台线程完成（最多等3秒）
            _writerTask.Wait(TimeSpan.FromSeconds(3));

            _cts.Dispose();
            _queue.Dispose();
        }

        /// <summary>队列条目</summary>
        private sealed class LogEntry
        {
            public string? Direction { get; set; }
            public byte[]? RawData { get; set; }
            public DateTime Timestamp { get; set; }
            public bool IsStartSession { get; set; }
            public bool IsStopSession { get; set; }
            public string? FilePath { get; set; }
            /// <summary>AT 模式：直接记录的文本行（非 null 时跳过 hex 转换）</summary>
            public string? AtTextLine { get; set; }
        }
    }
}
