using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Collections.Specialized;
using System.Collections;
using serial_scope_wpf.ViewModels;

namespace serial_scope_wpf.Models
{
    public class VirtualTraceItem
    {
        public int Index { get; set; }
        public string TimeDelta { get; set; } = string.Empty;
        public string TimeStamp { get; set; } = string.Empty;
        public string FrameId { get; set; } = string.Empty;
        public string Direction { get; set; } = string.Empty;
        public string Length { get; set; } = string.Empty;
        public string Data { get; set; } = string.Empty;
    }

    public class VirtualLogList : IList, INotifyCollectionChanged
    {
        private readonly FileStream _fs;
        private readonly List<long> _offsets;
        private readonly object _fileLock;
        
        private const int PageSize = 1000;
        private const int MaxPages = 20; // 缓存 20,000 行
        
        private readonly Dictionary<int, VirtualTraceItem[]> _pages = new();
        private readonly LinkedList<int> _lru = new();

        // ── 过滤支持 ──
        // 过滤后的行索引（映射到 _offsets 中的实际行号），null 表示无过滤
        private List<int>? _filteredIndices = null;
        private HashSet<string>? _filterFrameIds = null;
        // 过滤后重新计算的时间差（与过滤后上一行的差值），与 _filteredIndices 一一对应
        private List<string>? _filteredTimeDeltas = null;

        // ── 时间格式支持 ──
        // 临时文件存储格式：Index\tTimeDelta\tTimeStamp\tFrameId\tDirection\tLength\tData\tRawTimeSeconds
        // 第8列 RawTimeSeconds 为原始相对时间秒数，用于格式切换时重新格式化
        private TimeFormat _timeFormat = TimeFormat.Relative;
        private DateTime _baseTime;

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public VirtualLogList(FileStream fs, List<long> offsets, object fileLock)
        {
            _fs = fs;
            _offsets = offsets;
            _fileLock = fileLock;
        }

        private int _cachedCount = 0;
        // 总行数（未过滤），用于过滤时扫描
        private int _totalLines = 0;

        public int Count
        {
            get
            {
                return _cachedCount;
            }
        }

        public object? this[int index]
        {
            get
            {
                if (index < 0) return null;
                int count = Count;
                if (index >= count) return null;

                // 如果有过滤，将逻辑 index 映射到实际行 index
                int actualIndex = _filteredIndices != null ? _filteredIndices[index] : index;
                
                int pageIndex = actualIndex / PageSize;
                int offsetInPage = actualIndex % PageSize;
                
                VirtualTraceItem[]? page;
                lock (_fileLock) 
                {
                    if (!_pages.TryGetValue(pageIndex, out page) || page[offsetInPage] == null)
                    {
                        page = LoadPageLocked(pageIndex);
                        _pages[pageIndex] = page;
                        
                        _lru.Remove(pageIndex);
                        _lru.AddFirst(pageIndex);
                        
                        while (_pages.Count > MaxPages)
                        {
                            var oldest = _lru.Last!.Value;
                            _lru.RemoveLast();
                            _pages.Remove(oldest);
                        }
                    }
                    else
                    {
                        _lru.Remove(pageIndex);
                        _lru.AddFirst(pageIndex);
                    }
                }

                var result = page[offsetInPage];

                // 过滤模式下，用重新计算的时间差覆盖原始值
                if (result != null && _filteredTimeDeltas != null && index < _filteredTimeDeltas.Count)
                {
                    result.TimeDelta = _filteredTimeDeltas[index];
                }
                
                return result;
            }
            set => throw new NotSupportedException();
        }

        private VirtualTraceItem[] LoadPageLocked(int pageIndex)
        {
            int count = Math.Max(0, _offsets.Count - 1);
            VirtualTraceItem[] page = new VirtualTraceItem[PageSize];
            int startIdx = pageIndex * PageSize;
            int endIdx = Math.Min(startIdx + PageSize, count);

            if (startIdx >= count) return page;

            long startOffset = _offsets[startIdx];
            long endOffset = _offsets[endIdx];
            int length = (int)(endOffset - startOffset);
            
            if (length > 0)
            {
                byte[] buffer = new byte[length];
                long currentPos = _fs.Position; 
                _fs.Seek(startOffset, SeekOrigin.Begin);
                _fs.ReadExactly(buffer, 0, length);
                _fs.Seek(currentPos, SeekOrigin.Begin);
                
                for (int i = startIdx; i < endIdx; i++)
                {
                    int lineStart = (int)(_offsets[i] - startOffset);
                    int lineEnd = (int)(_offsets[i+1] - startOffset);
                    int lineLen = lineEnd - lineStart;
                    
                    if (lineLen >= 2 && buffer[lineStart + lineLen - 2] == '\r' && buffer[lineStart + lineLen - 1] == '\n') lineLen -= 2;
                    else if (lineLen >= 1 && buffer[lineStart + lineLen - 1] == '\n') lineLen -= 1;
                    
                    string lineStr = Encoding.UTF8.GetString(buffer, lineStart, lineLen);
                    var parts = lineStr.Split('\t');
                    var item = new VirtualTraceItem();
                    if (parts.Length >= 7)
                    {
                        int.TryParse(parts[0], out int idx);
                        item.Index = idx;
                        item.TimeDelta = parts[1];
                        // 时间格式化：根据当前 TimeFormat 和第8列 RawTimeSeconds 动态生成
                        item.TimeStamp = FormatTimeStamp(parts, _timeFormat, _baseTime);
                        item.FrameId = parts[3];
                        item.Direction = parts[4];
                        item.Length = parts[5];
                        item.Data = parts[6];
                    }
                    else if (parts.Length > 0)
                    {
                        item.Data = lineStr; // Fallback
                    }
                    page[i - startIdx] = item;
                }
            }
            return page;
        }

        /// <summary>根据当前时间格式和原始时间秒数格式化时间戳</summary>
        private static string FormatTimeStamp(string[] parts, TimeFormat format, DateTime baseTime)
        {
            // parts[2] = 当前格式化的时间（写入时的格式）
            // parts[7] = 原始相对时间秒数（如果存在）
            if (parts.Length >= 8 && !string.IsNullOrEmpty(parts[7]))
            {
                string rawSeconds = parts[7];
                if (format == TimeFormat.Relative)
                {
                    // 相对时间：直接显示原始秒数
                    return rawSeconds;
                }
                else if (format == TimeFormat.Absolute)
                {
                    // 绝对时间：基准时间 + 相对秒数
                    if (double.TryParse(rawSeconds, out double seconds))
                    {
                        DateTime absTime = baseTime.AddSeconds(seconds);
                        return absTime.ToString("yyyy-MM-dd HH:mm:ss.fff");
                    }
                }
                else if (format == TimeFormat.System)
                {
                    // 系统时间格式
                    if (double.TryParse(rawSeconds, out double seconds))
                    {
                        DateTime sysTime = baseTime.AddSeconds(seconds);
                        return sysTime.ToString("HH:mm:ss.fff");
                    }
                }
            }
            // 没有第8列或解析失败，返回写入时的时间
            return parts[2];
        }

        /// <summary>
        /// 设置帧ID过滤条件。
        /// frameIds 为 null 或空集合时清除过滤，显示全部。
        /// 非空时只显示匹配的帧。
        /// </summary>
        public void SetFilter(HashSet<string>? frameIds)
        {
            lock (_fileLock)
            {
                if (frameIds == null || frameIds.Count == 0)
                {
                    // 清除过滤
                    _filterFrameIds = null;
                    _filteredIndices = null;
                    _filteredTimeDeltas = null;
                    // 恢复显示全部
                    ClearPageCache();
                }
                else
                {
                    _filterFrameIds = frameIds;
                    // 扫描所有行，建立过滤索引
                    RebuildFilteredIndices();
                }
            }

            // 在UI线程通知更新
            if (Application.Current?.Dispatcher?.CheckAccess() == false)
            {
                Application.Current.Dispatcher.InvokeAsync(() => NotifyFilterChanged(), System.Windows.Threading.DispatcherPriority.Normal);
            }
            else
            {
                NotifyFilterChanged();
            }
        }

        /// <summary>扫描所有已写入的行，根据过滤条件建立过滤后的索引列表，并重新计算时间差</summary>
        private void RebuildFilteredIndices()
        {
            // 必须在 _fileLock 内调用
            if (_filterFrameIds == null || _filterFrameIds.Count == 0)
            {
                _filteredIndices = null;
                _filteredTimeDeltas = null;
                ClearPageCache();
                return;
            }

            int totalCount = Math.Max(0, _offsets.Count - 1);
            var filtered = new List<int>(totalCount / 2); // 预估一半匹配
            var deltas = new List<string>(totalCount / 2);
            double? prevSeconds = null; // 过滤后上一行的原始时间秒数

            // 分块读取文件扫描 FrameId 列（第4列，索引3）和 RawTimeSeconds 列（第8列，索引7）
            for (int i = 0; i < totalCount; i++)
            {
                var lineInfo = ReadLineFieldsAtLine(i);
                if (lineInfo.frameId != null && IsFrameIdMatch(lineInfo.frameId))
                {
                    filtered.Add(i);

                    // 计算与过滤后上一行的时间差
                    double delta = 0.0;
                    if (lineInfo.rawTimeSeconds.HasValue)
                    {
                        if (prevSeconds.HasValue)
                        {
                            delta = Math.Abs(lineInfo.rawTimeSeconds.Value - prevSeconds.Value);
                        }
                        prevSeconds = lineInfo.rawTimeSeconds;
                    }
                    deltas.Add(delta.ToString("F3"));
                }
            }

            _filteredIndices = filtered;
            _filteredTimeDeltas = deltas;
            ClearPageCache();
        }

        /// <summary>读取指定行的 FrameId（第4列）和 RawTimeSeconds（第8列）</summary>
        private (string? frameId, double? rawTimeSeconds) ReadLineFieldsAtLine(int lineIndex)
        {
            if (lineIndex < 0 || lineIndex >= _offsets.Count - 1) return (null, null);
            
            long startOffset = _offsets[lineIndex];
            long endOffset = _offsets[lineIndex + 1];
            int length = (int)(endOffset - startOffset);
            if (length <= 0) return (null, null);

            byte[] buffer = new byte[length];
            long currentPos = _fs.Position;
            _fs.Seek(startOffset, SeekOrigin.Begin);
            _fs.ReadExactly(buffer, 0, length);
            _fs.Seek(currentPos, SeekOrigin.Begin);

            // 去掉换行符
            if (length >= 2 && buffer[length - 2] == '\r' && buffer[length - 1] == '\n') length -= 2;
            else if (length >= 1 && buffer[length - 1] == '\n') length -= 1;

            string line = Encoding.UTF8.GetString(buffer, 0, length);
            var parts = line.Split('\t');
            
            string? frameId = parts.Length >= 4 ? parts[3] : null;
            double? rawTime = null;
            if (parts.Length >= 8 && double.TryParse(parts[7], out double seconds))
            {
                rawTime = seconds;
            }
            return (frameId, rawTime);
        }

        /// <summary>判断帧ID是否匹配过滤集合（去0x前缀，大小写不敏感）</summary>
        private bool IsFrameIdMatch(string frameId)
        {
            if (_filterFrameIds == null) return true;
            var id = frameId.Trim().ToLower();
            var norm = id.StartsWith("0x") ? id.Substring(2) : id;
            return _filterFrameIds.Contains(norm);
        }

        /// <summary>新数据到达时，如果有过滤条件，增量检查新行是否匹配，并计算时间差</summary>
        private void AppendFilteredNewLines(int previousTotal, int newTotal)
        {
            if (_filterFrameIds == null || _filteredIndices == null || _filteredTimeDeltas == null) return;

            // 获取过滤后上一行的原始时间秒数（用于计算时间差）
            double? prevSeconds = null;
            if (_filteredIndices.Count > 0)
            {
                int lastFilteredLine = _filteredIndices[_filteredIndices.Count - 1];
                var lastInfo = ReadLineFieldsAtLine(lastFilteredLine);
                prevSeconds = lastInfo.rawTimeSeconds;
            }

            for (int i = previousTotal; i < newTotal; i++)
            {
                var lineInfo = ReadLineFieldsAtLine(i);
                if (lineInfo.frameId != null && IsFrameIdMatch(lineInfo.frameId))
                {
                    _filteredIndices.Add(i);

                    // 计算与过滤后上一行的时间差
                    double delta = 0.0;
                    if (lineInfo.rawTimeSeconds.HasValue)
                    {
                        if (prevSeconds.HasValue)
                        {
                            delta = Math.Abs(lineInfo.rawTimeSeconds.Value - prevSeconds.Value);
                        }
                        prevSeconds = lineInfo.rawTimeSeconds;
                    }
                    _filteredTimeDeltas.Add(delta.ToString("F3"));
                }
            }
        }

        /// <summary>清空页缓存（过滤条件或时间格式变化时调用）</summary>
        private void ClearPageCache()
        {
            _pages.Clear();
            _lru.Clear();
        }

        private void NotifyFilterChanged()
        {
            if (_filteredIndices != null)
            {
                _cachedCount = _filteredIndices.Count;
            }
            else
            {
                _cachedCount = _totalLines;
            }
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(
                NotifyCollectionChangedAction.Reset));
        }

        /// <summary>
        /// 设置时间显示格式。切换后清空页缓存，触发 UI 刷新重新格式化时间。
        /// </summary>
        public void SetTimeFormat(TimeFormat format, DateTime baseTime)
        {
            bool changed = (_timeFormat != format || _baseTime != baseTime);
            _timeFormat = format;
            _baseTime = baseTime;

            if (changed)
            {
                lock (_fileLock)
                {
                    ClearPageCache();
                }

                // 在 UI 线程触发 Reset 通知，让 ListView 重新加载可见项
                if (Application.Current?.Dispatcher?.CheckAccess() == false)
                {
                    Application.Current.Dispatcher.InvokeAsync(() =>
                    {
                        CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(
                            NotifyCollectionChangedAction.Reset));
                    }, System.Windows.Threading.DispatcherPriority.Normal);
                }
                else
                {
                    CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(
                        NotifyCollectionChangedAction.Reset));
                }
            }
        }

        public void NotifyItemsAdded(int startIndex, int count)
        {
            if (Application.Current?.Dispatcher?.CheckAccess() == false)
            {
                Application.Current.Dispatcher.InvokeAsync(() => InternalNotify(startIndex, count), System.Windows.Threading.DispatcherPriority.Normal);
            }
            else
            {
                InternalNotify(startIndex, count);
            }
        }

        private void InternalNotify(int startIndex, int count)
        {
            if (count > 0)
            {
                int previousTotal = _totalLines;
                _totalLines = startIndex + count;

                // 如果有过滤条件，增量检查新增行是否匹配
                if (_filterFrameIds != null && _filteredIndices != null)
                {
                    lock (_fileLock)
                    {
                        AppendFilteredNewLines(previousTotal, _totalLines);
                    }
                    _cachedCount = _filteredIndices.Count;
                }
                else
                {
                    // 无过滤，显示全部
                    _cachedCount = _totalLines;
                }

                CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(
                    NotifyCollectionChangedAction.Reset));
            }
        }

        public bool IsReadOnly => true;
        public bool IsFixedSize => false;
        public object SyncRoot => _fileLock;
        public bool IsSynchronized => true;
        public int Add(object? value) => -1;
        public void Clear() {}
        public bool Contains(object? value) => false;
        public int IndexOf(object? value) => -1;
        public void Insert(int index, object? value) {}
        public void Remove(object? value) {}
        public void RemoveAt(int index) {}
        public void CopyTo(Array array, int index) {}
        public IEnumerator GetEnumerator() 
        {
            int count = Count;
            for (int i = 0; i < count; i++) yield return this[i];
        }
    }
}