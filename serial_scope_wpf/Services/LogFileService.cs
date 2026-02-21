using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Concurrent;
using serial_scope_wpf.Models;
using serial_scope_wpf.Infrastructure.Logging;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 日志文件服务实现
    /// 支持保存Trace记录、发送/接收数据到日志文件
    /// 日志格式：时间戳 方向 数据(HEX格式)
    /// </summary>
    public sealed class LogFileService : ILogFileService
    {
        private const long DefaultSerialFrameMaxBytes = 100L * 1024L * 1024L;
        private readonly string _logDirectory;
        private readonly object _serialFrameLogLock = new();
        private readonly BlockingCollection<SerialFrameLogItem> _serialFrameLogQueue = new();
        private readonly CancellationTokenSource _serialFrameLogCts = new();
        private readonly Task _serialFrameLogTask;
        private long _serialFrameLogSequence;
        private string _serialFrameLogCurrentPath = string.Empty;

        public LogFileService()
        {
            // 使用External目录下的Logs文件夹
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _logDirectory = Path.Combine(baseDir, "External", "replayLogs");

            // 确保目录存在
            if (!Directory.Exists(_logDirectory))
            {
                Directory.CreateDirectory(_logDirectory);
                AppLogger.Info($"Created log directory: {_logDirectory}");
            }

            // 启动协议帧日志后台写入线程
            _serialFrameLogTask = Task.Run(ProcessSerialFrameLogQueueAsync);
        }

        /// <summary>保存Trace记录到文件</summary>
        public async Task<bool> SaveTraceRecordsAsync(string filePath, IEnumerable<TraceEntry> records)
        {
            try
            {
                AppLogger.Info($"LogFileService.SaveTraceRecordsAsync: Saving {records.Count()} trace records to {filePath}");

                var lines = new List<string>();
                lines.Add("# Serial Scope Trace Log");
                lines.Add($"# Created: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                lines.Add("# Format: Time|Direction|FrameId|DataLength|Data(HEX)|DecodedInfo");
                lines.Add("");

                foreach (var record in records)
                {
                    var line = FormatTraceRecord(record);
                    lines.Add(line);
                }

                await File.WriteAllLinesAsync(filePath, lines, Encoding.UTF8);
                AppLogger.Info($"LogFileService.SaveTraceRecordsAsync: Successfully saved {records.Count()} records");
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error($"LogFileService.SaveTraceRecordsAsync: Failed to save trace records to {filePath}", ex);
                return false;
            }
        }

        /// <summary>保存发送数据到文件</summary>
        public async Task<bool> SaveSentDataAsync(string filePath, byte[] data, DateTime timestamp)
        {
            try
            {
                var line = FormatDataRecord("Tx", data, timestamp);
                await File.WriteAllTextAsync(filePath, line + Environment.NewLine);
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error($"LogFileService.SaveSentDataAsync: Failed to save sent data", ex);
                return false;
            }
        }

        /// <summary>保存接收数据到文件</summary>
        public async Task<bool> SaveReceivedDataAsync(string filePath, byte[] data, DateTime timestamp)
        {
            try
            {
                var line = FormatDataRecord("Rx", data, timestamp);
                await File.WriteAllTextAsync(filePath, line + Environment.NewLine);
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error($"LogFileService.SaveReceivedDataAsync: Failed to save received data", ex);
                return false;
            }
        }

        /// <summary>追加Trace记录到现有文件</summary>
        public async Task<bool> AppendTraceRecordAsync(string filePath, TraceEntry record)
        {
            try
            {
                var line = FormatTraceRecord(record);
                await File.AppendAllTextAsync(filePath, line + Environment.NewLine, Encoding.UTF8);
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error($"LogFileService.AppendTraceRecordAsync: Failed to append trace record", ex);
                return false;
            }
        }

        /// <summary>追加发送数据到现有文件</summary>
        public async Task<bool> AppendSentDataAsync(string filePath, byte[] data, DateTime timestamp)
        {
            try
            {
                var line = FormatDataRecord("Tx", data, timestamp);
                await File.AppendAllTextAsync(filePath, line + Environment.NewLine, Encoding.UTF8);
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error($"LogFileService.AppendSentDataAsync: Failed to append sent data", ex);
                return false;
            }
        }

        /// <summary>追加接收数据到现有文件</summary>
        public async Task<bool> AppendReceivedDataAsync(string filePath, byte[] data, DateTime timestamp)
        {
            try
            {
                var line = FormatDataRecord("Rx", data, timestamp);
                await File.AppendAllTextAsync(filePath, line + Environment.NewLine, Encoding.UTF8);
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error($"LogFileService.AppendReceivedDataAsync: Failed to append received data", ex);
                return false;
            }
        }

        /// <summary>追加协议帧收发记录到现有文件（固定格式）</summary>
        public async Task<bool> AppendSerialFrameRecordAsync(string filePath, string direction, byte[] data, DateTime timestamp)
        {
            try
            {
                var line = FormatSerialFrameRecord(direction, data, timestamp);
                await File.AppendAllTextAsync(filePath, line + Environment.NewLine, Encoding.UTF8);
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error($"LogFileService.AppendSerialFrameRecordAsync: Failed to append serial frame record", ex);
                return false;
            }
        }

        /// <summary>追加协议帧收发记录并按大小自动切换文件（返回实际写入的文件路径）</summary>
        public async Task<string> AppendSerialFrameRecordWithRotationAsync(string filePath, string direction, byte[] data, DateTime timestamp, long maxFileBytes)
        {
            try
            {
                var targetPath = RotateSerialFrameLogIfNeeded(filePath, maxFileBytes > 0 ? maxFileBytes : DefaultSerialFrameMaxBytes);
                var line = FormatSerialFrameRecord(direction, data, timestamp);
                await File.AppendAllTextAsync(targetPath, line + Environment.NewLine, Encoding.UTF8);
                return targetPath;
            }
            catch (Exception ex)
            {
                AppLogger.Error($"LogFileService.AppendSerialFrameRecordWithRotationAsync: Failed to append serial frame record", ex);
                return filePath;
            }
        }

        /// <summary>追加协议帧收发记录并按大小自动切换文件（同步）</summary>
        public string AppendSerialFrameRecordWithRotationSync(string filePath, string direction, byte[] data, DateTime timestamp, long maxFileBytes)
        {
            lock (_serialFrameLogLock)
            {
                try
                {
                    var targetPath = RotateSerialFrameLogIfNeeded(filePath, maxFileBytes > 0 ? maxFileBytes : DefaultSerialFrameMaxBytes);
                    var line = FormatSerialFrameRecord(direction, data, timestamp);
                    File.AppendAllText(targetPath, line + Environment.NewLine, Encoding.UTF8);
                    return targetPath;
                }
                catch (Exception ex)
                {
                    AppLogger.Error($"LogFileService.AppendSerialFrameRecordWithRotationSync: Failed to append serial frame record", ex);
                    return filePath;
                }
            }
        }

        /// <summary>
        /// 初始化协议帧日志文件路径（后台写入队列使用）
        /// </summary>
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

        /// <summary>获取默认日志文件路径</summary>
        public string GetDefaultLogFilePath()
        {
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var fileName = $"serial_log_{timestamp}.txt";
            return Path.Combine(_logDirectory, fileName);
        }

        /// <summary>获取默认协议帧日志文件路径</summary>
        public string GetDefaultSerialFrameLogFilePath()
        {
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var fileName = $"serial_frame_{timestamp}.txt";
            return Path.Combine(_logDirectory, fileName);
        }

        /// <summary>
        /// 如果日志文件超过最大大小则自动切换新文件
        /// </summary>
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
                AppLogger.Error($"LogFileService.RotateSerialFrameLogIfNeeded: Failed to rotate serial frame log", ex);
                return filePath;
            }
        }

        /// <summary>格式化Trace记录</summary>
        private string FormatTraceRecord(TraceEntry record)
        {
            var timestamp = record.TimeStamp;
            var direction = record.Direction;
            var frameId = record.FrameId;
            var dataLength = record.Length;
            var dataHex = record.Data;
            var decodedInfo = record.FrameName; // 使用帧名称作为解码信息

            return $"{timestamp}|{direction}|{frameId}|{dataLength}|{dataHex}|{decodedInfo}";
        }

        /// <summary>格式化数据记录</summary>
        private string FormatDataRecord(string direction, byte[] data, DateTime timestamp)
        {
            var timeStr = timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff");
            var dataHex = BitConverter.ToString(data).Replace("-", " ");
            return $"{timeStr}|{direction}|{data.Length}|{dataHex}";
        }

        /// <summary>
        /// 格式化协议帧记录（按用户要求格式）
        /// 例：2026-01-05 17:07:48.274 - RX 55 AA ...
        /// </summary>
        private string FormatSerialFrameRecord(string direction, byte[] data, DateTime timestamp)
        {
            var timeStr = timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff");
            var dir = direction.ToUpperInvariant();
            var dataHex = BitConverter.ToString(data).Replace("-", " ");
            return $"{timeStr} - {dir} {dataHex}";
        }

        /// <summary>
        /// 后台写入队列：按时间戳排序写入日志
        /// </summary>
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

                    // 小延迟聚合，尽量收敛同一时刻的多线程写入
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
                    AppLogger.Error("LogFileService.ProcessSerialFrameLogQueueAsync: Failed to process queue", ex);
                }
            }
        }

        private void WriteSerialFrameRecord(SerialFrameLogItem item)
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
                AppLogger.Error("LogFileService.WriteSerialFrameRecord: Failed to write serial frame log", ex);
            }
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