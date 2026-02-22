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

        // 理论范围（用于Y轴缩放限制）
        public double? MinValue { get; set; }
        public double? MaxValue { get; set; }

        // 测量光标相关
        public string CursorValue { get; set; } = "--";

        // 差分光标相关
        public string CursorAValue { get; set; } = "--";
        public string CursorBValue { get; set; } = "--";
        public string DeltaValue { get; set; } = "--";
    }
}
