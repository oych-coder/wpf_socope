namespace serial_scope_wpf.Models
{
    /// <summary>
    /// Trace 轻量数据记录（纯数据，不含 ViewModel / INotifyPropertyChanged）
    /// 用于分块虚拟化存储，尽可能减少内存占用
    /// </summary>
    public sealed class TraceRecord
    {
        /// <summary>全局序号</summary>
        public int Index { get; set; }

        /// <summary>相对时间（秒），用于计算时间差和回放定位</summary>
        public double TimeSeconds { get; set; }

        /// <summary>时间显示字符串（相对时间格式，如 "73.142"）</summary>
        public string TimeStamp { get; set; } = string.Empty;

        /// <summary>帧ID（如 "0x15"）</summary>
        public string FrameId { get; set; } = string.Empty;

        /// <summary>方向（RX / TX）</summary>
        public string Direction { get; set; } = string.Empty;

        /// <summary>数据长度字符串</summary>
        public string Length { get; set; } = string.Empty;

        /// <summary>数据十六进制字符串（如 "AA 55 03 12 34"）</summary>
        public string Data { get; set; } = string.Empty;

        /// <summary>原始字节数据（用于高亮对比和信号解码）</summary>
        public byte[]? RawData { get; set; }

        /// <summary>
        /// 估算单条记录的内存占用（字节），用于容量规划
        /// 典型值：字符串 ~200B + byte[] ~20B + 头部 ~40B ≈ 260B
        /// </summary>
        public static int EstimatedBytesPerRecord => 280;
    }
}
