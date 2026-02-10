using System.Windows;
using System.Windows.Input;

namespace serial_scope_wpf.Views
{
    /// <summary>
    /// 浮动面板窗口
    /// 无边框窗口，可拖拽移动，可调整大小
    /// DataContext 绑定到 DockPanelViewModel
    /// </summary>
    public partial class FloatingPanelWindow : Window
    {
        public FloatingPanelWindow()
        {
            InitializeComponent();
        }

        /// <summary>设置浮动窗口的内容</summary>
        public void SetContent(UIElement content)
        {
            FloatContent.Content = content;
        }

        /// <summary>取出浮动窗口的内容（停靠回主窗口时使用）</summary>
        public UIElement? RemoveContent()
        {
            var content = FloatContent.Content as UIElement;
            FloatContent.Content = null;
            return content;
        }

        /// <summary>标题栏拖拽移动</summary>
        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                // 双击标题栏 → 停靠回主窗口
                if (DataContext is ViewModels.DockPanelViewModel vm)
                {
                    vm.DockCommand.Execute(null);
                }
            }
            else
            {
                DragMove();
            }
        }
    }
}
