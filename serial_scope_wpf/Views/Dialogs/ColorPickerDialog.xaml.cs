using System.Windows;
using System.Windows.Media;

namespace serial_scope_wpf.Views.Dialogs
{
    public partial class ColorPickerDialog : Window
    {
        public static readonly DependencyProperty SelectedBrushProperty =
            DependencyProperty.Register(nameof(SelectedBrush), typeof(Brush), typeof(ColorPickerDialog), new PropertyMetadata(Brushes.SteelBlue));

        public Brush SelectedBrush
        {
            get => (Brush)GetValue(SelectedBrushProperty);
            set => SetValue(SelectedBrushProperty, value);
        }

        public ColorPickerDialog()
        {
            InitializeComponent();
            DataContext = this;
        }

        private void OnOkClick(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }
    }
}
