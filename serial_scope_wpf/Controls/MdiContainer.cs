using serial_scope_wpf.ViewModels;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace serial_scope_wpf.Controls
{
    /// <summary>
    /// MDI 容器控件
    /// 承载多个 MdiChildWindow 子窗口，提供 Cascade / TileH / TileV / Maximize 布局
    /// 子窗口可自由拖拽移动和调整大小
    /// </summary>
    public class MdiContainer : UserControl
    {
        private Canvas _canvas = null!;
        private readonly Dictionary<string, MdiChildWindow> _childWindows = new();

        // ── 依赖属性 ──

        /// <summary>面板 ViewModel 集合</summary>
        public static readonly DependencyProperty PanelsProperty =
            DependencyProperty.Register(nameof(Panels), typeof(ObservableCollection<DockPanelViewModel>),
                typeof(MdiContainer), new PropertyMetadata(null, OnPanelsChanged));

        /// <summary>布局模式 (Cascade/TileH/TileV/Maximize)</summary>
        public static readonly DependencyProperty LayoutModeProperty =
            DependencyProperty.Register(nameof(LayoutMode), typeof(string),
                typeof(MdiContainer), new PropertyMetadata("Cascade", OnLayoutModeChanged));

        /// <summary>View 工厂：根据 PanelId 创建对应的 View</summary>
        public static readonly DependencyProperty ViewFactoryProperty =
            DependencyProperty.Register(nameof(ViewFactory), typeof(Func<string, FrameworkElement>),
                typeof(MdiContainer), new PropertyMetadata(null));

        public ObservableCollection<DockPanelViewModel> Panels
        {
            get => (ObservableCollection<DockPanelViewModel>)GetValue(PanelsProperty);
            set => SetValue(PanelsProperty, value);
        }

        public string LayoutMode
        {
            get => (string)GetValue(LayoutModeProperty);
            set => SetValue(LayoutModeProperty, value);
        }

        public Func<string, FrameworkElement>? ViewFactory
        {
            get => (Func<string, FrameworkElement>?)GetValue(ViewFactoryProperty);
            set => SetValue(ViewFactoryProperty, value);
        }

        public MdiContainer()
        {
            // 创建 Canvas 容器
            _canvas = new Canvas
            {
                Background = System.Windows.Media.Brushes.Transparent,
                ClipToBounds = true
            };
            Content = _canvas;

            Loaded += (_, _) => InitializeChildren();
            Unloaded += OnUnloaded;
            SizeChanged += (_, _) => OnContainerSizeChanged();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            // 清理事件处理器
            Loaded -= (_, _) => InitializeChildren();
            Unloaded -= OnUnloaded;
            SizeChanged -= (_, _) => OnContainerSizeChanged();

            // 清理 Panels 订阅
            if (Panels != null)
            {
                Panels.CollectionChanged -= OnPanelsCollectionChanged;
                foreach (var p in Panels)
                {
                    p.PropertyChanged -= OnPanelVmChanged;
                }
            }
        }

        // ═══════════════════════════════════════════════════
        //  集合监听
        // ═══════════════════════════════════════════════════

        private static void OnPanelsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not MdiContainer container) return;

            if (e.OldValue is INotifyCollectionChanged oldCol)
                oldCol.CollectionChanged -= container.OnPanelsCollectionChanged;

            if (e.NewValue is INotifyCollectionChanged newCol)
                newCol.CollectionChanged += container.OnPanelsCollectionChanged;

            // 监听每个面板的状态变化
            if (e.NewValue is ObservableCollection<DockPanelViewModel> panels)
            {
                foreach (var p in panels)
                {
                    p.PropertyChanged -= container.OnPanelVmChanged;
                    p.PropertyChanged += container.OnPanelVmChanged;
                }
            }

            if (container.IsLoaded)
                container.InitializeChildren();
        }

        private void OnPanelsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null)
            {
                foreach (DockPanelViewModel p in e.NewItems)
                {
                    p.PropertyChanged -= OnPanelVmChanged;
                    p.PropertyChanged += OnPanelVmChanged;
                }
            }
            InitializeChildren();
        }

        /// <summary>面板 ViewModel 属性变化（主要监听 State）</summary>
        private void OnPanelVmChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(DockPanelViewModel.State)) return;
            if (sender is not DockPanelViewModel vm) return;

            if (!_childWindows.TryGetValue(vm.PanelId, out var child)) return;

            switch (vm.State)
            {
                case Models.PanelState.Closed:
                    child.Visibility = Visibility.Collapsed;
                    break;
                case Models.PanelState.Docked:
                    child.ShowChild();
                    break;
            }
        }

        private static void OnLayoutModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is MdiContainer container && container.IsLoaded)
                container.ArrangeChildren((string)e.NewValue);
        }

        // ═══════════════════════════════════════════════════
        //  子窗口初始化
        // ═══════════════════════════════════════════════════

        /// <summary>初始化所有子窗口</summary>
        private void InitializeChildren()
        {
            if (Panels == null || ViewFactory == null) return;

            foreach (var panelVm in Panels)
            {
                if (_childWindows.ContainsKey(panelVm.PanelId))
                    continue; // 已创建

                // 创建 View
                var view = ViewFactory(panelVm.PanelId);

                // 创建 MDI 子窗口
                var child = new MdiChildWindow
                {
                    Title = panelVm.Title,
                    IconGlyph = panelVm.Icon,
                    DataContext = panelVm,
                    Content = view,
                    Width = 600,
                    Height = 400
                };

                // 点击子窗口激活
                child.MouseLeftButtonDown += (_, _) => child.Activate();

                _childWindows[panelVm.PanelId] = child;
                _canvas.Children.Add(child);
            }

            // 初始排列
            ArrangeChildren(LayoutMode);
        }

        // ═══════════════════════════════════════════════════
        //  布局排列
        // ═══════════════════════════════════════════════════

        /// <summary>按指定模式排列所有可见子窗口</summary>
        public void ArrangeChildren(string mode)
        {
            var visible = _childWindows.Values
                .Where(c => c.Visibility == Visibility.Visible)
                .ToList();

            if (visible.Count == 0) return;

            // 先取消所有最大化和最小化
            foreach (var c in visible)
            {
                c.IsMaximized = false;
                c.IsMinimized = false;
                // 确保内容可见
                c.ShowChild();
            }

            switch (mode)
            {
                case "Cascade":
                    ArrangeCascade(visible);
                    break;
                case "TileH":
                    ArrangeTileHorizontal(visible);
                    break;
                case "TileV":
                    ArrangeTileVertical(visible);
                    break;
                case "Maximize":
                    ArrangeMaximizeActive(visible);
                    break;
                case "DataControl":
                    ArrangeDataControlLayout(visible);
                    break;
                default:
                    ArrangeCascade(visible);
                    break;
            }
        }

        /// <summary>Cascade：层叠排列，标题栏可见，每个偏移 30px</summary>
        private void ArrangeCascade(List<MdiChildWindow> children)
        {
            double containerW = _canvas.ActualWidth;
            double containerH = _canvas.ActualHeight;
            if (containerW <= 0 || containerH <= 0) return;

            // 子窗口默认大小：容器的 70%
            double childW = Math.Max(300, containerW * 0.7);
            double childH = Math.Max(200, containerH * 0.7);
            double offsetStep = 30;

            for (int i = 0; i < children.Count; i++)
            {
                var child = children[i];
                double left = offsetStep * i;
                double top = offsetStep * i;

                // 防止超出容器
                if (left + childW > containerW) left = Math.Max(0, containerW - childW);
                if (top + childH > containerH) top = Math.Max(0, containerH - childH);

                child.Width = childW;
                child.Height = childH;
                Canvas.SetLeft(child, left);
                Canvas.SetTop(child, top);
                Panel.SetZIndex(child, i);
            }

            // 激活最后一个
            children.Last().Activate();
        }

        /// <summary>Tile Horizontally：左右等分排列</summary>
        private void ArrangeTileHorizontal(List<MdiChildWindow> children)
        {
            double containerW = _canvas.ActualWidth;
            double containerH = _canvas.ActualHeight;
            if (containerW <= 0 || containerH <= 0) return;

            double childW = containerW / children.Count;

            for (int i = 0; i < children.Count; i++)
            {
                var child = children[i];
                child.Width = childW;
                child.Height = containerH;
                Canvas.SetLeft(child, childW * i);
                Canvas.SetTop(child, 0);
                Panel.SetZIndex(child, i);
            }
        }

        /// <summary>Tile Vertically：上下等分排列</summary>
        private void ArrangeTileVertical(List<MdiChildWindow> children)
        {
            double containerW = _canvas.ActualWidth;
            double containerH = _canvas.ActualHeight;
            if (containerW <= 0 || containerH <= 0) return;

            double childH = containerH / children.Count;

            for (int i = 0; i < children.Count; i++)
            {
                var child = children[i];
                child.Width = containerW;
                child.Height = childH;
                Canvas.SetLeft(child, 0);
                Canvas.SetTop(child, childH * i);
                Panel.SetZIndex(child, i);
            }
        }

        /// <summary>Maximize：激活的子窗口最大化占满容器</summary>
        private void ArrangeMaximizeActive(List<MdiChildWindow> children)
        {
            // 找到最上层的活动窗口，没有就用最后一个
            var active = children.FirstOrDefault(c => c.IsActiveChild) ?? children.Last();

            foreach (var child in children)
            {
                if (child == active)
                {
                    child.Width = _canvas.ActualWidth;
                    child.Height = _canvas.ActualHeight;
                    Canvas.SetLeft(child, 0);
                    Canvas.SetTop(child, 0);
                    child.IsMaximized = true;
                    Panel.SetZIndex(child, 999);
                    child.Activate();
                }
                else
                {
                    // 其他窗口隐藏到后面
                    Panel.SetZIndex(child, 0);
                }
            }
        }

        /// <summary>DataControl：数据展示区(左) + 控制面板(右)布局</summary>
        private void ArrangeDataControlLayout(List<MdiChildWindow> children)
        {
            double containerW = _canvas.ActualWidth;
            double containerH = _canvas.ActualHeight;
            if (containerW <= 0 || containerH <= 0 || children.Count != 3) return;

            // 按面板ID排序：确保Plot, Trace, SendReplay的顺序
            var ordered = children.OrderBy(c =>
            {
                var panelVm = c.DataContext as DockPanelViewModel;
                return panelVm?.PanelId switch
                {
                    "Plot" => 0,
                    "Trace" => 1,
                    "SendReplay" => 2,
                    _ => 3
                };
            }).ToList();

            // 左半部分：Plot和Trace上下平分 (5.0/10宽度)
            double leftWidth = containerW * (5.0 / 10.0);
            double leftHeight = containerH * 0.5;

            // Plot - 左上
            if (ordered.Count > 0)
            {
                ordered[0].Width = leftWidth;
                ordered[0].Height = leftHeight;
                Canvas.SetLeft(ordered[0], 0);
                Canvas.SetTop(ordered[0], 0);
                Panel.SetZIndex(ordered[0], 0);
            }

            // Trace - 左下
            if (ordered.Count > 1)
            {
                ordered[1].Width = leftWidth;
                ordered[1].Height = leftHeight;
                Canvas.SetLeft(ordered[1], 0);
                Canvas.SetTop(ordered[1], leftHeight);
                Panel.SetZIndex(ordered[1], 1);
            }

            // 右半部分：SendReplay占满右边 (5.0/10宽度)
            double rightWidth = containerW * (5.0 / 10.0);
            if (ordered.Count > 2)
            {
                ordered[2].Width = rightWidth;
                ordered[2].Height = containerH;
                Canvas.SetLeft(ordered[2], leftWidth);
                Canvas.SetTop(ordered[2], 0);
                Panel.SetZIndex(ordered[2], 2);
            }
        }
        private void OnContainerSizeChanged()
        {
            foreach (var child in _childWindows.Values)
            {
                child.FitToContainer();
            }
            // 重新排列最小化窗口位置（底部左侧）
            ArrangeMinimizedWindows();
        }

        /// <summary>
        /// 将所有最小化的子窗口排列在容器底部左侧
        /// 从左到右依次排列，每个宽 200px，高 TitleBarHeight(26px)
        /// </summary>
        public void ArrangeMinimizedWindows()
        {
            double containerH = _canvas.ActualHeight;
            double containerW = _canvas.ActualWidth;
            if (containerH <= 0 || containerW <= 0) return;

            const double minWidth = 200;
            const double titleBarHeight = 26; // MdiChildWindow.TitleBarHeight
            const double gap = 2; // 最小化窗口之间的间隔

            // 找到所有最小化的可见子窗口
            var minimized = _childWindows.Values
                .Where(c => c.IsMinimized && c.Visibility == Visibility.Visible)
                .ToList();

            double x = 0;
            double y = containerH - titleBarHeight;

            for (int i = 0; i < minimized.Count; i++)
            {
                var child = minimized[i];

                // 换行：如果超出容器宽度，上移一行
                if (x + minWidth > containerW && i > 0)
                {
                    x = 0;
                    y -= (titleBarHeight + gap);
                }

                Canvas.SetLeft(child, x);
                Canvas.SetTop(child, y);

                x += minWidth + gap;
            }
        }

        /// <summary>显示指定面板（关闭后重新打开）</summary>
        public void ShowPanel(string panelId)
        {
            if (_childWindows.TryGetValue(panelId, out var child))
            {
                child.ShowChild();
            }
        }

        /// <summary>显示所有面板</summary>
        public void ShowAllPanels()
        {
            foreach (var child in _childWindows.Values)
            {
                child.ShowChild();
            }
            ArrangeChildren(LayoutMode);
        }
    }
}
