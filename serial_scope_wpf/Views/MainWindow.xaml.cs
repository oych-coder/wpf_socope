using System.ComponentModel;
using System.Windows;
using serial_scope_wpf.ViewModels;

namespace serial_scope_wpf.Views
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            // 默认全屏启动
            WindowState = WindowState.Maximized;
            var vm = new MainViewModel();
            DataContext = vm;

            // 设置 View 工厂：根据 PanelId 创建对应的 View，并绑定 DataContext
            MdiHost.ViewFactory = panelId => CreateViewForPanel(panelId, vm);
        }

        /// <summary>
        /// 根据面板 ID 创建对应的 View 实例
        /// 每个 View 的 DataContext 绑定到对应的子 ViewModel
        /// </summary>
        private static FrameworkElement CreateViewForPanel(string panelId, MainViewModel vm)
        {
            return panelId switch
            {
                "Plot" => new PlotView { DataContext = vm.PlotViewModel },
                "Trace" => new TraceView { DataContext = vm.TraceViewModel },
                "SendReplay" => new SendReplayView { DataContext = vm.SendReplayViewModel },
                _ => new System.Windows.Controls.TextBlock { Text = $"未知面板: {panelId}" }
            };
        }

        /// <summary>窗口关闭时清理</summary>
        private void MainWindow_Closing(object? sender, CancelEventArgs e)
        {
            // 清理ViewModel资源
            if (DataContext is MainViewModel vm)
            {
                vm.Dispose();
            }
        }
    }
}
