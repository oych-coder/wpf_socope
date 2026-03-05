using serial_scope_wpf.Helpers;
using serial_scope_wpf.Models;
using System.Collections.Concurrent;
using System.IO;
using System.Text;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// P0：极简串口帧异步写入器
    ///
    /// 设计原则：
    /// - 串口/回放线程只做一件事：把 TraceRecord 扔进 BlockingCollection（非阻塞）
    /// - 后台单线程负责批量 BufferedStream 写文件（每批最大 200 条或 20ms 超时）
    /// - 写入的同时维护内存索引 List{FrameIndexEntry}（仅追加，无锁读）
    /// - 文件格式：纯文本行（兼容现有 SerialLogParser），每行固定格式：
    ///     {timestamp} - {direction} {hex bytes}\n
    ///   这样回放服务不需要修改即可直接读取。
    ///
    /// 性能目标：
    /// - 串口线程 Enqueue 耗时 < 1μs（仅 BlockingCollection.Add）
    /// - 后台写入吞吐：> 50000 帧/秒（SSD）
    /// - 内存索引构建：与写入同步，零额外延迟
    /// </summary>
    public sealed class TraceFrameWriter : IDisposable
    {
        // ── 配置常量 ──
        private const int QueueCapacity = 100_000;        // 队列最大积压（防OOM）
        private const int MaxBatchSize = 200;              // 每批最多写入帧数
        private const int FlushIntervalMs = 20;            // 批量写入间隔（毫秒）
        private const int WriteBufferBytes = 256 * 1024;   // 256KB 写缓冲区

        // ── 写入队列（生产者：UI/串口线程；消费者：后台写入线程） ──
        private readonly BlockingCollection<TraceRecord> _queue =
            new BlockingCollection<TraceRecord>(QueueCapacity);

        // ── 内存索引（仅后台线程追加，UI线程只读） ──
        // 用 ReaderWriterLockSlim 保护，写锁只在批量追加时短暂持有
        private readonly List<FrameIndexEntry> _index = new List<FrameIndexEntry>(1_000_000);
        private readonly System.Threading.ReaderWriterLockSlim _indexLock =
            new System.Threading.ReaderWriterLockSlim();

        // ── 文件状态 ──
        private string _filePath = string.Empty;
        private FileStream? _fileStream;
        private BufferedStream? _bufferedStream;
        private StreamWriter? _writer;
        private long _currentFileOffset;    // 当前写入位置（字节）
        private long _totalFramesWritten;   // 已写入帧数

        // ── 后台任务 ──
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly Task _writeTask;

        // ── 统计（供诊断用）──
        public long TotalFramesWritten => Interlocked.Read(ref _totalFramesWritten);
        public int QueueDepth => _queue.Count;
        public int IndexCount
        {
            get
            {
                _indexLock.EnterReadLock();
                try { return _index.Count; }
                finally { _indexLock.ExitReadLock(); }
            }
        }

        public TraceFrameWriter()
        {
            _writeTask = Task.Run(WriteLoopAsync);
        }

        /// <summary>
        /// 设置当前写入文件路径（连接时调用，会关闭旧文件并打开新文件）
        /// </summary>
        public void SetFilePath(string filePath)
        {
            // 通过队列发送一个特殊的"切换文件"信号
            // 用 null Record 表示文件切换命令（Direction="\x01" 作为哨兵）
            var sentinel = new TraceRecord { Direction = "\x01", Data = filePath };
            _queue.Add(sentinel);
        }

        /// <summary>
        /// P0 核心方法：串口线程调用，极简入队（< 1μs）
        /// </summary>
        public void Enqueue(TraceRecord record)
        {
            // 队列满时直接丢弃（不阻塞串口线程），并记录丢帧日志
            if (!_queue.TryAdd(record))
            {
                DebugLog.WriteLine("[TraceFrameWriter] 队列已满，丢弃帧（考虑降低写入速率或增大队列）");
            }
        }

        /// <summary>
        /// 获取内存索引的快照范围（供 MmfTraceStore 查询使用）
        /// startIdx 到 endIdx（含）的索引项，线程安全读
        /// </summary>
        public List<FrameIndexEntry> GetIndexRange(int startIdx, int count)
        {
            _indexLock.EnterReadLock();
            try
            {
                int available = Math.Min(count, _index.Count - startIdx);
                if (startIdx < 0 || available <= 0) return new List<FrameIndexEntry>();
                return _index.GetRange(startIdx, available);
            }
            finally
            {
                _indexLock.ExitReadLock();
            }
        }

        /// <summary>
        /// 按时间二分查找最接近的索引位置（返回全局索引号）
        /// 线程安全，使用读锁
        /// </summary>
        public int BinarySearchByTime(double timeSeconds)
        {
            _indexLock.EnterReadLock();
            try
            {
                if (_index.Count == 0) return 0;
                int lo = 0, hi = _index.Count - 1;
                while (lo < hi)
                {
                    int mid = (lo + hi) / 2;
                    if (_index[mid].TimeSeconds < timeSeconds)
                        lo = mid + 1;
                    else
                        hi = mid;
                }
                return lo;
            }
            finally
            {
                _indexLock.ExitReadLock();
            }
        }

        /// <summary>
        /// 获取当前索引总数（无锁读，近似值）
        /// </summary>
        public int GetIndexCountFast() => _index.Count; // List.Count 是原子读（.NET 保证）

        /// <summary>
        /// 获取指定全局索引的文件偏移（用于 MMF 定位）
        /// </summary>
        public long GetFileOffset(int globalIndex)
        {
            _indexLock.EnterReadLock();
            try
            {
                if (globalIndex < 0 || globalIndex >= _index.Count) return -1;
                return _index[globalIndex].FileOffset;
            }
            finally
            {
                _indexLock.ExitReadLock();
            }
        }

        /// <summary>
        /// 清空队列和索引（清空 Trace 时调用）
        /// </summary>
        public void Clear()
        {
            // 排空队列（丢弃所有待写入帧）
            while (_queue.TryTake(out _)) { }

            // 清空索引
            _indexLock.EnterWriteLock();
            try { _index.Clear(); }
            finally { _indexLock.ExitWriteLock(); }

            _currentFileOffset = 0;
            Interlocked.Exchange(ref _totalFramesWritten, 0);
        }

        // ── 后台写入循环 ──

        private async Task WriteLoopAsync()
        {
            var batch = new List<TraceRecord>(MaxBatchSize);
            var token = _cts.Token;

            while (!token.IsCancellationRequested)
            {
                try
                {
                    // 等待第一条（最多 FlushIntervalMs 毫秒超时）
                    if (_queue.TryTake(out var first, FlushIntervalMs, token))
                    {
                        batch.Add(first);

                        // 非阻塞地继续取，凑满一批
                        while (batch.Count < MaxBatchSize && _queue.TryTake(out var next))
                        {
                            batch.Add(next);
                        }

                        // 处理批次
                        await ProcessBatchAsync(batch).ConfigureAwait(false);
                        batch.Clear();
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    DebugLog.WriteLine($"[TraceFrameWriter] WriteLoopAsync 异常: {ex.Message}");
                }
            }

            // 关闭前刷写剩余数据
            try
            {
                while (_queue.TryTake(out var remaining))
                    batch.Add(remaining);
                if (batch.Count > 0)
                    await ProcessBatchAsync(batch).ConfigureAwait(false);
                FlushAndClose();
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"[TraceFrameWriter] 关闭时刷写失败: {ex.Message}");
            }
        }

        private async Task ProcessBatchAsync(List<TraceRecord> batch)
        {
            // 检查是否有文件切换命令（哨兵记录）
            for (int i = 0; i < batch.Count; i++)
            {
                if (batch[i].Direction == "\x01")
                {
                    // 先处理切换命令之前的普通记录
                    if (i > 0)
                    {
                        var before = batch.GetRange(0, i);
                        WriteBatch(before);
                    }

                    // 执行文件切换
                    await SwitchFileAsync(batch[i].Data).ConfigureAwait(false);

                    // 处理切换命令之后的普通记录
                    if (i + 1 < batch.Count)
                    {
                        var after = batch.GetRange(i + 1, batch.Count - i - 1);
                        WriteBatch(after);
                    }
                    return;
                }
            }

            // 普通批次直接写入
            WriteBatch(batch);
        }

        private void WriteBatch(List<TraceRecord> batch)
        {
            if (batch.Count == 0) return;
            if (_writer == null) return; // 文件未打开，静默丢弃

            var newEntries = new List<FrameIndexEntry>(batch.Count);

            foreach (var record in batch)
            {
                try
                {
                    // 记录写入前的文件偏移（作为索引）
                    long offset = _currentFileOffset;

                    // 格式：{timestamp} - {direction} {hex bytes}\n
                    // 与 SerialLogParser 兼容，回放服务无需修改
                    var line = FormatRecord(record);
                    _writer.WriteLine(line);

                    // 更新文件偏移（UTF-8，每字符 1 字节用于 ASCII 范围）
                    _currentFileOffset += Encoding.UTF8.GetByteCount(line) + 1; // +1 for \n

                    // 构建索引项
                    var entry = new FrameIndexEntry
                    {
                        FileOffset = offset,
                        TimeSeconds = record.TimeSeconds,
                        FrameIdHash = FrameIndexEntry.HashFrameId(record.FrameId),
                        Direction = (byte)(string.Equals(record.Direction, "TX",
                            StringComparison.OrdinalIgnoreCase) ? 1 : 0),
                        RecordLength = (byte)Math.Min(255, Encoding.UTF8.GetByteCount(line) + 1)
                    };
                    newEntries.Add(entry);
                    Interlocked.Increment(ref _totalFramesWritten);
                }
                catch (Exception ex)
                {
                    DebugLog.WriteLine($"[TraceFrameWriter] WriteBatch 单帧写入失败: {ex.Message}");
                }
            }

            // 批量追加到索引（一次写锁，最小化锁持有时间）
            if (newEntries.Count > 0)
            {
                _indexLock.EnterWriteLock();
                try { _index.AddRange(newEntries); }
                finally { _indexLock.ExitWriteLock(); }
            }

            // 定期 Flush（BufferedStream 每 256KB 自动 flush，此处不需要手动调用）
        }

        private static string FormatRecord(TraceRecord record)
        {
            // 格式与 SerialFrameLogService 保持一致，兼容 SerialLogParser
            // {2024-01-01 16:17:31.568} - {RX} {AA 55 03 12 34}
            // TimeStamp 字段存的是相对时间字符串，用 DateTime.Now 补全日期头
            // 为了回放能精确还原时间，使用 TimeSeconds 还原绝对时间
            // 如果有原始 RawData，优先用 RawData 格式化；否则用 Data 字符串
            string hexStr;
            if (record.RawData != null && record.RawData.Length > 0)
                hexStr = BitConverter.ToString(record.RawData).Replace("-", " ");
            else
                hexStr = record.Data ?? string.Empty;

            // 时间戳：用 TimeStamp 字段（回放时原始时间字符串）
            // 如果为空则用当前时间（串口实时数据）
            string tsStr = !string.IsNullOrEmpty(record.TimeStamp)
                ? record.TimeStamp
                : DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");

            string dir = string.IsNullOrEmpty(record.Direction) ? "RX" : record.Direction.ToUpperInvariant();
            return $"{tsStr} - {dir} {hexStr}";
        }

        private async Task SwitchFileAsync(string newFilePath)
        {
            FlushAndClose();
            await Task.Yield(); // 让出一次，避免长时间占用

            if (string.IsNullOrWhiteSpace(newFilePath)) return;

            try
            {
                var dir = Path.GetDirectoryName(newFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                _filePath = newFilePath;
                _fileStream = new FileStream(
                    newFilePath,
                    FileMode.Append,       // 追加模式，支持断点续写
                    FileAccess.Write,
                    FileShare.Read,        // 允许回放服务同时只读
                    WriteBufferBytes,
                    FileOptions.Asynchronous | FileOptions.WriteThrough);

                _bufferedStream = new BufferedStream(_fileStream, WriteBufferBytes);
                _writer = new StreamWriter(_bufferedStream, Encoding.UTF8, leaveOpen: true);
                _writer.AutoFlush = false; // 批量写，手动 flush

                // 获取文件当前末尾偏移（支持追加写）
                _currentFileOffset = _fileStream.Length;

                DebugLog.WriteLine($"[TraceFrameWriter] 打开日志文件: {newFilePath}, 起始偏移={_currentFileOffset}");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"[TraceFrameWriter] 打开文件失败 {newFilePath}: {ex.Message}");
                _writer = null;
                _bufferedStream = null;
                _fileStream = null;
            }
        }

        private void FlushAndClose()
        {
            try
            {
                _writer?.Flush();
                _writer?.Dispose();
                _bufferedStream?.Dispose();
                _fileStream?.Dispose();
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"[TraceFrameWriter] FlushAndClose 失败: {ex.Message}");
            }
            finally
            {
                _writer = null;
                _bufferedStream = null;
                _fileStream = null;
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            _queue.CompleteAdding();

            try { _writeTask.Wait(TimeSpan.FromSeconds(3)); }
            catch { /* 忽略超时 */ }

            FlushAndClose();
            _cts.Dispose();
            _queue.Dispose();
            _indexLock.Dispose();
        }
    }
}
