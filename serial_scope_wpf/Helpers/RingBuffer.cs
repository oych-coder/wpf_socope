using System;

namespace serial_scope_wpf.Helpers
{
    /// <summary>
    /// 高性能环形缓冲区
    /// 固定容量，写满后覆盖最早的数据
    /// 支持按索引随机访问（0 = 最旧, Count-1 = 最新）
    /// </summary>
    public sealed class RingBuffer<T>
    {
        private readonly T[] _buffer;
        private int _head;   // 下一个写入位置
        private int _count;  // 当前元素数量

        /// <summary>缓冲区容量</summary>
        public int Capacity => _buffer.Length;

        /// <summary>当前元素数量</summary>
        public int Count => _count;

        /// <summary>缓冲区是否已满</summary>
        public bool IsFull => _count == _buffer.Length;

        public RingBuffer(int capacity)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            _buffer = new T[capacity];
        }

        /// <summary>追加一个元素（满时覆盖最旧的）</summary>
        public void Push(T item)
        {
            _buffer[_head] = item;
            _head = (_head + 1) % _buffer.Length;
            if (_count < _buffer.Length)
                _count++;
        }

        /// <summary>
        /// 按逻辑索引访问：0 = 最旧元素, Count-1 = 最新元素
        /// </summary>
        public T this[int index]
        {
            get
            {
                if (index < 0 || index >= _count)
                    throw new IndexOutOfRangeException();
                // 最旧元素的物理索引
                int start = IsFull ? _head : 0;
                int physicalIndex = (start + index) % _buffer.Length;
                return _buffer[physicalIndex];
            }
        }

        /// <summary>清空缓冲区</summary>
        public void Clear()
        {
            _head = 0;
            _count = 0;
        }

        /// <summary>获取最新的元素（最后写入的）</summary>
        public T Last()
        {
            if (_count == 0) throw new InvalidOperationException("缓冲区为空");
            int idx = (_head - 1 + _buffer.Length) % _buffer.Length;
            return _buffer[idx];
        }

        /// <summary>获取最旧的元素（最先写入的）</summary>
        public T First()
        {
            if (_count == 0) throw new InvalidOperationException("缓冲区为空");
            return this[0];
        }

        /// <summary>
        /// 将指定范围的数据复制到目标数组
        /// </summary>
        /// <param name="startIndex">逻辑起始索引（0 = 最旧）</param>
        /// <param name="count">要复制的元素数量</param>
        /// <param name="destination">目标数组</param>
        /// <param name="destOffset">目标数组起始偏移</param>
        public void CopyTo(int startIndex, int count, T[] destination, int destOffset = 0)
        {
            if (startIndex < 0 || startIndex + count > _count)
                throw new ArgumentOutOfRangeException();

            int start = IsFull ? _head : 0;
            for (int i = 0; i < count; i++)
            {
                int physicalIndex = (start + startIndex + i) % _buffer.Length;
                destination[destOffset + i] = _buffer[physicalIndex];
            }
        }
    }
}
