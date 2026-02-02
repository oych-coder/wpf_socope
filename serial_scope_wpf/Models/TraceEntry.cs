namespace serial_scope_wpf.Models
{
    public sealed class TraceEntry
    {
        public int Index { get; set; }
        public string TimeStamp { get; set; } = string.Empty;
        public string Channel { get; set; } = string.Empty;
        public string FrameId { get; set; } = string.Empty;
        public string Direction { get; set; } = string.Empty;
        public string Length { get; set; } = string.Empty;
        public string Data { get; set; } = string.Empty;
    }
}
