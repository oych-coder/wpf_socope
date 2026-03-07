using serial_scope_wpf.Helpers;
using serial_scope_wpf.Models;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// P1：基于 MemoryMappedFile + 高效内存索引 的 Trace 存储引擎
    ///
    /// 核心原理：
    /// ┌─────────────────────────────────────────────────────────────────┐
    /// │  日志文件（磁盘，可达 GB 级）                                     │
    /// │  格式：文本行，每行一帧（兼容 SerialLogParser）                    │
    /// │  MMF：OS 按需加载物理页（4KB/页），访问哪段才读哪段                │
    /// ├─────────────────────────────────────────────────────────────────┤
    /// │  内存索引 List{FrameIndexEntry}（常驻内存，~24B/帧）              │
    /// │  100 万帧 ≈ 24MB，支持 O(log N) 时间二分 + 快速帧ID过滤          │
    /// ├─────────────────────────────────────────────────────────────────┤
    /// │  LRU 页缓存（限 50MB）                                           │
    /// │  缓存已解析的 TraceRecord 列表，避免重复 MMF 读取和文本解析        │
    /// └─────────────────────────────────────────────────────────────────┘
    ///
    /// 使用场景：
    /// A. 实时串口写入：TraceFrameWriter 负责写文件+建索引，本类只负责读
    /// B. 打开回放文件：调用 OpenFileAsync 异步建索引，支持进度回调
    ///
    /// 线程安全：所有公共方法线程安全（读多写少，用 ReaderWriterLockSlim）
    /// </summary>
    public sealed class MmfTraceStore : IDisposable
    {
        // ── 配置 ──
        private const int PageSize = 200;               // 每页显示条数 (与 TraceViewModel 同步)
        private const int CacheMaxPages = 50;             // LRU 缓存最大页数（50页×1000条≈50MB估算）
        private const int IndexBuildBatchSize = 5000;     // 异步建索引每批处理行数（进度粒度）

        // ── MMF 相关 ──
        private MemoryMappedFile? _mmf;
        private string _mmfFilePath = string.Empty;
        private long _mmfFileLength;

        // ── 索引（仅由 TraceFrameWriter 或 BuildIndexAsync 写入） ──
        // 直接引用 TraceFrameWriter 的索引，避免数据冗余
        private TraceFrameWriter? _writer;            // 实时串口模式：Writer 拥有索引
        private List<FrameIndexEntry>? _ownedIndex;   // 回放文件模式：本类自建索引
        private readonly System.Threading.ReaderWriterLockSlim _ownedIndexLock =
            new System.Threading.ReaderWriterLockSlim();

        // ── LRU 页缓存 ──
        // key = 页起始全局索引（如 0, 1000, 2000）
        private readonly Dictionary<int, CachedPage> _pageCache = new();
        private readonly LinkedList<int> _pageLruOrder = new();
        private readonly object _cacheLock = new();

        // ── 状态 ──
        private bool _disposed;
        private long _totalCount;  // 总帧数（与索引长度同步）

        /// <summary>总帧数</summary>
        public long TotalCount => Interlocked.Read(ref _totalCount);

        /// <summary>是否正在异步建索引（回放模式）</summary>
        public bool IsIndexBuilding { get; private set; }

        /// <summary>索引构建进度（0.0 ~ 1.0）</summary>
        public double IndexBuildProgress { get; private set; }

        /// <summary>当前 LRU 页缓存中的页数（用于内存诊断）</summary>
        public int PageCacheCount => _pageCache.Count;

        // ── 页缓存项 ──
        private sealed class CachedPage
        {
            public List<TraceRecord> Records { get; }
            public int PageStartIndex { get; }

            public CachedPage(int startIndex, List<TraceRecord> records)
            {
                PageStartIndex = startIndex;
                Records = records;
            }
        }

        public MmfTraceStore() { }

        // ══════════════════════════════════════════════════════
        //  模式 A：实时串口模式（与 TraceFrameWriter 联动）
        // ══════════════════════════════════════════════════════

        /// <summary>
        /// 绑定 TraceFrameWriter（实时串口模式）
        /// Writer 负责写文件和维护索引，本类只负责读
        /// </summary>
        public void AttachWriter(TraceFrameWriter writer)
        {
            _writer = writer;
            _ownedIndex = null;
        }

        /// <summary>
        /// 实时模式下，Writer 打开了文件后通知 MmfStore 同步打开 MMF（只读）
        /// 由 TraceViewModel.SetLogFilePath 调用，在 Writer.SetFilePath 之后执行
        /// </summary>
        public void OpenMmfForLiveFile(string filePath)
        {
            // 关闭旧 MMF（文件切换）
            CloseMmf();
            ClearCache();

            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;

            try
            {
                _mmfFilePath = filePath;
                _mmfFileLength = new FileInfo(filePath).Length;

                // 以共享读写方式打开（Writer 还在追加写）
                _mmf = MemoryMappedFile.CreateFromFile(
                    new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite),
                    null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: false);

                DebugLog.WriteLine($"[MmfTraceStore] 实时模式打开 MMF: {filePath}");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"[MmfTraceStore] OpenMmfForLiveFile 失败: {ex.Message}");
                _mmf = null;
            }
        }

        /// <summary>
        /// 实时模式下，Writer 写入新数据后刷新 MMF 的可见文件大小
        /// （FileStream 模式下 MMF 能自动感知文件增长；此方法供需要重开 MMF 时调用）
        /// </summary>
        public void RefreshMmfFileLength()
        {
            if (_mmf == null || string.IsNullOrEmpty(_mmfFilePath)) return;
            try
            {
                var fi = new FileInfo(_mmfFilePath);
                if (fi.Exists) _mmfFileLength = fi.Length;
            }
            catch { /* 忽略 */ }
        }

        // ══════════════════════════════════════════════════════
        //  模式 B：回放文件模式（异步建索引）
        // ══════════════════════════════════════════════════════

        /// <summary>
        /// 打开回放文件并异步建索引
        /// </summary>
        /// <param name="filePath">日志文件路径</param>
        /// <param name="progressCallback">进度回调（0.0~1.0），可为 null</param>
        /// <param name="ct">取消令牌</param>
        public async Task OpenFileAsync(
            string filePath,
            Action<double>? progressCallback = null,
            CancellationToken ct = default)
        {
            // 关闭旧 MMF
            CloseMmf();
            ClearCache();

            _mmfFilePath = filePath;
            _ownedIndex = new List<FrameIndexEntry>(100_000);
            _writer = null;
            Interlocked.Exchange(ref _totalCount, 0);
            IsIndexBuilding = true;
            IndexBuildProgress = 0.0;

            try
            {
                var fileInfo = new FileInfo(filePath);
                if (!fileInfo.Exists)
                {
                    DebugLog.WriteLine($"[MmfTraceStore] 文件不存在: {filePath}");
                    return;
                }

                _mmfFileLength = fileInfo.Length;

                // 打开 MMF（只读，共享读）
                _mmf = MemoryMappedFile.CreateFromFile(
                    filePath,
                    FileMode.Open,
                    null,                        // mapName = null（匿名映射）
                    0,                           // capacity = 0 → 使用文件实际大小
                    MemoryMappedFileAccess.Read);

                DebugLog.WriteLine($"[MmfTraceStore] 打开 MMF: {filePath}, 大小={_mmfFileLength / 1024.0 / 1024.0:F1}MB");

                // 后台建索引（逐行扫描，记录每行偏移）
                await Task.Run(() => BuildIndexFromFile(filePath, progressCallback, ct), ct)
                          .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                DebugLog.WriteLine("[MmfTraceStore] 建索引被取消");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"[MmfTraceStore] OpenFileAsync 失败: {ex.Message}");
            }
            finally
            {
                IsIndexBuilding = false;
                IndexBuildProgress = 1.0;
            }
        }

        /// <summary>
        /// 后台扫描文件，逐行记录偏移和时间，构建内存索引
        /// </summary>
        private void BuildIndexFromFile(
            string filePath,
            Action<double>? progressCallback,
            CancellationToken ct)
        {
            var newIndex = new List<FrameIndexEntry>(100_000);
            long fileSize = new FileInfo(filePath).Length;
            long bytesRead = 0;
            int batchCount = 0;

            // 时间戳正则（与 SerialLogParser 兼容）
            var tsRegex = new System.Text.RegularExpressions.Regex(
                @"^(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}) - (TX|RX) (.+)$",
                System.Text.RegularExpressions.RegexOptions.Compiled);

            // 记录第一帧的绝对时间，用于计算相对时间
            DateTime? baseTime = null;

            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536);
            long lineStart = 0;

            // 逐行读取（不把整个文件加载到内存）
            using var sr = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true,
                bufferSize: 65536, leaveOpen: true);

            while (true)
            {
                ct.ThrowIfCancellationRequested();

                long currentLineStart = lineStart;
                string? line = sr.ReadLine();
                if (line == null) break;

                // 更新字节偏移（StreamReader 内部有缓冲，此处用近似值）
                bytesRead += Encoding.UTF8.GetByteCount(line) + 1; // +1 for \n
                lineStart = bytesRead;

                // 尝试解析行
                var match = tsRegex.Match(line);
                if (!match.Success) continue;

                if (!DateTime.TryParse(match.Groups[1].Value, out var ts)) continue;

                if (baseTime == null) baseTime = ts;
                double relSeconds = (ts - baseTime.Value).TotalSeconds;

                string dir = match.Groups[2].Value;
                string hexPart = match.Groups[3].Value;

                // 从 hex 部分提取帧ID（第3个字节，即 data[2]，通常是 cmd/frameId）
                // 格式：55 AA 03 ...，第3个字节是 FrameId
                string frameId = ExtractFrameId(hexPart);

                var entry = new FrameIndexEntry
                {
                    FileOffset = currentLineStart,
                    TimeSeconds = relSeconds,
                    FrameIdHash = FrameIndexEntry.HashFrameId(frameId),
                    Direction = (byte)(dir == "TX" ? 1 : 0),
                    RecordLength = (byte)Math.Min(255, Encoding.UTF8.GetByteCount(line) + 1)
                };
                newIndex.Add(entry);

                batchCount++;
                if (batchCount % IndexBuildBatchSize == 0)
                {
                    // 批量提交到 _ownedIndex（持写锁，快速追加）
                    _ownedIndexLock.EnterWriteLock();
                    try
                    {
                        _ownedIndex!.AddRange(newIndex);
                        Interlocked.Add(ref _totalCount, newIndex.Count);
                    }
                    finally { _ownedIndexLock.ExitWriteLock(); }

                    newIndex.Clear();
                    double progress = fileSize > 0 ? Math.Min(1.0, (double)bytesRead / fileSize) : 0;
                    IndexBuildProgress = progress;
                    progressCallback?.Invoke(progress);
                }
            }

            // 提交最后一批
            if (newIndex.Count > 0)
            {
                _ownedIndexLock.EnterWriteLock();
                try
                {
                    _ownedIndex!.AddRange(newIndex);
                    Interlocked.Add(ref _totalCount, newIndex.Count);
                }
                finally { _ownedIndexLock.ExitWriteLock(); }
            }

            IndexBuildProgress = 1.0;
            progressCallback?.Invoke(1.0);
            DebugLog.WriteLine($"[MmfTraceStore] 索引构建完成，共 {TotalCount} 帧");
        }

        // ══════════════════════════════════════════════════════
        //  读取接口（供 TraceViewModel 分页调用）
        // ══════════════════════════════════════════════════════

        /// <summary>
        /// 获取全局总帧数（含过滤前）
        /// </summary>
        public long GetTotalCount() => TotalCount;

        /// <summary>
        /// 分页获取指定范围的 TraceRecord（全量，无过滤）
        /// 优先从 LRU 页缓存命中；缓存未命中时从 MMF 读取
        /// </summary>
        public List<TraceRecord> GetRange(int startIndex, int count)
        {
            if (count <= 0) return new List<TraceRecord>();

            long total = TotalCount;
            if (startIndex < 0 || startIndex >= total)
                return new List<TraceRecord>();

            int actualCount = (int)Math.Min(count, total - startIndex);

            // 计算涉及哪些页
            int firstPage = startIndex / PageSize;
            int lastPage = (startIndex + actualCount - 1) / PageSize;
            var result = new List<TraceRecord>(actualCount);

            for (int pageIdx = firstPage; pageIdx <= lastPage; pageIdx++)
            {
                int pageStart = pageIdx * PageSize;
                var page = GetOrLoadPage(pageIdx);
                if (page == null) continue;

                // 计算需要从这一页取的范围
                int takeFrom = Math.Max(startIndex, pageStart) - pageStart;
                int takeTo = Math.Min(startIndex + actualCount, pageStart + PageSize) - pageStart;

                for (int i = takeFrom; i < takeTo && i < page.Count; i++)
                {
                    result.Add(page[i]);
                }
            }

            return result;
        }

        /// <summary>
        /// 按帧ID过滤后分页获取（全量扫描索引，O(N_index)）
        /// 对大文件不推荐频繁调用；建议先用 GetFilteredCount 判断是否值得过滤
        /// </summary>
        public List<TraceRecord> GetFilteredRange(
            HashSet<string> frameIdFilter,
            int filteredStartIndex,
            int count)
        {
            if (frameIdFilter == null || frameIdFilter.Count == 0)
                return GetRange(filteredStartIndex, count);

            var result = new List<TraceRecord>(count);
            var hashes = BuildFilterHashes(frameIdFilter);

            // 遍历索引快速预过滤（仅比较 hash，绝大多数可以跳过）
            int matched = 0;
            int indexCount = GetCurrentIndexCount();

            for (int i = 0; i < indexCount && result.Count < count; i++)
            {
                var entry = GetIndexEntry(i);

                // Hash 预过滤（快速排除不匹配的帧）
                if (!hashes.Contains(entry.FrameIdHash)) continue;

                // Hash 碰撞时需要精确匹配：加载该帧的 TraceRecord 后再对比
                if (matched < filteredStartIndex)
                {
                    // 还没到目标起始位置，继续数
                    // 注意：Hash 碰撞率约 1/65536，精确比对只在需要的时候做
                    var rec = LoadSingleRecord(i);
                    if (!rec.HasValue) continue;
                    if (!IsFrameIdMatch(rec.Value.FrameId, frameIdFilter)) continue;
                    matched++;
                }
                else
                {
                    var rec = LoadSingleRecord(i);
                    if (!rec.HasValue) continue;
                    if (!IsFrameIdMatch(rec.Value.FrameId, frameIdFilter)) continue;
                    matched++;
                    result.Add(rec.Value);
                }
            }

            return result;
        }

        /// <summary>
        /// 获取过滤后的总帧数（使用 Hash 预过滤加速，O(N_index/65536*filter_size)）
        /// </summary>
        public long GetFilteredCount(HashSet<string>? frameIdFilter)
        {
            if (frameIdFilter == null || frameIdFilter.Count == 0)
                return TotalCount;

            var hashes = BuildFilterHashes(frameIdFilter);
            long count = 0;
            int indexCount = GetCurrentIndexCount();

            for (int i = 0; i < indexCount; i++)
            {
                var entry = GetIndexEntry(i);
                if (hashes.Contains(entry.FrameIdHash))
                {
                    // 有碰撞可能，但对于计数来说精确度要求不高（可接受极低误差）
                    // 如需精确，在此处加载记录做字符串比较（性能代价较大）
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// 按时间跳转（二分查找索引，O(log N)）
        /// 返回最接近目标时间的页索引（供 TraceViewModel 显示对应页）
        /// </summary>
        public int GetPageIndexByTime(double timeSeconds)
        {
            int indexCount = GetCurrentIndexCount();
            if (indexCount == 0) return 0;

            // 在索引中二分查找
            int lo = 0, hi = indexCount - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                var entry = GetIndexEntry(mid);
                if (entry.TimeSeconds < timeSeconds)
                    lo = mid + 1;
                else
                    hi = mid;
            }

            return lo / PageSize;
        }

        /// <summary>
        /// 清空所有缓存和索引（不删除文件）
        /// </summary>
        public void Clear()
        {
            CloseMmf();
            ClearCache();

            _ownedIndexLock.EnterWriteLock();
            try { _ownedIndex?.Clear(); }
            finally { _ownedIndexLock.ExitWriteLock(); }

            Interlocked.Exchange(ref _totalCount, 0);
            _writer = null;
        }

        // ══════════════════════════════════════════════════════
        //  内部：页缓存管理
        // ══════════════════════════════════════════════════════

        /// <summary>
        /// 获取或加载指定页（LRU 缓存）
        /// </summary>
        private List<TraceRecord>? GetOrLoadPage(int pageIdx)
        {
            int pageStart = pageIdx * PageSize;

            lock (_cacheLock)
            {
                // 缓存命中
                if (_pageCache.TryGetValue(pageStart, out var cached))
                {
                    // 更新 LRU 顺序
                    _pageLruOrder.Remove(pageStart);
                    _pageLruOrder.AddLast(pageStart);
                    return cached.Records;
                }
            }

            // 缓存未命中：从 MMF 加载（在锁外执行，避免长时间持锁）
            var records = LoadPageFromMmf(pageIdx);
            if (records == null) return null;

            lock (_cacheLock)
            {
                // 双重检查（另一个线程可能已经加载了同一页）
                if (_pageCache.TryGetValue(pageStart, out var existing))
                    return existing.Records;

                _pageCache[pageStart] = new CachedPage(pageStart, records);
                _pageLruOrder.AddLast(pageStart);

                // LRU 淘汰（超过最大缓存页数时）
                while (_pageCache.Count > CacheMaxPages && _pageLruOrder.Count > 0)
                {
                    int oldest = _pageLruOrder.First!.Value;
                    _pageLruOrder.RemoveFirst();
                    _pageCache.Remove(oldest);
                }
            }

            return records;
        }

        /// <summary>
        /// 从 MMF 读取一页数据（核心：MMF 按需加载物理页，不把整个文件读到内存）
        /// </summary>
        private List<TraceRecord>? LoadPageFromMmf(int pageIdx)
        {
            if (_mmf == null) return null;

            int indexCount = GetCurrentIndexCount();
            int pageStart = pageIdx * PageSize;
            if (pageStart >= indexCount) return null;

            int pageEnd = Math.Min(pageStart + PageSize, indexCount);
            var result = new List<TraceRecord>(pageEnd - pageStart);

            // 获取本页第一帧和最后一帧的文件偏移范围
            var firstEntry = GetIndexEntry(pageStart);
            var lastEntry = GetIndexEntry(pageEnd - 1);

            long rangeStart = firstEntry.FileOffset;
            // 多读一些，确保最后一帧完整（最大行长估算 512 字节）
            long rangeEnd = Math.Min(_mmfFileLength,
                lastEntry.FileOffset + lastEntry.RecordLength + 512);
            long rangeLength = rangeEnd - rangeStart;

            if (rangeLength <= 0 || rangeStart >= _mmfFileLength) return result;

            try
            {
                // 只 Map 这一段范围（OS 只加载涉及的物理页）
                using var accessor = _mmf.CreateViewStream(
                    rangeStart,
                    Math.Min(rangeLength, _mmfFileLength - rangeStart),
                    MemoryMappedFileAccess.Read);

                using var sr = new StreamReader(accessor, Encoding.UTF8, leaveOpen: false);

                // 对每个索引条目，定位到对应行并解析
                // 由于 accessor 是基于 rangeStart 的相对偏移，需要减去 rangeStart
                for (int i = pageStart; i < pageEnd; i++)
                {
                    var entry = GetIndexEntry(i);
                    long relOffset = entry.FileOffset - rangeStart;

                    // 重定位流（StreamReader 封装了 ViewStream，Seek 需要用底层 stream）
                    accessor.Seek(relOffset, SeekOrigin.Begin);
                    sr.DiscardBufferedData(); // 清除 StreamReader 内部缓冲

                    string? line = sr.ReadLine();
                    if (line == null) continue;

                    var record = ParseLineToRecord(line, i, entry.TimeSeconds);
                    if (record.HasValue)
                        result.Add(record.Value);
                }
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"[MmfTraceStore] LoadPageFromMmf 失败 page={pageIdx}: {ex.Message}");
            }

            return result;
        }

        /// <summary>
        /// 加载单条记录（用于过滤精确比对）
        /// </summary>
        private TraceRecord? LoadSingleRecord(int globalIndex)
        {
            if (_mmf == null) return null;

            var entry = GetIndexEntry(globalIndex);
            if (entry.FileOffset < 0 || entry.FileOffset >= _mmfFileLength) return null;

            try
            {
                long len = Math.Min(entry.RecordLength + 256, _mmfFileLength - entry.FileOffset);
                using var accessor = _mmf.CreateViewStream(
                    entry.FileOffset, len, MemoryMappedFileAccess.Read);
                using var sr = new StreamReader(accessor, Encoding.UTF8);
                string? line = sr.ReadLine();
                if (line == null) return null;
                return ParseLineToRecord(line, globalIndex, entry.TimeSeconds);
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"[MmfTraceStore] LoadSingleRecord 失败 idx={globalIndex}: {ex.Message}");
                return null;
            }
        }

        // ══════════════════════════════════════════════════════
        //  内部：文本行解析（与 SerialLogParser 格式兼容）
        // ══════════════════════════════════════════════════════

        // 预编译正则（避免重复 new）
        private static readonly System.Text.RegularExpressions.Regex _lineRegex =
            new System.Text.RegularExpressions.Regex(
                @"^(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}) - (TX|RX) (.+)$",
                System.Text.RegularExpressions.RegexOptions.Compiled);

        private static TraceRecord? ParseLineToRecord(string line, int index, double timeSeconds)
        {
            var match = _lineRegex.Match(line);
            if (!match.Success) return null;

            string tsStr = match.Groups[1].Value;
            string dir = match.Groups[2].Value;
            string hexPart = match.Groups[3].Value.Trim();

            // 解析原始字节
            byte[]? rawData = ParseHexBytes(hexPart);

            // 提取 FrameId（协议格式：55 AA cmd ...，第3字节是 cmd）
            string frameId = ExtractFrameId(hexPart);

            return new TraceRecord
            {
                Index = index,
                TimeSeconds = timeSeconds,
                TimeStamp = tsStr,
                FrameId = frameId,
                Direction = dir,
                Length = rawData != null ? rawData.Length.ToString() : "0",
                Data = hexPart,
                RawData = rawData
            };
        }

        private static string ExtractFrameId(string hexPart)
        {
            var parts = hexPart.Split(' ');
            // 协议格式 55 AA {cmd} ...，取 parts[2] 作为 FrameId
            if (parts.Length >= 3)
                return $"0x{parts[2]}";
            if (parts.Length >= 1)
                return $"0x{parts[0]}";
            return "0x00";
        }

        private static byte[]? ParseHexBytes(string hexPart)
        {
            try
            {
                var parts = hexPart.Split(' ');
                var bytes = new byte[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                {
                    if (!byte.TryParse(parts[i],
                        System.Globalization.NumberStyles.HexNumber, null, out bytes[i]))
                        return null;
                }
                return bytes;
            }
            catch { return null; }
        }

        // ══════════════════════════════════════════════════════
        //  内部：索引访问（统一入口，支持两种模式）
        // ══════════════════════════════════════════════════════

        private int GetCurrentIndexCount()
        {
            if (_writer != null)
                return _writer.GetIndexCountFast(); // 实时模式：Writer 的索引

            _ownedIndexLock.EnterReadLock();
            try { return _ownedIndex?.Count ?? 0; }
            finally { _ownedIndexLock.ExitReadLock(); }
        }

        private FrameIndexEntry GetIndexEntry(int i)
        {
            if (_writer != null)
            {
                // 实时模式：从 Writer 获取
                var entries = _writer.GetIndexRange(i, 1);
                return entries.Count > 0 ? entries[0] : default;
            }

            _ownedIndexLock.EnterReadLock();
            try
            {
                if (_ownedIndex == null || i >= _ownedIndex.Count) return default;
                return _ownedIndex[i];
            }
            finally { _ownedIndexLock.ExitReadLock(); }
        }

        private static HashSet<ushort> BuildFilterHashes(HashSet<string> frameIdFilter)
        {
            var hashes = new HashSet<ushort>(frameIdFilter.Count);
            foreach (var id in frameIdFilter)
                hashes.Add(FrameIndexEntry.HashFrameId(id));
            return hashes;
        }

        private static bool IsFrameIdMatch(string frameId, HashSet<string> filterSet)
        {
            var norm = NormalizeFrameId(frameId);
            return filterSet.Contains(norm);
        }

        private static string NormalizeFrameId(string frameId)
        {
            var id = frameId.Trim().ToLowerInvariant();
            return id.StartsWith("0x") ? id.Substring(2) : id;
        }

        private void ClearCache()
        {
            lock (_cacheLock)
            {
                _pageCache.Clear();
                _pageLruOrder.Clear();
            }
        }

        private void CloseMmf()
        {
            _mmf?.Dispose();
            _mmf = null;
            _mmfFilePath = string.Empty;
            _mmfFileLength = 0;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CloseMmf();
            ClearCache();
            _ownedIndexLock.Dispose();
        }
    }
}
