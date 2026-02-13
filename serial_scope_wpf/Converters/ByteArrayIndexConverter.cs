using System;
using System.Globalization;
using System.Windows.Data;

namespace serial_scope_wpf.Converters
{
    /// <summary>
    /// 从 string[] Bytes 中安全读取指定索引的十六进制字符串（如 "00"），用于显示。
    /// ConverterParameter: 索引（int）
    /// 不实现 ConvertBack，编辑通过 DataGrid.CellEditEnding 写回。
    /// </summary>
    public class ByteArrayIndexConverter : IValueConverter
    {
        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            try
            {
                if (parameter == null) return "";
                if (!int.TryParse(parameter.ToString(), out int idx)) return "";

                if (value is string[] arr)
                {
                    if (idx >= 0 && idx < arr.Length)
                    {
                        var s = arr[idx];
                        if (string.IsNullOrEmpty(s)) return "00";
                        return s.ToUpperInvariant();
                    }
                    else
                    {
                        return "00";
                    }
                }

                return "00";
            }
            catch
            {
                return "00";
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            // 不用于双向绑定
            throw new NotImplementedException();
        }
    }
}
