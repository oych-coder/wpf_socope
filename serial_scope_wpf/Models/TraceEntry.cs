namespace serial_scope_wpf.Models
{
    /// <summary>
    /// Trace 记录模型（简化列，仅保留核心数据）
    /// Fix 4：改为 struct，消除每帧 new TraceEntry 堆分配；
    ///   ConcurrentQueue&lt;TraceEntry&gt; 入队为值拷贝，不装箱（泛型特化）。
    /// </summary>
    public struct TraceEntry
    {
        public int Index;
        public string TimeDelta;
        public string TimeStamp;
        public string FrameId;
        public string Direction;
        public string Length;
        public string Data;

        // 原始字节数据，目前仅用于必要时的解析参考
        public byte[]? RawData;
    }
}
