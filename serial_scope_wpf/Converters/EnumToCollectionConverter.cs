using System;
using System.Globalization;
using System.Linq;
using System.Windows.Data;

namespace serial_scope_wpf.Converters
{
    /// <summary>
    /// 枚举到集合转换器
    /// </summary>
    public class EnumToCollectionConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is Type enumType && enumType.IsEnum)
            {
                return Enum.GetValues(enumType).Cast<object>().ToList();
            }
            return Array.Empty<object>();
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}