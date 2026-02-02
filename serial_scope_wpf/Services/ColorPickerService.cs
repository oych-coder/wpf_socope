using System.Windows.Media;
using serial_scope_wpf.Views.Dialogs;

namespace serial_scope_wpf.Services
{
    public sealed class ColorPickerService
    {
        public Brush? ShowPicker(Brush current)
        {
            var dialog = new ColorPickerDialog
            {
                Owner = System.Windows.Application.Current.MainWindow,
                SelectedBrush = current
            };

            return dialog.ShowDialog() == true
                ? dialog.SelectedBrush
                : null;
        }
    }
}
