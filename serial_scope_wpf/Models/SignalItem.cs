using System.Windows.Media;
using System.Windows.Media;

namespace serial_scope_wpf.Models
{
    public sealed class SignalItem
    {
        public bool IsVisible { get; set; } = true;
        public Brush Color { get; set; } = Brushes.SteelBlue;
        public string Name { get; set; } = string.Empty;
        public string Unit { get; set; } = string.Empty;
        public string Value { get; set; } = "--";
    }
}
