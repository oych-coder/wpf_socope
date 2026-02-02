using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using serial_scope_wpf.ViewModels;

namespace serial_scope_wpf.Converters
{
    public sealed class SignalColorCommandParameterConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is SignalItemViewModel signal && parameter is Brush brush)
            {
                return Tuple.Create(signal, brush);
            }

            return Tuple.Create<SignalItemViewModel?, Brush?>(null, null);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
