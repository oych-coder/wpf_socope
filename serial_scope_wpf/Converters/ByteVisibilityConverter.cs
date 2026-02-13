using System;
using System.Globalization;
using System.Windows.Data;

namespace serial_scope_wpf.Converters
{
    /// <summary>
    /// 字节可见性转换器
    /// 根据DLC决定是否显示字节值
    /// </summary>
    public class ByteVisibilityConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values.Length != 2 || parameter == null)
                return string.Empty;

            // values[0] 是 DLC 字符串
            // values[1] 是字节值字符串
            // parameter 是字节索引 (0-based)

            string? dlcStr = values[0] as string;
            string? byteValue = values[1] as string;
            int byteIndex = System.Convert.ToInt32(parameter);

            if (string.IsNullOrEmpty(dlcStr) || string.IsNullOrEmpty(byteValue))
                return string.Empty;

            if (int.TryParse(dlcStr, out int dlc))
            {
                // 如果字节索引在DLC范围内，返回字节值，否则返回空字符串
                return byteIndex < dlc ? byteValue : string.Empty;
            }

            return string.Empty;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}