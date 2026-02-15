using System;
using System.Globalization;
using System.Windows.Data;

namespace serial_scope_wpf.Converters
{
    /// <summary>
    /// 枚举到布尔值转换器，用于 RadioButton 的 IsChecked 绑定
    /// </summary>
    public class EnumToBoolConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null || parameter == null)
                return false;

            string? enumValue = value.ToString();
            string? targetValue = parameter.ToString();

            if (enumValue == null || targetValue == null)
                return false;

            return enumValue.Equals(targetValue, StringComparison.OrdinalIgnoreCase);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool boolValue && boolValue && parameter != null)
            {
                string? paramString = parameter.ToString();
                if (paramString != null)
                {
                    return Enum.Parse(targetType, paramString);
                }
            }
            return Binding.DoNothing;
        }
    }
}