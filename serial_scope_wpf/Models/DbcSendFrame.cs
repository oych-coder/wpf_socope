namespace serial_scope_wpf.Models
{
    public sealed class DbcSendFrame
    {
        public bool IsSelected { get; set; }
        public string MessageName { get; set; } = string.Empty;
        public string IdHex { get; set; } = string.Empty;
        public string CanType { get; set; } = string.Empty;
        public string SendCount { get; set; } = string.Empty;
        public string PeriodMs { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string SentCount { get; set; } = string.Empty;
        public string Dlc { get; set; } = string.Empty;
        public string B1 { get; set; } = string.Empty;
        public string B2 { get; set; } = string.Empty;
        public string B3 { get; set; } = string.Empty;
        public string B4 { get; set; } = string.Empty;
        public string B5 { get; set; } = string.Empty;
        public string B6 { get; set; } = string.Empty;
        public string B7 { get; set; } = string.Empty;
        public string B8 { get; set; } = string.Empty;
    }
}
