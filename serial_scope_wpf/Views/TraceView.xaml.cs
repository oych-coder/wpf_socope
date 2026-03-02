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
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is TraceViewModel vm)
            {
                // 注入滚动到底部的委托，实现 ViewModel → Control 的方法调用桥接
                vm.ScrollToEndAction = () => ScrollToLatestItem();
                vm.ScrollToTopAction = () => ScrollToFirstItem();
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

            // 检测用户是否手动滚动（垂直方向有变化且不是微小变化）
            if (Math.Abs(e.VerticalChange) > 1)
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

        /// <summary>滚动到最新条目</summary>
        private void ScrollToLatestItem()
        {
            if (TraceListView.Items.Count > 0)
            {
                _isProgrammaticScroll = true; // 标记为程序滚动
                var lastItem = TraceListView.Items[TraceListView.Items.Count - 1];
                TraceListView.ScrollIntoView(lastItem);
                _isProgrammaticScroll = false; // 重置标记
            }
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
    }
}
