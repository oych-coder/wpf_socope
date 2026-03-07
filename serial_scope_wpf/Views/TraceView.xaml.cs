using serial_scope_wpf.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace serial_scope_wpf.Views
{
    public partial class TraceView : UserControl
    {
        private ScrollViewer? _scrollViewer;
        private bool _isProgrammaticScroll = false; // 标记是否为程序滚动

        public TraceView()
        {
            InitializeComponent();

            // DataContext 设置后，将 ViewModel 的 Action 委托桥接到控件方法
            DataContextChanged += OnDataContextChanged;

            // ListView加载完成后设置滚动监听
            TraceListView.Loaded += OnTraceListViewLoaded;
            TraceListView.Unloaded += OnTraceListViewUnloaded;
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is TraceViewModel vm)
            {
                // 注入滚动到底部的委托，实现 ViewModel → Control 的方法调用桥接
                vm.ScrollToEndAction = () => ScrollToLatestItem();
                vm.ScrollToTopAction = () => ScrollToFirstItem();
                vm.ForceUIRefreshAction = () => ForceUIRefresh();
            }
        }

        private void OnTraceListViewLoaded(object sender, RoutedEventArgs e)
        {
            // 找到ListView内部的ScrollViewer
            _scrollViewer = FindScrollViewer(TraceListView);
            if (_scrollViewer != null)
            {
                _scrollViewer.ScrollChanged += OnScrollChanged;
            }
        }

        private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (DataContext is not TraceViewModel vm || _isProgrammaticScroll)
                return;

            // 检测用户是否手动滚动：
            //   条件1：垂直方向有明显位移（>1px）
            //   条件2：ExtentHeight 没变（排除行内容高度变化导致的被动滚动）
            //   条件3：ViewportHeight 没变（排除窗口大小调整）
            // Fix 9：Ring 满杯后 AbsorbFrom 修改 ByteItems 可能触发行高变化 → ExtentHeightChange≠0
            //         此时不应判定为用户手动滚动，否则 UserHasScrolled=true 后 ScrollToEnd 永远不触发
            bool isContentDrivenScroll = Math.Abs(e.ExtentHeightChange) > 0.5
                                      || Math.Abs(e.ViewportHeightChange) > 0.5;
            if (Math.Abs(e.VerticalChange) > 1 && !isContentDrivenScroll)
            {
                vm.UserHasScrolled = true;
            }

            // 检测是否在底部附近（最后10个像素范围内）
            const double bottomThreshold = 10.0;
            bool isNearBottom = _scrollViewer!.VerticalOffset >= _scrollViewer.ScrollableHeight - bottomThreshold;

            // 如果滚动回底部附近，重置用户滚动状态
            if (isNearBottom && vm.UserHasScrolled)
            {
                vm.UserHasScrolled = false;
            }
        }

        /// <summary>
        /// 滚动到最新条目。
        /// Fix 9b：ScrollToEnd() 是异步的，ScrollChanged 在下一个布局帧才触发。
        /// 必须用 Dispatcher.BeginInvoke 延迟清除 _isProgrammaticScroll，
        /// 确保 ScrollChanged 触发时标志仍为 true，防止误判为用户操作。
        /// </summary>
        private void ScrollToLatestItem()
        {
            if (_scrollViewer != null)
            {
                _isProgrammaticScroll = true;
                _scrollViewer.ScrollToEnd();
                // 延迟清除：等 ScrollChanged 在下一布局帧触发后再解除标志
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                    () => { _isProgrammaticScroll = false; });
            }
            else if (TraceListView.Items.Count > 0)
            {
                _isProgrammaticScroll = true;
                TraceListView.ScrollIntoView(TraceListView.Items[TraceListView.Items.Count - 1]);
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                    () => { _isProgrammaticScroll = false; });
            }
        }

        /// <summary>强制UI刷新（用于虚拟化ListView的显示更新）</summary>
        private void ForceUIRefresh()
        {
            // 强制ListView重新评估布局和数据绑定
            TraceListView.Items.Refresh();
        }

        /// <summary>滚动到第一条</summary>
        private void ScrollToFirstItem()
        {
            if (TraceListView.Items.Count > 0)
            {
                _isProgrammaticScroll = true;
                var firstItem = TraceListView.Items[0];
                TraceListView.ScrollIntoView(firstItem);
                _isProgrammaticScroll = false;
            }
        }

        private void OnBlockSliderMouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (DataContext is TraceViewModel vm)
            {
                vm.CommitPendingBlockIndex();
            }
        }

        /// <summary>递归查找ScrollViewer</summary>
        private ScrollViewer? FindScrollViewer(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is ScrollViewer scrollViewer)
                {
                    return scrollViewer;
                }

                var result = FindScrollViewer(child);
                if (result != null)
                {
                    return result;
                }
            }
            return null;
        }

        private void OnTraceListViewUnloaded(object sender, RoutedEventArgs e)
        {
            // 清理 ScrollChanged 事件订阅，防止内存泄漏
            if (_scrollViewer != null)
            {
                _scrollViewer.ScrollChanged -= OnScrollChanged;
                _scrollViewer = null;
            }
        }
    }
}
