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

        // ── 高亮变化效果相关 ──
        public byte[]? RawData;                         // 原始字节数据，用于对比
        public byte[]? LastRawData;                     // 上次同帧ID的数据，用于对比
        public bool[]? HighlightMask;                   // 每个字节是否需要高亮
        public double[]? HighlightOpacity;              // 每个字节的当前透明度（0.0-1.0）
        public DateTime HighlightStartTime;             // 高亮开始时间，用于褪色计算
    }
}
