namespace WpfApp_audio_plot.Helpers
{
    public sealed class RingBuffer<T>
    {
        private readonly T[] _buffer;
        private int _head;
        private int _count;

        public int Capacity => _buffer.Length;
        public int Count => _count;
        public bool IsFull => _count == _buffer.Length;

        public RingBuffer(int capacity)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            _buffer = new T[capacity];
        }

        public void Push(T item)
        {
            _buffer[_head] = item;
            _head = (_head + 1) % _buffer.Length;
            if (_count < _buffer.Length) _count++;
        }

        public T this[int index]
        {
            get
            {
                if (index < 0 || index >= _count)
                    throw new IndexOutOfRangeException();
                int start = IsFull ? _head : 0;
                return _buffer[(start + index) % _buffer.Length];
            }
        }

        public T Last()
        {
            if (_count == 0) throw new InvalidOperationException("Buffer is empty");
            int idx = (_head - 1 + _buffer.Length) % _buffer.Length;
            return _buffer[idx];
        }

        public T First()
        {
            if (_count == 0) throw new InvalidOperationException("Buffer is empty");
            return this[0];
        }

        public void Clear()
        {
            _head = 0;
            _count = 0;
            Array.Clear(_buffer, 0, _buffer.Length);
        }
    }
}