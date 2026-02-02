namespace serial_scope_wpf.Models
{
    public sealed class DbcSignalItem
    {
        public string Name { get; set; } = string.Empty;
        public string RawHex { get; set; } = string.Empty;
        public string ActualValue { get; set; } = string.Empty;
        public string ValueDesc { get; set; } = string.Empty;
        public string Unit { get; set; } = string.Empty;
        public string Scale { get; set; } = string.Empty;
        public string Offset { get; set; } = string.Empty;
        public string StartBit { get; set; } = string.Empty;
    }
}
