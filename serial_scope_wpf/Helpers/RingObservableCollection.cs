using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;

namespace serial_scope_wpf.Helpers
{
    /// <summary>
    /// P3：环形 ObservableCollection。
    /// 内部使用数组环形缓冲区，容量固定为 capacity。
    /// 追加（Add）和头部淘汰（TrimHead）均为 O(1)；
    /// 随机访问（this[i]）为 O(1)；
    /// 对外暴露 IList&lt;T&gt; + INotifyCollectionChanged，WPF ItemsControl 可直接绑定。
    ///
    /// ⚠ 必须在 UI 线程上调用（同 ObservableCollection 约定）。
    /// </summary>
    public sealed class RingObservableCollection<T> : IList<T>, IReadOnlyList<T>,
        INotifyCollectionChanged, INotifyPropertyChanged
    {
        private readonly int _capacity;
        private T[] _buffer;
        private int _head;   // 指向第一个有效元素的物理下标
        private int _count;  // 当前逻辑元素数量

        public RingObservableCollection(int capacity)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            _capacity = capacity;
            _buffer = new T[capacity];
            _head = 0;
            _count = 0;
        }

        // ── IList<T> / IReadOnlyList<T> ──

        public int Count => _count;
        public int Capacity => _capacity;
        public bool IsReadOnly => false;

        /// <summary>按逻辑索引（0 = 最旧）访问元素，O(1)</summary>
        public T this[int index]
        {
            get
            {
                if ((uint)index >= (uint)_count)
                    throw new ArgumentOutOfRangeException(nameof(index));
                return _buffer[(_head + index) % _capacity];
            }
            set
            {
                if ((uint)index >= (uint)_count)
                    throw new ArgumentOutOfRangeException(nameof(index));
                int physical = (_head + index) % _capacity;
                var old = _buffer[physical];
                _buffer[physical] = value;
                // 通知 WPF：替换操作
                CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(
                    NotifyCollectionChangedAction.Replace, value, old, index));
            }
        }

        /// <summary>追加到尾部。若已满则覆盖最旧元素（自动 TrimHead）。</summary>
        /// <summary>追加到尾部。若已满则覆盖最旧元素（自动 TrimHead）。</summary>
        public void Add(T item)
        {
            if (_count < _capacity)
            {
                // 缓冲区未满：直接写入尾部空槽，发 Add 通知（WPF 只追加新行）
                int tail = (_head + _count) % _capacity;
                _buffer[tail] = item;
                _count++;
                CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(
                    NotifyCollectionChangedAction.Add, item, _count - 1));
                RaiseCountChanged();
            }
            else
            {
                // 缓冲区已满：覆盖最旧元素，发 Reset 通知。
                var removed = _buffer[_head];
                _buffer[_head] = item;
                _head = (_head + 1) % _capacity;

                ItemEvicted?.Invoke(removed);

                CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(
                    NotifyCollectionChangedAction.Reset));
            }
        }

        /// <summary>
        /// 【零分配 Ring 满路径】Ring 已满时，把最古元素从 index=0 滚动到逻辑末尾，
        /// 并通过回调让调用方用新数据原地 Reset 该对象。
        ///
        /// ★ 不发任何 CollectionChanged 通知。
        ///   理由：Ring 结构未变（元素数量不变），只是头部元素的内容被原地替换。
        ///   DataGrid 行的 DataContext 仍指向同一个 VM 对象；
        ///   reuseAction 内部通过 PropertyChanged 通知各绑定属性更新即可。
        ///   这样彻底消灭 Reset/Remove+Add 带来的全列表重建开销。
        ///
        /// 比 Reset 少 ~30 行重绑定；比 Remove+Add 少全列表 index shift。
        /// </summary>
        /// <param name="reuseAction">接受被滚出的旧对象，调用方负责用新数据 Reset 它（并在内部发 PropertyChanged）</param>
        /// <returns>被复用的对象（已滚到逻辑末尾）</returns>
        public T RecycleOldest(Action<T> reuseAction)
        {
            if (_count < _capacity)
                throw new InvalidOperationException("RecycleOldest 只能在 Ring 满时调用");

            // 取出最古元素（逻辑 index=0 = 物理 _head），让调用方原地修改
            var recycled = _buffer[_head];
            reuseAction(recycled);          // 调用方：vm.Reset(newModel) → 内部发 PropertyChanged

            // head 前移，旧 _head 物理槽自动成为新的逻辑末尾槽（无需二次写入）
            // 验证：满时 (_head_new + _count - 1) % _cap = (_head_old + 1 + _count - 1) % _cap
            //      = (_head_old + _count) % _cap = _head_old（满时 head+count ≡ head mod cap）✓
            _head = (_head + 1) % _capacity;

            // 发送Reset通知强制虚拟化ListView刷新（PropertyChanged可能不足以触发虚拟化更新）
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
            return recycled;
        }

        /// <summary>
        /// 批量追加。
        /// - 全批未触发淘汰：发一次 Add 通知（WPF 只追加新行，不重建已有行）
        /// - 有淘汰发生：发一次 Reset 通知（行数不变，WPF 刷新所有可见行）
        /// 被淘汰元素通过 ItemEvicted 回调由调用方回收。
        /// </summary>
        public void AddRange(IEnumerable<T> items)
        {
            // 先收集到临时列表，方便判断是否发生了淘汰
            List<T>? added    = null;   // 仅在无淘汰路径下使用
            bool     evicted  = false;
            int      addStart = _count; // 新增项的起始逻辑索引（Add通知用）

            foreach (var item in items)
            {
                if (_count < _capacity)
                {
                    int tail = (_head + _count) % _capacity;
                    _buffer[tail] = item;
                    _count++;
                    if (!evicted)
                    {
                        // 还没发生淘汰，记录新增项供 Add 通知用
                        (added ??= new List<T>()).Add(item);
                    }
                }
                else
                {
                    // 发生淘汰：从此批次起全部走 Reset 路径
                    evicted = true;
                    added   = null; // 丢弃已收集的新增列表，改发 Reset
                    var removed = _buffer[_head];
                    ItemEvicted?.Invoke(removed);
                    _buffer[_head] = item;
                    _head = (_head + 1) % _capacity;
                }
            }

            if (evicted)
            {
                // 有淘汰：发 Reset，WPF 刷新所有可见行
                CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(
                    NotifyCollectionChangedAction.Reset));
                RaiseCountChanged();
            }
            else if (added != null && added.Count > 0)
            {
                // 无淘汰：发一次 Add 通知，WPF 只追加新行（不重建已有行）
                CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(
                    NotifyCollectionChangedAction.Add, added, addStart));
                RaiseCountChanged();
            }
        }

        /// <summary>清空所有元素，O(1)（逐一回调 ItemEvicted 通知调用方回收）</summary>
        public void Clear()
        {
            // 回调所有现存元素，通知调用方回收
            if (ItemEvicted != null)
            {
                for (int i = 0; i < _count; i++)
                    ItemEvicted.Invoke(_buffer[(_head + i) % _capacity]);
            }
            _head = 0;
            _count = 0;
            Array.Clear(_buffer, 0, _buffer.Length);
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(
                NotifyCollectionChangedAction.Reset));
            RaiseCountChanged();
        }

        public bool Contains(T item) => IndexOf(item) >= 0;

        public int IndexOf(T item)
        {
            var eq = EqualityComparer<T>.Default;
            for (int i = 0; i < _count; i++)
            {
                if (eq.Equals(_buffer[(_head + i) % _capacity], item))
                    return i;
            }
            return -1;
        }

        public void CopyTo(T[] array, int arrayIndex)
        {
            for (int i = 0; i < _count; i++)
                array[arrayIndex + i] = _buffer[(_head + i) % _capacity];
        }

        // Insert / Remove：支持范围有限，仅实现 WPF 必须的路径

        public void Insert(int index, T item)
        {
            // 仅支持末尾插入（等同 Add）
            if (index == _count) { Add(item); return; }
            throw new NotSupportedException("RingObservableCollection 不支持任意位置插入");
        }

        public void RemoveAt(int index)
        {
            // 仅支持移除头部（O(1)）或尾部（O(1)），中间元素回退到 O(n)
            if ((uint)index >= (uint)_count)
                throw new ArgumentOutOfRangeException(nameof(index));

            var removed = _buffer[(_head + index) % _capacity];

            if (index == 0)
            {
                // 头部移除：O(1)
                _buffer[_head] = default!;
                _head = (_head + 1) % _capacity;
                _count--;
            }
            else if (index == _count - 1)
            {
                // 尾部移除：O(1)
                int tail = (_head + _count - 1) % _capacity;
                _buffer[tail] = default!;
                _count--;
            }
            else
            {
                // 中间移除：向前移动后半段（O(n) 但极少触发）
                for (int i = index; i < _count - 1; i++)
                {
                    int cur = (_head + i) % _capacity;
                    int next = (_head + i + 1) % _capacity;
                    _buffer[cur] = _buffer[next];
                }
                _buffer[(_head + _count - 1) % _capacity] = default!;
                _count--;
            }

            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(
                NotifyCollectionChangedAction.Remove, removed, index));
            RaiseCountChanged();
        }

        public bool Remove(T item)
        {
            int idx = IndexOf(item);
            if (idx < 0) return false;
            RemoveAt(idx);
            return true;
        }

        // ── IEnumerator ──

        public IEnumerator<T> GetEnumerator()
        {
            for (int i = 0; i < _count; i++)
                yield return _buffer[(_head + i) % _capacity];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        // ── 事件 ──

        /// <summary>
        /// 元素被淘汰时触发（Ring 满时覆盖最旧元素 / Clear 时遍历所有元素）。
        /// 订阅方负责将被淘汰的元素归还对象池，避免 GC 压力。
        /// </summary>
        public event Action<T>? ItemEvicted;

        public event NotifyCollectionChangedEventHandler? CollectionChanged;
        public event PropertyChangedEventHandler? PropertyChanged;

        private void RaiseCountChanged()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count)));
        }
    }
}
