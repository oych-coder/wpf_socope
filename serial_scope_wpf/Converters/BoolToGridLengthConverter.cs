using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace serial_scope_wpf.Converters
{
    public sealed class BoolToGridLengthConverter : IValueConverter
    {
        public double ExpandedWidth { get; set; } = 240;
        public double CollapsedWidth { get; set; } = 0;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var isVisible = value is bool b && b;
            var expandedWidth = ExpandedWidth;
            if (parameter is string paramText && double.TryParse(paramText, out var parsed))
            {
                expandedWidth = parsed;
            }
            var width = isVisible ? expandedWidth : CollapsedWidth;
            return new GridLength(width);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is GridLength length)
            {
                return length.Value > 0;
            }

            return DependencyProperty.UnsetValue;
        }
    }
}
