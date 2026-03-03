using serial_scope_wpf.Helpers;
using serial_scope_wpf.Models;
using System.IO;
using System.Text;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// Trace 分块虚拟化存储服务
    /// 
    /// 核心思路：
    /// - 将所有 Trace 记录按固定大小 (ChunkSize) 分块
    /// - 只在内存中保留有限数量的 Chunk（MaxCachedChunks），其余溢出到磁盘
    /// - 使用 LRU 策略淘汰最久未使用的 Chunk
    /// - 支持千万级记录，内存占用可控（< 500MB）
    /// 
    /// 性能指标（目标）：
    /// - ChunkSize = 5000，MaxCachedChunks = 7 → 内存中最多 35000 条 ≈ ~10MB
    /// - 千万级记录 → 磁盘 ~2.5GB（每条 ~260B）
    /// - 读取延迟 < 50ms（SSD）
    /// </summary>
    public sealed class TraceChunkStore : IDisposable
    {
        // ── 常量 ──
        private const int ChunkSize = 5000;           // 每块记录数
        private const int MaxCachedChunks = 7;         // 内存中最多缓存块数
        private const string ChunkFilePrefix = "trace_chunk_";
        private const string ChunkFileExtension = ".bin";

        // ── 状态 ──
        private readonly string _storageDirectory;     // 磁盘存储目录
        private readonly object _lock = new();
        private readonly Dictionary<int, TraceRecord[]> _cache = new();  // chunkIndex → 数据
        private readonly LinkedList<int> _lruOrder = new();               // LRU 顺序（最近使用在尾部）
        private readonly List<int> _chunkRecordCounts = new();            // 每个 chunk 的实际记录数

        // 每个 chunk 中各帧ID的出现次数缓存（用于加速过滤计数）
        private readonly Dictionary<int, Dictionary<string, int>> _chunkFrameIdCounts = new();

        private TraceRecord[] _activeChunk;            // 当前正在写入的 Chunk
        private int _activeChunkOffset;                // 当前 Chunk 已写入的记录数
        private int _activeChunkIndex;                 // 当前 Chunk 的索引
        private long _totalCount;                      // 总记录数
        private bool _disposed;

        /// <summary>总记录数</summary>
        public long TotalCount
        {
            get { lock (_lock) return _totalCount; }
        }

        /// <summary>总块数</summary>
        public int ChunkCount
        {
            get
            {
                lock (_lock)
                {
                    return _totalCount == 0 ? 0 : _activeChunkIndex + 1;
                }
            }
        }

        /// <summary>每块大小</summary>
        public static int ChunkCapacity => ChunkSize;

        /// <summary>缓存中的块数</summary>
        public int CachedChunkCount
        {
            get { lock (_lock) return _cache.Count; }
        }

        public TraceChunkStore()
        {
            // 在临时目录创建存储目录，应用退出时清理
            _storageDirectory = Path.Combine(
                Path.GetTempPath(),
                "SerialScope",
                $"trace_chunks_{DateTime.Now:yyyyMMdd_HHmmss}_{Environment.ProcessId}");

            Directory.CreateDirectory(_storageDirectory);

            _activeChunk = new TraceRecord[ChunkSize];
            _activeChunkOffset = 0;
            _activeChunkIndex = 0;
            _totalCount = 0;

            DebugLog.WriteLine($"TraceChunkStore 初始化 | 存储目录: {_storageDirectory}");
        }

        /// <summary>
        /// 追加一条记录
        /// 当 active chunk 满时，自动归档并开始新 chunk
        /// </summary>
        public void Append(TraceRecord record)
        {
            lock (_lock)
            {
                if (_disposed) return;

                record.Index = (int)_totalCount;
                _activeChunk[_activeChunkOffset] = record;
                _activeChunkOffset++;
                _totalCount++;

                // 当前 chunk 写满
                if (_activeChunkOffset >= ChunkSize)
                {
                    ArchiveActiveChunk();
                }
            }
        }

        /// <summary>
        /// 批量追加记录
        /// </summary>
        public void AppendRange(IReadOnlyList<TraceRecord> records)
        {
            lock (_lock)
            {
                if (_disposed) return;

                foreach (var record in records)
                {
                    record.Index = (int)_totalCount;
                    _activeChunk[_activeChunkOffset] = record;
                    _activeChunkOffset++;
                    _totalCount++;

                    if (_activeChunkOffset >= ChunkSize)
                    {
                        ArchiveActiveChunk();
                    }
                }
            }
        }

        /// <summary>
        /// 获取指定范围的记录（按全局索引）
        /// 这是 UI 分页显示的核心方法
        /// </summary>
        /// <param name="startIndex">起始全局索引（含）</param>
        /// <param name="count">请求数量</param>
        /// <returns>实际返回的记录列表</returns>
        public List<TraceRecord> GetRange(int startIndex, int count)
        {
            lock (_lock)
            {
                var result = new List<TraceRecord>(count);
                if (_totalCount == 0 || startIndex < 0) return result;

                long end = Math.Min(startIndex + count, _totalCount);

                for (long i = startIndex; i < end; i++)
                {
                    int chunkIndex = (int)(i / ChunkSize);
                    int offset = (int)(i % ChunkSize);

                    var chunk = GetChunk(chunkIndex);
                    if (chunk != null && offset < GetChunkActualCount(chunkIndex))
                    {
                        result.Add(chunk[offset]);
                    }
                }

                return result;
            }
        }

        /// <summary>
        /// 按帧ID过滤并获取指定范围的记录
        /// 注意：过滤后的索引与全局索引不同，需要遍历
        /// </summary>
        public List<TraceRecord> GetFilteredRange(
            HashSet<string> frameIdFilter,
            int startIndex,
            int count)
        {
            lock (_lock)
            {
                // 如果没有过滤条件，直接返回全量分页
                if (frameIdFilter == null || frameIdFilter.Count == 0)
                {
                    return GetRange(startIndex, count);
                }

                // 有过滤条件时需要遍历找到匹配记录
                var result = new List<TraceRecord>(count);
                int matchedSoFar = 0;

                for (long i = 0; i < _totalCount; i++)
                {
                    int chunkIndex = (int)(i / ChunkSize);
                    int offset = (int)(i % ChunkSize);

                    var chunk = GetChunk(chunkIndex);
                    if (chunk == null) continue;

                    int actualCount = GetChunkActualCount(chunkIndex);
                    if (offset >= actualCount) continue;

                    var record = chunk[offset];
                    if (!IsFrameIdMatch(record.FrameId, frameIdFilter)) continue;

                    if (matchedSoFar >= startIndex)
                    {
                        result.Add(record);
                        if (result.Count >= count) break;
                    }
                    matchedSoFar++;
                }

                return result;
            }
        }

        /// <summary>
        /// 获取过滤后的总记录数（使用 chunk 级别帧ID计数缓存加速）
        /// </summary>
        public long GetFilteredCount(HashSet<string> frameIdFilter)
        {
            lock (_lock)
            {
                if (frameIdFilter == null || frameIdFilter.Count == 0)
                {
                    return _totalCount;
                }

                long count = 0;

                // 对已归档的 chunk 使用计数缓存（O(chunkCount * filterCount)）
                for (int ci = 0; ci < _activeChunkIndex; ci++)
                {
                    if (_chunkFrameIdCounts.TryGetValue(ci, out var idCounts))
                    {
                        foreach (var filterId in frameIdFilter)
                        {
                            if (idCounts.TryGetValue(filterId, out var c))
                            {
                                count += c;
                            }
                        }
                    }
                    else
                    {
                        // 缓存缺失时回退到逐条扫描
                        count += CountFilteredInChunk(ci, frameIdFilter);
                    }
                }

                // 当前正在写入的 chunk 需要逐条扫描（因为还在变化）
                count += CountFilteredInActiveChunk(frameIdFilter);

                return count;
            }
        }

        /// <summary>扫描指定 chunk 中匹配过滤条件的记录数</summary>
        private long CountFilteredInChunk(int chunkIndex, HashSet<string> frameIdFilter)
        {
            var chunk = GetChunk(chunkIndex);
            if (chunk == null) return 0;
            int actualCount = GetChunkActualCount(chunkIndex);
            long count = 0;
            for (int i = 0; i < actualCount; i++)
            {
                if (IsFrameIdMatch(chunk[i].FrameId, frameIdFilter))
                    count++;
            }
            return count;
        }

        /// <summary>扫描 active chunk 中匹配过滤条件的记录数</summary>
        private long CountFilteredInActiveChunk(HashSet<string> frameIdFilter)
        {
            long count = 0;
            for (int i = 0; i < _activeChunkOffset; i++)
            {
                if (IsFrameIdMatch(_activeChunk[i].FrameId, frameIdFilter))
                    count++;
            }
            return count;
        }

        /// <summary>
        /// 清空所有数据（重置存储）
        /// </summary>
        public void Clear()
        {
            lock (_lock)
            {
                _cache.Clear();
                _lruOrder.Clear();
                _chunkRecordCounts.Clear();
                _chunkFrameIdCounts.Clear();
                _activeChunk = new TraceRecord[ChunkSize];
                _activeChunkOffset = 0;
                _activeChunkIndex = 0;
                _totalCount = 0;

                // 清空磁盘文件
                try
                {
                    foreach (var file in Directory.GetFiles(_storageDirectory, $"{ChunkFilePrefix}*{ChunkFileExtension}"))
                    {
                        File.Delete(file);
                    }
                }
                catch (Exception ex)
                {
                    DebugLog.WriteLine($"TraceChunkStore.Clear 清理文件失败 | {ex.Message}");
                }
            }
        }

        // ── 内部方法 ──

        /// <summary>获取指定 chunk 的实际记录数</summary>
        private int GetChunkActualCount(int chunkIndex)
        {
            if (chunkIndex == _activeChunkIndex)
            {
                return _activeChunkOffset;
            }

            if (chunkIndex >= 0 && chunkIndex < _chunkRecordCounts.Count)
            {
                return _chunkRecordCounts[chunkIndex];
            }

            return 0;
        }

        /// <summary>
        /// 获取指定索引的 Chunk（带 LRU 缓存）
        /// </summary>
        private TraceRecord[]? GetChunk(int chunkIndex)
        {
            if (chunkIndex < 0 || chunkIndex > _activeChunkIndex) return null;

            // 当前正在写入的 chunk 直接返回
            if (chunkIndex == _activeChunkIndex)
            {
                TouchLru(chunkIndex);
                return _activeChunk;
            }

            // 缓存命中
            if (_cache.TryGetValue(chunkIndex, out var cached))
            {
                TouchLru(chunkIndex);
                return cached;
            }

            // 缓存未命中 → 从磁盘加载
            var loaded = LoadChunkFromDisk(chunkIndex);
            if (loaded != null)
            {
                AddToCache(chunkIndex, loaded);
            }

            return loaded;
        }

        /// <summary>将 active chunk 归档到磁盘并开始新 chunk</summary>
        private void ArchiveActiveChunk()
        {
            // 记录当前 chunk 的实际记录数
            while (_chunkRecordCounts.Count <= _activeChunkIndex)
            {
                _chunkRecordCounts.Add(0);
            }
            _chunkRecordCounts[_activeChunkIndex] = _activeChunkOffset;

            // 构建帧ID计数缓存（归档后不再变化，可以安全缓存）
            var idCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _activeChunkOffset; i++)
            {
                var fid = NormalizeFrameId(_activeChunk[i].FrameId);
                if (idCounts.TryGetValue(fid, out var c))
                    idCounts[fid] = c + 1;
                else
                    idCounts[fid] = 1;
            }
            _chunkFrameIdCounts[_activeChunkIndex] = idCounts;

            // 保存到磁盘
            SaveChunkToDisk(_activeChunkIndex, _activeChunk, _activeChunkOffset);

            // 放入缓存（最近写入的数据很可能马上被读取）
            AddToCache(_activeChunkIndex, _activeChunk);

            // 开始新 chunk
            _activeChunkIndex++;
            _activeChunk = new TraceRecord[ChunkSize];
            _activeChunkOffset = 0;
        }

        /// <summary>更新 LRU 访问顺序</summary>
        private void TouchLru(int chunkIndex)
        {
            _lruOrder.Remove(chunkIndex);
            _lruOrder.AddLast(chunkIndex);
        }

        /// <summary>添加到缓存并淘汰旧块</summary>
        private void AddToCache(int chunkIndex, TraceRecord[] data)
        {
            if (_cache.ContainsKey(chunkIndex))
            {
                TouchLru(chunkIndex);
                return;
            }

            _cache[chunkIndex] = data;
            _lruOrder.AddLast(chunkIndex);

            // 淘汰最久未使用的（但不淘汰 active chunk）
            while (_cache.Count > MaxCachedChunks && _lruOrder.Count > 0)
            {
                var oldest = _lruOrder.First!.Value;
                _lruOrder.RemoveFirst();

                // 不淘汰正在写入的 chunk
                if (oldest == _activeChunkIndex)
                {
                    _lruOrder.AddLast(oldest);
                    if (_cache.Count <= MaxCachedChunks + 1) break;
                    continue;
                }

                _cache.Remove(oldest);
            }
        }

        /// <summary>
        /// 将 Chunk 序列化到磁盘
        /// 格式：[recordCount:int32][record1][record2]...
        /// 每条记录：[timeSeconds:double][indexLen:int16][index bytes][frameIdLen:int16][frameId bytes]...
        /// </summary>
        private void SaveChunkToDisk(int chunkIndex, TraceRecord[] chunk, int count)
        {
            var path = GetChunkFilePath(chunkIndex);
            try
            {
                using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 65536);
                using var bw = new BinaryWriter(fs, Encoding.UTF8);

                bw.Write(count); // 记录数

                for (int i = 0; i < count; i++)
                {
                    var r = chunk[i];
                    bw.Write(r.Index);
                    bw.Write(r.TimeSeconds);
                    bw.Write(r.TimeStamp ?? string.Empty);
                    bw.Write(r.FrameId ?? string.Empty);
                    bw.Write(r.Direction ?? string.Empty);
                    bw.Write(r.Length ?? string.Empty);
                    bw.Write(r.Data ?? string.Empty);

                    // RawData：先写长度再写字节
                    var raw = r.RawData ?? Array.Empty<byte>();
                    bw.Write(raw.Length);
                    if (raw.Length > 0) bw.Write(raw);
                }

                DebugLog.WriteLine($"TraceChunkStore.SaveChunkToDisk | chunk={chunkIndex}, count={count}, size={fs.Length}B");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"TraceChunkStore.SaveChunkToDisk 失败 | chunk={chunkIndex} | {ex.Message}");
            }
        }

        /// <summary>从磁盘反序列化 Chunk</summary>
        private TraceRecord[]? LoadChunkFromDisk(int chunkIndex)
        {
            var path = GetChunkFilePath(chunkIndex);
            if (!File.Exists(path)) return null;

            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
                using var br = new BinaryReader(fs, Encoding.UTF8);

                int count = br.ReadInt32();
                var chunk = new TraceRecord[ChunkSize];

                for (int i = 0; i < count; i++)
                {
                    chunk[i] = new TraceRecord
                    {
                        Index = br.ReadInt32(),
                        TimeSeconds = br.ReadDouble(),
                        TimeStamp = br.ReadString(),
                        FrameId = br.ReadString(),
                        Direction = br.ReadString(),
                        Length = br.ReadString(),
                        Data = br.ReadString(),
                    };

                    int rawLen = br.ReadInt32();
                    if (rawLen > 0)
                    {
                        chunk[i].RawData = br.ReadBytes(rawLen);
                    }
                }

                DebugLog.WriteLine($"TraceChunkStore.LoadChunkFromDisk | chunk={chunkIndex}, count={count}");
                return chunk;
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"TraceChunkStore.LoadChunkFromDisk 失败 | chunk={chunkIndex} | {ex.Message}");
                return null;
            }
        }

        private string GetChunkFilePath(int chunkIndex)
        {
            return Path.Combine(_storageDirectory, $"{ChunkFilePrefix}{chunkIndex:D6}{ChunkFileExtension}");
        }

        /// <summary>帧ID匹配（与 TraceViewModel 保持一致）</summary>
        private static bool IsFrameIdMatch(string frameId, HashSet<string> filterSet)
        {
            var norm = NormalizeFrameId(frameId);
            return filterSet.Contains(norm);
        }

        /// <summary>统一帧ID格式：去除0x前缀，转小写</summary>
        private static string NormalizeFrameId(string frameId)
        {
            var id = frameId.Trim().ToLower();
            return id.StartsWith("0x") ? id.Substring(2) : id;
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;

                _cache.Clear();
                _lruOrder.Clear();

                // 清理临时文件
                try
                {
                    if (Directory.Exists(_storageDirectory))
                    {
                        Directory.Delete(_storageDirectory, true);
                        DebugLog.WriteLine($"TraceChunkStore.Dispose | 已清理存储目录: {_storageDirectory}");
                    }
                }
                catch (Exception ex)
                {
                    DebugLog.WriteLine($"TraceChunkStore.Dispose 清理失败 | {ex.Message}");
                }
            }
        }
    }
}
