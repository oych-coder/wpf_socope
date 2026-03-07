using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Collections.Specialized;
using System.Collections;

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

        public event NotifyCollectionChangedEventHandler? CollectionChanged;

        public VirtualLogList(FileStream fs, List<long> offsets, object fileLock)
        {
            _fs = fs;
            _offsets = offsets;
            _fileLock = fileLock;
        }

        private int _cachedCount = 0;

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
                
                int pageIndex = index / PageSize;
                int offsetInPage = index % PageSize;
                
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
                
                return page[offsetInPage] ?? null;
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
                        item.TimeStamp = parts[2];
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
                for (int i = 0; i < count; i++)
                {
                    int index = startIndex + i;
                    _cachedCount = index + 1; 
                    var item = this[index];   
                    
                    CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(
                        NotifyCollectionChangedAction.Add, 
                        item, 
                        index));
                }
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