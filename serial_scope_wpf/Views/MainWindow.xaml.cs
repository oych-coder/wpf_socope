using System.Windows;
using serial_scope_wpf.ViewModels;

namespace serial_scope_wpf.Views
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            DataContext = new MainViewModel();
        }

    }
}
