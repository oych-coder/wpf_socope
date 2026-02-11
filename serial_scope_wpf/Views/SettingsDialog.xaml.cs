using System.Windows;
using Microsoft.Win32;
using serial_scope_wpf.ViewModels;

namespace serial_scope_wpf.Views
{
    /// <summary>
    /// 设置对话框
    /// </summary>
    public partial class SettingsDialog : Window
    {
        public SettingsDialog()
        {
            InitializeComponent();
            var viewModel = new SettingsViewModel();
            viewModel.RequestClose += () => Close();
            DataContext = viewModel;
        }
    }
}