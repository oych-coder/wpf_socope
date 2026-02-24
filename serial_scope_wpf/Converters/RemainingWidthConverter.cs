using System.Globalization;
using System.Windows.Data;

namespace serial_scope_wpf.Converters
{
    /// <summary>
    /// 计算剩余可用宽度（总宽 - 已占用宽）
    /// </summary>
    public sealed class RemainingWidthConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is not double totalWidth)
            {
                return 120.0;
            }

            double reserved = 0;
            if (parameter != null && double.TryParse(parameter.ToString(), out var parsed))
            {
                reserved = parsed;
            }

            var width = totalWidth - reserved;
            if (width < 120)
            {
                width = 120;
            }

            return width;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return Binding.DoNothing;
        }
    }
}
