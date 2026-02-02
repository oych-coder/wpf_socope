namespace serial_scope_wpf.Models
{
    public sealed class ReplayFile
    {
        public bool IsSelected { get; set; }
        public string FileName { get; set; } = string.Empty;
        public string StartTime { get; set; } = string.Empty;
        public string EndTime { get; set; } = string.Empty;
        public string SendStatus { get; set; } = string.Empty;
        public string FilePath { get; set; } = string.Empty;
    }
}
