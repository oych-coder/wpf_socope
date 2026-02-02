namespace serial_scope_wpf.Models
{
    public sealed class DbcMessage
    {
        public string Name { get; set; } = string.Empty;
        public string IdHex { get; set; } = string.Empty;
        public string Dlc { get; set; } = string.Empty;
        public string Comment { get; set; } = string.Empty;
    }
}
