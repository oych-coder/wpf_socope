namespace serial_scope_wpf.Models
{
    /// <summary>
    /// Trace 轻量数据记录（纯数据，不含 ViewModel / INotifyPropertyChanged）
    /// Fix 1：改为 struct，消除每帧 280B 的堆分配；
    ///   存入 BlockingCollection&lt;TraceRecord&gt; 时做值拷贝（无装箱，因泛型已特化）。
    /// 注意：byte[]? RawData 仍是引用类型字段，struct 本身不含字节数组本体。
    /// </summary>
    public struct TraceRecord
    {
        /// <summary>全局序号</summary>
        public int Index;

        /// <summary>相对时间（秒），用于计算时间差和回放定位</summary>
        public double TimeSeconds;

        /// <summary>时间显示字符串（相对时间格式，如 "73.142"）</summary>
        public string TimeStamp;

        /// <summary>帧ID（如 "0x15"）</summary>
        public string FrameId;

        /// <summary>方向（RX / TX）</summary>
        public string Direction;

        /// <summary>数据长度字符串</summary>
        public string Length;

        /// <summary>数据十六进制字符串（如 "AA 55 03 12 34"）</summary>
        public string Data;

        /// <summary>原始字节数据（用于高亮对比和信号解码）</summary>
        public byte[]? RawData;

        /// <summary>
        /// 估算单条记录的内存占用（字节），用于容量规划
        /// struct 头部已内联，不再堆分配；字符串引用共享
        /// </summary>
        public static int EstimatedBytesPerRecord => 120;
    }
}
