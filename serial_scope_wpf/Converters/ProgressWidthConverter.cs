using System;
using System.Globalization;
using System.Windows.Data;

namespace serial_scope_wpf.Converters
{
    /// <summary>
    /// MultiValueConverter: (progress percentage, totalWidth) -> width in pixels
    /// </summary>
    public class ProgressWidthConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values == null || values.Length < 2) return 0.0;
            if (!(values[0] is double percentage)) return 0.0;
            if (!(values[1] is double totalWidth)) return 0.0;
            return Math.Max(0.0, Math.Min(totalWidth, percentage / 100.0 * totalWidth));
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
