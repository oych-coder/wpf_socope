using serial_scope_wpf.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace serial_scope_wpf.Controls
{
    /// <summary>
    /// MDI 子窗口控件
    /// 在 Canvas 内可自由拖拽移动、调整大小
    /// 标题栏含：图标 + 标题 + 最小化 + 最大化/还原 + 关闭
    /// 支持 8 方向缩放（四边 + 四角）
    /// </summary>
    public class MdiChildWindow : ContentControl
    {
        // ── 拖拽/缩放状态 ──
        private bool _isDragging;
        private bool _isResizing;
        private Point _dragStart;
        private double _dragStartLeft;
        private double _dragStartTop;
        private double _resizeStartWidth;
        private double _resizeStartHeight;
        private double _resizeStartLeft;
        private double _resizeStartTop;
        private ResizeDirection _resizeDir;

        // ── 还原前的尺寸/位置 ──
        private double _restoreLeft;
        private double _restoreTop;
        private double _restoreWidth;
        private double _restoreHeight;

        // ── 最小尺寸 ──
        private const double MinChildWidth = 200;
        private const double MinChildHeight = 120;
        private const double TitleBarHeight = 26;
        private const double ResizeGripSize = 5;

        /// <summary>缩放方向枚举</summary>
        private enum ResizeDirection
        {
            None, Left, Right, Top, Bottom,
            TopLeft, TopRight, BottomLeft, BottomRight
        }

        static MdiChildWindow()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(MdiChildWindow),
                new FrameworkPropertyMetadata(typeof(MdiChildWindow)));
        }

        public MdiChildWindow()
        {
            Loaded += (_, _) => UpdateVisualState();
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            // 移除所有事件处理器以防止内存泄漏
            Loaded -= (_, _) => UpdateVisualState();
            Unloaded -= OnUnloaded;

            if (_titleBar != null)
            {
                _titleBar.MouseLeftButtonDown -= TitleBar_MouseLeftButtonDown;
                _titleBar.MouseMove -= TitleBar_MouseMove;
                _titleBar.MouseLeftButtonUp -= TitleBar_MouseLeftButtonUp;
            }

            if (_minimizeBtn != null) _minimizeBtn.Click -= (_, _) => ToggleMinimize();
            if (_maximizeBtn != null) _maximizeBtn.Click -= (_, _) => ToggleMaxRestore();
            if (_closeBtn != null) _closeBtn.Click -= (_, _) => CloseChild();

            MouseMove -= OnMouseMoveForResize;
            MouseLeftButtonDown -= OnMouseDownForResize;
            MouseLeftButtonUp -= OnMouseUpForResize;
        }

        // ── 依赖属性 ──

        /// <summary>窗口标题</summary>
        public static readonly DependencyProperty TitleProperty =
            DependencyProperty.Register(nameof(Title), typeof(string), typeof(MdiChildWindow),
                new PropertyMetadata("Untitled"));

        /// <summary>窗口图标字符</summary>
        public static readonly DependencyProperty IconGlyphProperty =
            DependencyProperty.Register(nameof(IconGlyph), typeof(string), typeof(MdiChildWindow),
                new PropertyMetadata(""));

        /// <summary>是否最大化</summary>
        public static readonly DependencyProperty IsMaximizedProperty =
            DependencyProperty.Register(nameof(IsMaximized), typeof(bool), typeof(MdiChildWindow),
                new PropertyMetadata(false, OnIsMaximizedChanged));

        /// <summary>是否最小化</summary>
        public static readonly DependencyProperty IsMinimizedProperty =
            DependencyProperty.Register(nameof(IsMinimized), typeof(bool), typeof(MdiChildWindow),
                new PropertyMetadata(false));

        /// <summary>是否处于活动状态（置顶高亮）</summary>
        public static readonly DependencyProperty IsActiveChildProperty =
            DependencyProperty.Register(nameof(IsActiveChild), typeof(bool), typeof(MdiChildWindow),
                new PropertyMetadata(false));

        public string Title
        {
            get => (string)GetValue(TitleProperty);
            set => SetValue(TitleProperty, value);
        }

        public string IconGlyph
        {
            get => (string)GetValue(IconGlyphProperty);
            set => SetValue(IconGlyphProperty, value);
        }

        public bool IsMaximized
        {
            get => (bool)GetValue(IsMaximizedProperty);
            set => SetValue(IsMaximizedProperty, value);
        }

        public bool IsMinimized
        {
            get => (bool)GetValue(IsMinimizedProperty);
            set => SetValue(IsMinimizedProperty, value);
        }

        public bool IsActiveChild
        {
            get => (bool)GetValue(IsActiveChildProperty);
            set => SetValue(IsActiveChildProperty, value);
        }

        // ── 模板部件 ──
        private Border? _titleBar;
        private Button? _minimizeBtn;
        private Button? _maximizeBtn;
        private Button? _closeBtn;
        private Border? _contentBorder;

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            _titleBar = GetTemplateChild("PART_TitleBar") as Border;
            _minimizeBtn = GetTemplateChild("PART_MinimizeButton") as Button;
            _maximizeBtn = GetTemplateChild("PART_MaximizeButton") as Button;
            _closeBtn = GetTemplateChild("PART_CloseButton") as Button;
            _contentBorder = GetTemplateChild("PART_ContentBorder") as Border;

            if (_titleBar != null)
            {
                _titleBar.MouseLeftButtonDown += TitleBar_MouseLeftButtonDown;
                _titleBar.MouseMove += TitleBar_MouseMove;
                _titleBar.MouseLeftButtonUp += TitleBar_MouseLeftButtonUp;
            }

            if (_minimizeBtn != null) _minimizeBtn.Click += (_, _) => ToggleMinimize();
            if (_maximizeBtn != null) _maximizeBtn.Click += (_, _) => ToggleMaxRestore();
            if (_closeBtn != null) _closeBtn.Click += (_, _) => CloseChild();

            // 边框缩放事件
            MouseMove += OnMouseMoveForResize;
            MouseLeftButtonDown += OnMouseDownForResize;
            MouseLeftButtonUp += OnMouseUpForResize;

            UpdateVisualState();
        }

        // ═══════════════════════════════════════════════════
        //  标题栏拖拽移动
        // ═══════════════════════════════════════════════════

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                // 双击标题栏 → 切换最大化/还原
                ToggleMaxRestore();
                return;
            }

            if (IsMaximized) return; // 最大化时不能拖动

            Activate();
            _isDragging = true;
            _dragStart = e.GetPosition(Parent as Canvas);
            _dragStartLeft = Canvas.GetLeft(this);
            _dragStartTop = Canvas.GetTop(this);
            if (double.IsNaN(_dragStartLeft)) _dragStartLeft = 0;
            if (double.IsNaN(_dragStartTop)) _dragStartTop = 0;
            _titleBar?.CaptureMouse();
            e.Handled = true;
        }

        private void TitleBar_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging) return;
            var pos = e.GetPosition(Parent as Canvas);
            var newLeft = _dragStartLeft + (pos.X - _dragStart.X);
            var newTop = _dragStartTop + (pos.Y - _dragStart.Y);
            Canvas.SetLeft(this, Math.Max(0, newLeft));
            Canvas.SetTop(this, Math.Max(0, newTop));
        }

        private void TitleBar_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_isDragging)
            {
                _isDragging = false;
                _titleBar?.ReleaseMouseCapture();
            }
        }

        // ═══════════════════════════════════════════════════
        //  边框 8 方向缩放
        // ═══════════════════════════════════════════════════

        private void OnMouseMoveForResize(object sender, MouseEventArgs e)
        {
            if (IsMaximized || IsMinimized) { Cursor = Cursors.Arrow; return; }

            if (_isResizing)
            {
                DoResize(e);
                return;
            }

            // 设置光标
            var dir = GetResizeDirection(e);
            Cursor = dir switch
            {
                ResizeDirection.Left or ResizeDirection.Right => Cursors.SizeWE,
                ResizeDirection.Top or ResizeDirection.Bottom => Cursors.SizeNS,
                ResizeDirection.TopLeft or ResizeDirection.BottomRight => Cursors.SizeNWSE,
                ResizeDirection.TopRight or ResizeDirection.BottomLeft => Cursors.SizeNESW,
                _ => Cursors.Arrow
            };
        }

        private void OnMouseDownForResize(object sender, MouseButtonEventArgs e)
        {
            if (IsMaximized || IsMinimized) return;

            var dir = GetResizeDirection(e);
            if (dir == ResizeDirection.None) return;

            Activate();
            _isResizing = true;
            _resizeDir = dir;
            _dragStart = e.GetPosition(Parent as Canvas);
            _resizeStartWidth = ActualWidth;
            _resizeStartHeight = ActualHeight;
            _resizeStartLeft = Canvas.GetLeft(this);
            _resizeStartTop = Canvas.GetTop(this);
            if (double.IsNaN(_resizeStartLeft)) _resizeStartLeft = 0;
            if (double.IsNaN(_resizeStartTop)) _resizeStartTop = 0;
            CaptureMouse();
            e.Handled = true;
        }

        private void OnMouseUpForResize(object sender, MouseButtonEventArgs e)
        {
            if (_isResizing)
            {
                _isResizing = false;
                ReleaseMouseCapture();
            }
        }

        private ResizeDirection GetResizeDirection(MouseEventArgs e)
        {
            var pos = e.GetPosition(this);
            var w = ActualWidth;
            var h = ActualHeight;
            var g = ResizeGripSize;

            bool left = pos.X < g;
            bool right = pos.X > w - g;
            bool top = pos.Y < g;
            bool bottom = pos.Y > h - g;

            if (top && left) return ResizeDirection.TopLeft;
            if (top && right) return ResizeDirection.TopRight;
            if (bottom && left) return ResizeDirection.BottomLeft;
            if (bottom && right) return ResizeDirection.BottomRight;
            if (left) return ResizeDirection.Left;
            if (right) return ResizeDirection.Right;
            if (top) return ResizeDirection.Top;
            if (bottom) return ResizeDirection.Bottom;
            return ResizeDirection.None;
        }

        private void DoResize(MouseEventArgs e)
        {
            var pos = e.GetPosition(Parent as Canvas);
            var dx = pos.X - _dragStart.X;
            var dy = pos.Y - _dragStart.Y;

            double newW = _resizeStartWidth, newH = _resizeStartHeight;
            double newL = _resizeStartLeft, newT = _resizeStartTop;

            // 右边/下边拉伸
            if (_resizeDir is ResizeDirection.Right or ResizeDirection.TopRight or ResizeDirection.BottomRight)
                newW = Math.Max(MinChildWidth, _resizeStartWidth + dx);
            if (_resizeDir is ResizeDirection.Bottom or ResizeDirection.BottomLeft or ResizeDirection.BottomRight)
                newH = Math.Max(MinChildHeight, _resizeStartHeight + dy);

            // 左边/上边拉伸（反向）
            if (_resizeDir is ResizeDirection.Left or ResizeDirection.TopLeft or ResizeDirection.BottomLeft)
            {
                newW = Math.Max(MinChildWidth, _resizeStartWidth - dx);
                newL = _resizeStartLeft + (_resizeStartWidth - newW);
            }
            if (_resizeDir is ResizeDirection.Top or ResizeDirection.TopLeft or ResizeDirection.TopRight)
            {
                newH = Math.Max(MinChildHeight, _resizeStartHeight - dy);
                newT = _resizeStartTop + (_resizeStartHeight - newH);
            }

            Width = newW;
            Height = newH;
            Canvas.SetLeft(this, Math.Max(0, newL));
            Canvas.SetTop(this, Math.Max(0, newT));
        }

        // ═══════════════════════════════════════════════════
        //  窗口操作
        // ═══════════════════════════════════════════════════

        /// <summary>激活此子窗口（置顶 + 高亮标题栏）</summary>
        public void Activate()
        {
            if (Parent is Canvas canvas)
            {
                // 取消其他子窗口的活动状态
                foreach (var child in canvas.Children.OfType<MdiChildWindow>())
                {
                    child.IsActiveChild = false;
                }
                IsActiveChild = true;

                // 置顶（最高 ZIndex）
                var maxZ = canvas.Children.OfType<MdiChildWindow>()
                    .Select(c => Panel.GetZIndex(c)).DefaultIfEmpty(0).Max();
                Panel.SetZIndex(this, maxZ + 1);
            }
        }

        /// <summary>最小化/还原切换</summary>
        private void ToggleMinimize()
        {
            if (IsMinimized)
            {
                // 还原：恢复大小和位置
                IsMinimized = false;
                Width = _restoreWidth;
                Height = _restoreHeight;
                Canvas.SetLeft(this, _restoreLeft);
                Canvas.SetTop(this, _restoreTop);
                if (_contentBorder != null) _contentBorder.Visibility = Visibility.Visible;
            }
            else
            {
                // 记住当前位置和大小
                if (!IsMaximized)
                {
                    _restoreLeft = Canvas.GetLeft(this);
                    _restoreTop = Canvas.GetTop(this);
                    if (double.IsNaN(_restoreLeft)) _restoreLeft = 0;
                    if (double.IsNaN(_restoreTop)) _restoreTop = 0;
                    _restoreWidth = ActualWidth;
                    _restoreHeight = ActualHeight;
                }
                IsMinimized = true;
                IsMaximized = false;
                // 仅显示标题栏
                Width = 200;
                Height = TitleBarHeight;
                if (_contentBorder != null) _contentBorder.Visibility = Visibility.Collapsed;
            }
            UpdateVisualState();

            // 通知父容器重新排列最小化窗口
            if (Parent is Canvas canvas && canvas.Parent is MdiContainer container)
            {
                container.ArrangeMinimizedWindows();
            }
        }

        /// <summary>最大化/还原切换（公共方法，供外部调用）</summary>
        public void ToggleMaxRestore()
        {
            if (IsMinimized)
            {
                // 从最小化恢复
                IsMinimized = false;
                if (_contentBorder != null) _contentBorder.Visibility = Visibility.Visible;
            }

            if (IsMaximized)
            {
                // 还原
                IsMaximized = false;
                Width = _restoreWidth;
                Height = _restoreHeight;
                Canvas.SetLeft(this, _restoreLeft);
                Canvas.SetTop(this, _restoreTop);
            }
            else
            {
                // 记住当前位置和大小
                _restoreLeft = Canvas.GetLeft(this);
                _restoreTop = Canvas.GetTop(this);
                _restoreWidth = ActualWidth;
                _restoreHeight = ActualHeight;
                if (double.IsNaN(_restoreLeft)) _restoreLeft = 0;
                if (double.IsNaN(_restoreTop)) _restoreTop = 0;

                // 最大化：占满 Canvas
                IsMaximized = true;
                Canvas.SetLeft(this, 0);
                Canvas.SetTop(this, 0);
                if (Parent is Canvas canvas)
                {
                    Width = canvas.ActualWidth;
                    Height = canvas.ActualHeight;
                }
            }
            UpdateVisualState();
        }

        /// <summary>关闭子窗口</summary>
        private void CloseChild()
        {
            Visibility = Visibility.Collapsed;
            // 通知 ViewModel
            if (DataContext is DockPanelViewModel vm)
            {
                vm.State = Models.PanelState.Closed;
            }
        }

        /// <summary>显示子窗口（关闭后重新打开）</summary>
        public void ShowChild()
        {
            Visibility = Visibility.Visible;
            IsMinimized = false;
            IsMaximized = false;
            if (_contentBorder != null) _contentBorder.Visibility = Visibility.Visible;
            UpdateVisualState();
            Activate();
        }

        private static void OnIsMaximizedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is MdiChildWindow child) child.UpdateVisualState();
        }

        private void UpdateVisualState()
        {
            // 更新最大化/还原按钮的 ToolTip（视觉交由 Style 控制）
        }

        /// <summary>重新调整大小以适应容器（最大化时用）</summary>
        public void FitToContainer()
        {
            if (IsMaximized && Parent is Canvas canvas)
            {
                Width = canvas.ActualWidth;
                Height = canvas.ActualHeight;
                Canvas.SetLeft(this, 0);
                Canvas.SetTop(this, 0);
            }
        }
    }
}
