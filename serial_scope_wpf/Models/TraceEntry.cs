namespace serial_scope_wpf.Models
{
    /// <summary>
    /// Trace 记录模型（含帧名称和校验状态，按协议 Skill 定义）
    /// </summary>
    public sealed class TraceEntry
    {
        public int Index { get; set; }
        public string TimeStamp { get; set; } = string.Empty;
        public string Channel { get; set; } = string.Empty;
        public string FrameId { get; set; } = string.Empty;
        public string FrameName { get; set; } = string.Empty;       // 帧名称（协议解析后填入）
        public string Direction { get; set; } = string.Empty;
        public string Length { get; set; } = string.Empty;
        public string Data { get; set; } = string.Empty;
        public string CheckStatus { get; set; } = string.Empty;     // 校验状态（OK / Error / -）
    }
}
