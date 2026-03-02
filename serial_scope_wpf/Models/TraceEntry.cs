namespace serial_scope_wpf.Models
{
    /// <summary>
    /// Trace 记录模型（简化列，仅保留核心数据）
    /// 新增高亮变化效果支持
    /// </summary>
    public sealed class TraceEntry
    {
        public int Index { get; set; }
        public string TimeDelta { get; set; } = string.Empty;
        public string TimeStamp { get; set; } = string.Empty;
        public string FrameId { get; set; } = string.Empty;
        public string Direction { get; set; } = string.Empty;
        public string Length { get; set; } = string.Empty;
        public string Data { get; set; } = string.Empty;

        // ── 高亮变化效果相关 ──
        public byte[]? RawData { get; set; }                        // 原始字节数据，用于对比
        public byte[]? LastRawData { get; set; }                    // 上次同帧ID的数据，用于对比
        public bool[]? HighlightMask { get; set; }                  // 每个字节是否需要高亮
        public double[]? HighlightOpacity { get; set; }             // 每个字节的当前透明度（0.0-1.0）
        public DateTime HighlightStartTime { get; set; }            // 高亮开始时间，用于褪色计算
    }
}
