using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace serial_scope_wpf.Controls
{
    /// <summary>
    /// 可停靠面板控件
    /// 提供标题栏（含最小化/还原/最大化/关闭按钮）和内容区
    /// 标题栏可拖拽（双击标题栏切换最大化/还原）
    /// </summary>
    public partial class DockablePanel : UserControl
    {
        /// <summary>面板实际内容（由外部传入的 View）</summary>
        public static readonly DependencyProperty PanelContentProperty =
            DependencyProperty.Register(
                nameof(PanelContent),
                typeof(object),
                typeof(DockablePanel),
                new PropertyMetadata(null));

        /// <summary>面板内容</summary>
        public object? PanelContent
        {
            get => GetValue(PanelContentProperty);
            set => SetValue(PanelContentProperty, value);
        }

        public DockablePanel()
        {
            InitializeComponent();
        }

        /// <summary>标题栏双击切换最大化/还原</summary>
        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                // 双击标题栏 → 切换最大化/还原
                if (DataContext is ViewModels.DockPanelViewModel vm)
                {
                    vm.ToggleMaxRestoreCommand.Execute(null);
                }
            }
        }
    }
}
