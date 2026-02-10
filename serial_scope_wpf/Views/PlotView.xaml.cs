using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using serial_scope_wpf.Controls;
using serial_scope_wpf.ViewModels;

namespace serial_scope_wpf.Views
{
    public partial class PlotView : UserControl
    {
        public PlotView()
        {
            InitializeComponent();

            // DataContext 设置后，将 ViewModel 的 Action 委托桥接到控件方法
            DataContextChanged += OnDataContextChanged;
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is PlotViewModel vm)
            {
                // 注入控件操作委托，实现 ViewModel → Control 的方法调用桥接
                vm.ScrollToStartAction = () => PlotControl.ScrollToStart();
                vm.ScrollLeftAction = () => PlotControl.ScrollLeft();
                vm.ScrollRightAction = () => PlotControl.ScrollRight();
                vm.ScrollToEndAction = () => PlotControl.ScrollToEnd();
                vm.AutoFitAction = () => PlotControl.AutoFitAll();
                vm.ToggleMaximizeAction = () => FindParentMdiChildWindow()?.ToggleMaxRestore();
            }
        }

        /// <summary>向上查找父级 MdiChildWindow（用于放大/还原操作）</summary>
        private MdiChildWindow? FindParentMdiChildWindow()
        {
            DependencyObject? current = this;
            while (current != null)
            {
                if (current is MdiChildWindow mdi) return mdi;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }
    }
}
