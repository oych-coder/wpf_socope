using serial_scope_wpf.Helpers;
using serial_scope_wpf.Models;
using serial_scope_wpf.ViewModels;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace serial_scope_wpf.Controls
{
    /// <summary>
    /// 多通道波形绘制控件（WPF DrawingContext 自绘）
    /// 
    /// 核心特性：
    /// - 多通道上下排列，通道之间仅 1px 细线分隔
    /// - 只有最底部显示 X 轴刻度
    /// - 每个通道左侧统一宽度的 Y 轴刻度
    /// - 未来支持：光标贯穿所有通道、悬停气泡、鼠标缩放/平移
    /// 
    /// 渲染架构：
    /// - 继承 FrameworkElement，重写 OnRender
    /// - WPF DrawingContext 自动走 DirectX GPU 管线
    /// - 50ms 定时器驱动刷新（20fps）
    /// - 数据存储在 RingBuffer，可视范围内降采样后绘制
    /// </summary>
    public sealed class MultiChannelPlotControl : FrameworkElement
    {
        // ═══════════════════════════════════════════════════
        //  常量
        // ═══════════════════════════════════════════════════

        private const double YAxisWidth = 56;         // Y 轴标签区域宽度
        private const double XAxisHeight = 40;        // X 轴刻度区域高度
        private const double TrackPaddingTop = 4;     // 通道内上边距
        private const double TrackPaddingBottom = 4;  // 通道内下边距
        private const double MinTrackHeight = 40;     // 通道最小高度
        private const int MaxDrawPointsPerChannel = 2000; // 每通道最大绘制点数（降采样阈值）

        // ═══════════════════════════════════════════════════
        //  画笔/画刷（预创建 + Freeze 提升性能）
        // ═══════════════════════════════════════════════════

        private readonly Pen _gridPen;
        private readonly Pen _separatorPen;
        private readonly Pen _axisBorderPen;
        private readonly Pen _majorTickPen;       // 大刻度线画笔（深色）
        private readonly Pen _minorTickPen;       // 小刻度线画笔（中灰色）
        private readonly Pen _cursorPen;          // 测量光标画笔（红色）
        private readonly Pen _cursorAPen;         // 差分光标A画笔（蓝色）
        private readonly Pen _cursorBPen;         // 差分光标B画笔（绿色）
        private readonly Brush _bgBrush;
        private readonly Brush _yAxisBgBrush;
        private readonly Brush _xAxisBgBrush;
        private readonly Brush _tickLabelBrush;
        private readonly Typeface _labelTypeface;
        private readonly Typeface _monoTypeface;

        // ═══════════════════════════════════════════════════
        //  数据
        // ═══════════════════════════════════════════════════

        private readonly List<PlotChannel> _channels = new();
        private readonly DispatcherTimer _refreshTimer;

        // Fix 8b：脏标志——有新数据/交互时置 true，定时器 Tick 仅在 dirty 时刷新
        private volatile bool _renderDirty = true;

        // ═══════════════════════════════════════════════════
        //  视图状态
        // ═══════════════════════════════════════════════════

        private double _viewXMin;    // 可视范围 X 轴最小值（秒）
        private double _viewXMax = 10.0; // 可视范围 X 轴最大值（秒）
        private bool _isAutoScroll = true; // 是否自动跟随最新数据
        private bool _cursorJustCentered; // 标记光标刚刚被居中，防止被自动调整
        private bool _showGrid = true;

        // ═══════════════════════════════════════════════════
        //  鼠标交互状态
        // ═══════════════════════════════════════════════════

        /// <summary>拖拽操作类型</summary>
        private enum DragMode { None, PanX, PanY, Cursor, CursorA, CursorB }

        private DragMode _dragMode = DragMode.None;
        private Point _dragStart;                  // 拖拽起始点（屏幕坐标）
        private double _dragStartXMin;             // 拖拽起始时的 X 轴范围
        private double _dragStartXMax;
        private double _dragStartYMin;             // 拖拽起始时的 Y 轴范围（Y轴拖拽）
        private double _dragStartYMax;
        private int _dragChannelIndex = -1;        // 正在拖拽 Y 轴的通道索引
        private double _dragStartCursorPos;        // 拖拽起始时光标位置

        // ── 缓存的布局信息（供鼠标事件使用） ──
        private double _cachedPlotLeft;
        private double _cachedPlotRight;
        private double _cachedPlotTop;
        private double _cachedPlotBottom;
        private double _cachedTrackHeight;
        private int _cachedVisibleCount;
        private List<PlotChannel>? _cachedVisibleChannels;

        // 可视范围数据片段缓存（按通道）
        private readonly Dictionary<PlotChannel, VisibleSegmentCache> _visibleSegmentCache = new();
        private const double ViewCacheMarginRatio = 0.25;

        private sealed class VisibleSegmentCache
        {
            public RingBuffer<float>? TimeData { get; set; }
            public RingBuffer<float>? ValueData { get; set; }
            public double CacheMin { get; set; }
            public double CacheMax { get; set; }
            public int Count { get; set; }
            public int StartIndex { get; set; }
            public int EndIndex { get; set; }
        }

        // ═══════════════════════════════════════════════════
        //  Mock 数据生成
        // ═══════════════════════════════════════════════════
        private double _mockTime;

        // ═══════════════════════════════════════════════════
        //  依赖属性（供 ViewModel 绑定）
        // ═══════════════════════════════════════════════════

        public static readonly DependencyProperty ShowGridProperty =
            DependencyProperty.Register(nameof(ShowGrid), typeof(bool),
                typeof(MultiChannelPlotControl),
                new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender,
                    (d, _) => { if (d is MultiChannelPlotControl c) c._showGrid = (bool)_.NewValue; }));

        public static readonly DependencyProperty IsUpdatingProperty =
            DependencyProperty.Register(nameof(IsUpdating), typeof(bool),
                typeof(MultiChannelPlotControl),
                new PropertyMetadata(true, (d, e) =>
                {
                    if (d is MultiChannelPlotControl c)
                    {
                        // 检查 ViewModel 的暂停状态，如果用户主动暂停，则不启动更新
                        bool isPausedByUser = false;
                        if (c.DataContext is PlotViewModel vm)
                        {
                            isPausedByUser = vm.IsPausedByUser;
                        }

                        bool newValue = (bool)e.NewValue;

                        if (newValue && !isPausedByUser)
                        {
                            c._isAutoScroll = true;
                            c._refreshTimer.Start();
                        }
                        else
                        {
                            c._isAutoScroll = false;  // 暂停时也禁用自动滚动
                            c._refreshTimer.Stop();
                        }
                    }
                }));

        /// <summary>是否显示数据点圆圈（#11 点线切换）</summary>
        public static readonly DependencyProperty ShowDataPointsProperty =
            DependencyProperty.Register(nameof(ShowDataPoints), typeof(bool),
                typeof(MultiChannelPlotControl),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>是否启用像素桶 Min/Max 采样（真实/平滑模式切换）</summary>
        public static readonly DependencyProperty UseMinMaxSamplingProperty =
            DependencyProperty.Register(nameof(UseMinMaxSampling), typeof(bool),
                typeof(MultiChannelPlotControl),
                new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>Y轴模式：true=列表模式（多通道独立Y轴），false=合并模式（所有信号叠加在一个区域）</summary>
        public static readonly DependencyProperty IsListModeProperty =
            DependencyProperty.Register(nameof(IsListMode), typeof(bool),
                typeof(MultiChannelPlotControl),
                new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender,
                    (d, e) =>
                    {
                        if (d is MultiChannelPlotControl c && e.NewValue is bool isListMode && !isListMode)
                        {
                            c.ApplyOverlayYRangeFromVisibleData();
                            c.InvalidateVisual();
                        }
                    }));

        public static readonly DependencyProperty SignalsProperty =
            DependencyProperty.Register(nameof(Signals), typeof(ObservableCollection<SignalItemViewModel>),
                typeof(MultiChannelPlotControl),
                new FrameworkPropertyMetadata(null, OnSignalsChanged));

        public static readonly DependencyProperty SelectedSignalNameProperty =
            DependencyProperty.Register(nameof(SelectedSignalName), typeof(string),
                typeof(MultiChannelPlotControl),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty IsCursorActiveProperty =
            DependencyProperty.Register(nameof(IsCursorActive), typeof(bool),
                typeof(MultiChannelPlotControl),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender,
                    (d, e) =>
                    {
                        if (d is MultiChannelPlotControl c)
                        {
                            if ((bool)e.NewValue)
                            {
                                // 激活测量光标时停止自动滚动，让用户可以稳定查看数据
                                c._isAutoScroll = false;
                            }
                        }
                    }));

        public static readonly DependencyProperty IsDiffCursorActiveProperty =
            DependencyProperty.Register(nameof(IsDiffCursorActive), typeof(bool),
                typeof(MultiChannelPlotControl),
                new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender,
                    (d, e) =>
                    {
                        if (d is MultiChannelPlotControl c && (bool)e.NewValue)
                        {
                            // 激活差分光标时停止自动滚动，让用户可以稳定查看数据
                            c._isAutoScroll = false;
                        }
                    }));

        public static readonly DependencyProperty CursorPositionProperty =
            DependencyProperty.Register(nameof(CursorPosition), typeof(double),
                typeof(MultiChannelPlotControl),
                new FrameworkPropertyMetadata(5.0, FrameworkPropertyMetadataOptions.AffectsRender,
                    null, CoerceCursorPosition));

        public static readonly DependencyProperty CursorAPositionProperty =
            DependencyProperty.Register(nameof(CursorAPosition), typeof(double),
                typeof(MultiChannelPlotControl),
                new FrameworkPropertyMetadata(4.5, FrameworkPropertyMetadataOptions.AffectsRender,
                    null, CoerceCursorPosition));

        public static readonly DependencyProperty CursorBPositionProperty =
            DependencyProperty.Register(nameof(CursorBPosition), typeof(double),
                typeof(MultiChannelPlotControl),
                new FrameworkPropertyMetadata(5.5, FrameworkPropertyMetadataOptions.AffectsRender,
                    null, CoerceCursorPosition));

        private static object CoerceCursorPosition(DependencyObject d, object baseValue)
        {
            if (d is not MultiChannelPlotControl c || baseValue is not double value)
                return baseValue;

            if (double.IsNaN(value) || double.IsInfinity(value))
                return c._viewXMin;

            if (c._viewXMax <= c._viewXMin)
                return value;

            return Math.Max(c._viewXMin, Math.Min(c._viewXMax, value));
        }

        /// <summary>绝对时间基准时间</summary>
        public static readonly DependencyProperty AbsoluteTimeBaseProperty =
            DependencyProperty.Register(nameof(AbsoluteTimeBase), typeof(DateTime?),
                typeof(MultiChannelPlotControl),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public bool ShowGrid
        {
            get => (bool)GetValue(ShowGridProperty);
            set => SetValue(ShowGridProperty, value);
        }

        public bool IsUpdating
        {
            get => (bool)GetValue(IsUpdatingProperty);
            set => SetValue(IsUpdatingProperty, value);
        }

        /// <summary>是否显示数据点圆圈</summary>
        public bool ShowDataPoints
        {
            get => (bool)GetValue(ShowDataPointsProperty);
            set => SetValue(ShowDataPointsProperty, value);
        }

        public bool UseMinMaxSampling
        {
            get => (bool)GetValue(UseMinMaxSamplingProperty);
            set => SetValue(UseMinMaxSamplingProperty, value);
        }

        /// <summary>Y轴模式：true=列表模式，false=合并模式</summary>
        public bool IsListMode
        {
            get => (bool)GetValue(IsListModeProperty);
            set => SetValue(IsListModeProperty, value);
        }

        /// <summary>信号列表集合</summary>
        public ObservableCollection<SignalItemViewModel> Signals
        {
            get => (ObservableCollection<SignalItemViewModel>)GetValue(SignalsProperty);
            set => SetValue(SignalsProperty, value);
        }

        /// <summary>当前选中的信号名称（用于高亮曲线）</summary>
        public string? SelectedSignalName
        {
            get => (string?)GetValue(SelectedSignalNameProperty);
            set => SetValue(SelectedSignalNameProperty, value);
        }

        /// <summary>测量光标是否激活</summary>
        public bool IsCursorActive
        {
            get => (bool)GetValue(IsCursorActiveProperty);
            set => SetValue(IsCursorActiveProperty, value);
        }

        /// <summary>差分光标是否激活</summary>
        public bool IsDiffCursorActive
        {
            get => (bool)GetValue(IsDiffCursorActiveProperty);
            set => SetValue(IsDiffCursorActiveProperty, value);
        }

        /// <summary>测量光标时间位置（秒）</summary>
        public double CursorPosition
        {
            get => (double)GetValue(CursorPositionProperty);
            set => SetValue(CursorPositionProperty, value);
        }

        /// <summary>差分光标A时间位置（秒）</summary>
        public double CursorAPosition
        {
            get => (double)GetValue(CursorAPositionProperty);
            set => SetValue(CursorAPositionProperty, value);
        }

        /// <summary>当前模拟时间（用于外部控制）</summary>
        // Make CurrentTime bindable so ViewModel can drive the control timebase.
        public static readonly DependencyProperty CurrentTimeProperty =
            DependencyProperty.Register(nameof(CurrentTime), typeof(double), typeof(MultiChannelPlotControl),
                new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, OnCurrentTimeChanged));

        public double CurrentTime
        {
            get => (double)GetValue(CurrentTimeProperty);
            set => SetValue(CurrentTimeProperty, value);
        }

        private static void OnCurrentTimeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is MultiChannelPlotControl c)
            {
                // 更新内部时间戳，用于数据点打时间戳和刷新视图
                c._mockTime = (double)e.NewValue;
                // Keep auto-scroll enabled when external time advances unless user paused.
                if (c._isAutoScroll)
                {
                    // 执行自动滚动逻辑：更新可视范围跟随最新时间
                    double windowWidth = c._viewXMax - c._viewXMin;
                    c._viewXMax = c._mockTime;
                    c._viewXMin = c._mockTime - windowWidth;

                    // 确保 X 轴最小值不小于 0
                    if (c._viewXMin < 0)
                    {
                        double offset = -c._viewXMin;
                        c._viewXMin = 0;
                        c._viewXMax += offset;
                    }

                    // 调整光标位置，确保它们不会离可视范围太远（允许10%的余量）
                    double timeSpan = c._viewXMax - c._viewXMin;
                    double margin = timeSpan * 0.1;
                    double minAllowed = c._viewXMin - margin;
                    double maxAllowed = c._viewXMax + margin;

                    if (!c._cursorJustCentered && (c.CursorPosition < minAllowed || c.CursorPosition > maxAllowed))
                    {
                        c.CursorPosition = Math.Max(minAllowed, Math.Min(maxAllowed, c.CursorPosition));
                    }

                    // 重置标志
                    c._cursorJustCentered = false;

                    if (c.CursorAPosition < minAllowed || c.CursorAPosition > maxAllowed)
                    {
                        c.CursorAPosition = Math.Max(minAllowed, Math.Min(maxAllowed, c.CursorAPosition));
                    }
                    if (c.CursorBPosition < minAllowed || c.CursorBPosition > maxAllowed)
                    {
                        c.CursorBPosition = Math.Max(minAllowed, Math.Min(maxAllowed, c.CursorBPosition));
                    }

                    // 视图改变后强制夹紧光标值，确保不越界
                    c.CoerceValue(CursorPositionProperty);
                    c.CoerceValue(CursorAPositionProperty);
                    c.CoerceValue(CursorBPositionProperty);

                    c.InvalidateVisual();
                }
                else
                {
                    c.InvalidateVisual();
                }
            }
        }

        /// <summary>差分光标B时间位置（秒）</summary>
        public double CursorBPosition
        {
            get => (double)GetValue(CursorBPositionProperty);
            set => SetValue(CursorBPositionProperty, value);
        }

        /// <summary>绝对时间基准时间</summary>
        public DateTime? AbsoluteTimeBase
        {
            get => (DateTime?)GetValue(AbsoluteTimeBaseProperty);
            set => SetValue(AbsoluteTimeBaseProperty, value);
        }

        private static void OnSignalsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var control = (MultiChannelPlotControl)d;
            var oldSignals = e.OldValue as ObservableCollection<SignalItemViewModel>;
            var newSignals = e.NewValue as ObservableCollection<SignalItemViewModel>;

            if (oldSignals != null)
            {
                oldSignals.CollectionChanged -= control.OnSignalsCollectionChanged;
                foreach (var signal in oldSignals)
                {
                    signal.PropertyChanged -= control.OnSignalPropertyChanged;
                }
            }

            if (newSignals != null)
            {
                newSignals.CollectionChanged += control.OnSignalsCollectionChanged;
                foreach (var signal in newSignals)
                {
                    signal.PropertyChanged += control.OnSignalPropertyChanged;
                }
                control.InitChannelsFromSignals();
            }
        }

        private void OnSignalsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.OldItems != null)
            {
                foreach (SignalItemViewModel signal in e.OldItems)
                {
                    signal.PropertyChanged -= OnSignalPropertyChanged;
                }
            }

            if (e.NewItems != null)
            {
                foreach (SignalItemViewModel signal in e.NewItems)
                {
                    signal.PropertyChanged += OnSignalPropertyChanged;
                }
            }

            InitChannelsFromSignals();
        }

        private void OnSignalPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (sender is SignalItemViewModel signal)
            {
                if (e.PropertyName == nameof(SignalItemViewModel.Value))
                {
                    // 当信号值改变时，添加到对应的通道
                    var channel = _channels.FirstOrDefault(c => c.Name == signal.Name);
                    if (channel != null)
                    {
                        if (double.TryParse(signal.Value, out double value))
                        {
                            // 使用CurrentTime而不是_mockTime，这样回放和实时数据都能正确显示
                            channel.AddPoint(CurrentTime, value);
                            _renderDirty = true; // Fix 8b：有新数据，标记需要重绘
                        }
                    }
                }
                else if (e.PropertyName == nameof(SignalItemViewModel.IsVisible) || e.PropertyName == nameof(SignalItemViewModel.Color))
                {
                    InvalidateVisual();
                }
            }
        }

        // ═══════════════════════════════════════════════════
        //  构造函数
        // ═══════════════════════════════════════════════════

        public MultiChannelPlotControl()
        {
            // 背景画刷
            _bgBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
            _bgBrush.Freeze();
            _yAxisBgBrush = new SolidColorBrush(Color.FromRgb(0xF7, 0xF8, 0xFA));
            _yAxisBgBrush.Freeze();
            _xAxisBgBrush = new SolidColorBrush(Color.FromRgb(0xF7, 0xF8, 0xFA));
            _xAxisBgBrush.Freeze();

            // 网格线（灰色虚线，增加对比度）
            var gridBrush = new SolidColorBrush(Color.FromRgb(0xc0, 0xc6, 0xcE));
            gridBrush.Freeze();
            _gridPen = new Pen(gridBrush, 2) { DashStyle = DashStyles.Dot };
            _gridPen.Freeze();

            // 通道分隔线（深灰色 1px 实线）
            var sepBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0x00));
            sepBrush.Freeze();
            _separatorPen = new Pen(sepBrush, 1);
            _separatorPen.Freeze();

            // 绘图区外框
            var borderBrush = new SolidColorBrush(Color.FromRgb(0xB0, 0xB8, 0xC4));
            borderBrush.Freeze();
            _axisBorderPen = new Pen(borderBrush, 1);
            _axisBorderPen.Freeze();

            // 大刻度线（黑色，高对比度）
            var majorTickBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0x00));
            majorTickBrush.Freeze();
            _majorTickPen = new Pen(majorTickBrush, 1);
            _majorTickPen.Freeze();

            // 小刻度线（黑色，高对比度）
            var minorTickBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0x00));
            minorTickBrush.Freeze();
            _minorTickPen = new Pen(minorTickBrush, 1);
            _minorTickPen.Freeze();

            // 测量光标（红色）
            var cursorBrush = new SolidColorBrush(Color.FromRgb(0xE8, 0x11, 0x23));
            cursorBrush.Freeze();
            _cursorPen = new Pen(cursorBrush, 2) { DashStyle = DashStyles.Dash };
            _cursorPen.Freeze();

            // 差分光标A（蓝色）
            var cursorABrush = new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4));
            cursorABrush.Freeze();
            _cursorAPen = new Pen(cursorABrush, 2) { DashStyle = DashStyles.Dash };
            _cursorAPen.Freeze();

            // 差分光标B（绿色）
            var cursorBBrush = new SolidColorBrush(Color.FromRgb(0x10, 0x7C, 0x10));
            cursorBBrush.Freeze();
            _cursorBPen = new Pen(cursorBBrush, 2) { DashStyle = DashStyles.Dash };
            _cursorBPen.Freeze();

            // 刻度标签颜色
            _tickLabelBrush = new SolidColorBrush(Color.FromRgb(0x60, 0x68, 0x72));
            _tickLabelBrush.Freeze();

            // 字体
            _labelTypeface = new Typeface("Segoe UI");
            _monoTypeface = new Typeface("Consolas");

            // 刷新定时器（20fps）
            _refreshTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(50)
            };
            _refreshTimer.Tick += (_, _) =>
            {
                // Fix 8b：只有脏标志为 true 时才触发重绘，避免无数据时空转 OnRender
                if (_renderDirty)
                {
                    _renderDirty = false;
                    InvalidateVisual();
                }
            };

            // 使用 Clip 防止绘制溢出
            ClipToBounds = true;

            // 启用鼠标交互
            Focusable = true;
            Cursor = Cursors.Cross;

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        // ═══════════════════════════════════════════════════
        //  生命周期
        // ═══════════════════════════════════════════════════

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            // 使用绑定的 Signals 构建通道并只启动刷新定时器
            InitChannelsFromSignals();
            _refreshTimer.Start();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            _refreshTimer.Stop();

            // 清理 Signals 订阅
            var signals = Signals;
            if (signals != null)
            {
                signals.CollectionChanged -= OnSignalsCollectionChanged;
                foreach (var signal in signals)
                {
                    signal.PropertyChanged -= OnSignalPropertyChanged;
                }
            }

            // 移除自身的事件处理器
            Loaded -= OnLoaded;
            Unloaded -= OnUnloaded;
        }

        // ═══════════════════════════════════════════════════
        //  公共 API
        // ═══════════════════════════════════════════════════

        /// <summary>获取通道列表（外部可修改）</summary>
        public List<PlotChannel> Channels => _channels;

        /// <summary>设置 X 轴可视范围</summary>
        public void SetViewRange(double xMin, double xMax)
        {
            _viewXMin = xMin;
            _viewXMax = xMax;

            // 调整光标位置，确保它们不会超出当前显示区域
            if (CursorPosition < _viewXMin || CursorPosition > _viewXMax)
            {
                CursorPosition = Math.Max(_viewXMin, Math.Min(_viewXMax, CursorPosition));
            }
            if (CursorAPosition < _viewXMin || CursorAPosition > _viewXMax)
            {
                CursorAPosition = Math.Max(_viewXMin, Math.Min(_viewXMax, CursorAPosition));
            }
            if (CursorBPosition < _viewXMin || CursorBPosition > _viewXMax)
            {
                CursorBPosition = Math.Max(_viewXMin, Math.Min(_viewXMax, CursorBPosition));
            }

            _isAutoScroll = false;
            InvalidateVisual();
        }

        /// <summary>跳到最新数据位置，恢复自动滚动（#8）</summary>
        public void ScrollToEnd()
        {
            _isAutoScroll = true;
            InvalidateVisual();
        }

        /// <summary>将测量光标居中到当前视图</summary>
        public void CenterCursorInView()
        {
            // 确保视图范围有效
            if (_viewXMax <= _viewXMin)
            {
                return;
            }

            double viewCenter = (_viewXMin + _viewXMax) / 2.0;

            CursorPosition = viewCenter;
            _cursorJustCentered = true; // 标记光标刚刚被居中

            // 强制重新渲染以确保光标立即显示
            InvalidateVisual();
        }

        /// <summary>将差分光标居中到当前视图</summary>
        public void CenterDiffCursorsInView()
        {
            double viewCenter = (_viewXMin + _viewXMax) / 2.0;
            double offset = (_viewXMax - _viewXMin) * 0.1; // 10%的偏移
            CursorAPosition = viewCenter - offset;
            CursorBPosition = viewCenter + offset;
        }

        /// <summary>跳到数据起始位置（#5）</summary>
        public void ScrollToStart()
        {
            double globalMin = double.MaxValue;
            foreach (var ch in _channels)
            {
                if (ch.TimeData.Count > 0)
                {
                    double tMin = ch.TimeData.First();
                    if (tMin < globalMin) globalMin = tMin;
                }
            }
            if (globalMin == double.MaxValue) return;

            double windowWidth = _viewXMax - _viewXMin;
            _viewXMin = globalMin;
            _viewXMax = globalMin + windowWidth;

            // 调整光标位置，确保它们不会离可视范围太远（允许10%的余量）
            double timeSpan = _viewXMax - _viewXMin;
            double margin = timeSpan * 0.1;
            double minAllowed = _viewXMin - margin;
            double maxAllowed = _viewXMax + margin;

            if (CursorPosition < minAllowed || CursorPosition > maxAllowed)
            {
                CursorPosition = Math.Max(minAllowed, Math.Min(maxAllowed, CursorPosition));
            }
            if (CursorAPosition < minAllowed || CursorAPosition > maxAllowed)
            {
                CursorAPosition = Math.Max(minAllowed, Math.Min(maxAllowed, CursorAPosition));
            }
            if (CursorBPosition < minAllowed || CursorBPosition > maxAllowed)
            {
                CursorBPosition = Math.Max(minAllowed, Math.Min(maxAllowed, CursorBPosition));
            }

            _isAutoScroll = false;
            InvalidateVisual();
        }

        /// <summary>向左滚动一个刻度步长（#6）</summary>
        public void ScrollLeft()
        {
            double plotWidth = ActualWidth - YAxisWidth;
            var (tickStep, _, _) = CalcXTickStep(plotWidth);
            if (tickStep <= 0) return;

            _viewXMin -= tickStep;
            _viewXMax -= tickStep;

            // 确保 X 轴最小值不小于 0
            if (_viewXMin < 0)
            {
                double offset = -_viewXMin;
                _viewXMin = 0;
                _viewXMax += offset;
            }

            // 调整光标位置，确保它们不会离可视范围太远（允许10%的余量）
            double timeSpan = _viewXMax - _viewXMin;
            double margin = timeSpan * 0.1;
            double minAllowed = _viewXMin - margin;
            double maxAllowed = _viewXMax + margin;

            if (CursorPosition < minAllowed || CursorPosition > maxAllowed)
            {
                CursorPosition = Math.Max(minAllowed, Math.Min(maxAllowed, CursorPosition));
            }
            if (CursorAPosition < minAllowed || CursorAPosition > maxAllowed)
            {
                CursorAPosition = Math.Max(minAllowed, Math.Min(maxAllowed, CursorAPosition));
            }
            if (CursorBPosition < minAllowed || CursorBPosition > maxAllowed)
            {
                CursorBPosition = Math.Max(minAllowed, Math.Min(maxAllowed, CursorBPosition));
            }

            _isAutoScroll = false;
            InvalidateVisual();
        }

        /// <summary>向右滚动一个刻度步长（#7）</summary>
        public void ScrollRight()
        {
            double plotWidth = ActualWidth - YAxisWidth;
            var (tickStep, _, _) = CalcXTickStep(plotWidth);
            if (tickStep <= 0) return;

            _viewXMin += tickStep;
            _viewXMax += tickStep;

            // 调整光标位置，确保它们不会离可视范围太远（允许10%的余量）
            double timeSpan = _viewXMax - _viewXMin;
            double margin = timeSpan * 0.1;
            double minAllowed = _viewXMin - margin;
            double maxAllowed = _viewXMax + margin;

            if (CursorPosition < minAllowed || CursorPosition > maxAllowed)
            {
                CursorPosition = Math.Max(minAllowed, Math.Min(maxAllowed, CursorPosition));
            }
            if (CursorAPosition < minAllowed || CursorAPosition > maxAllowed)
            {
                CursorAPosition = Math.Max(minAllowed, Math.Min(maxAllowed, CursorAPosition));
            }
            if (CursorBPosition < minAllowed || CursorBPosition > maxAllowed)
            {
                CursorBPosition = Math.Max(minAllowed, Math.Min(maxAllowed, CursorBPosition));
            }

            _isAutoScroll = false;
            InvalidateVisual();
        }

        /// <summary>自适应显示所有数据（#9，X轴+Y轴）</summary>
        public void AutoFitAll()
        {
            // X 轴自适应
            AutoFitX();

            // Y 轴自适应（所有可见通道）
            if (IsListMode)
            {
                foreach (var ch in _channels)
                {
                    if (ch.IsVisible)
                        ch.AutoFitY();
                }
            }
            else
            {
                ApplyOverlayYRangeFromVisibleData();
            }

            InvalidateVisual();
        }

        /// <summary>
        /// 清空所有通道的数据（供外部调用）
        /// </summary>
        public void ClearAll()
        {
            // 只清空每个通道的数据点，但保留通道定义（名称/颜色/范围等），
            // 否则后续通过 Signals 推送的数据无法找到对应通道而无法绘制。
            foreach (var ch in _channels)
            {
                ch.Clear();
            }

            // 保留通道结构，重置视图到默认窗口，恢复自动跟随新数据。
            _viewXMin = 0;
            _viewXMax = 10.0;
            _isAutoScroll = true;

            InvalidateVisual();
        }

        // ═══════════════════════════════════════════════════
        //  通道初始化
        // ═══════════════════════════════════════════════════

        private void InitChannelsFromSignals()
        {
            _channels.Clear();

            if (Signals == null) return;

            DebugLog.WriteLine($"[InitChannelsFromSignals] Initializing {Signals.Count} channels (BufferCapacity={PlotChannel.DefaultBufferCapacity})\n");

            foreach (var signal in Signals)
            {
                // 统一按模拟量显示：不再区分数字量
                string unit = signal.Unit;
                if (string.IsNullOrEmpty(unit))
                {
                    if (signal.Name.Contains("RSSI")) unit = "dBm";
                    else if (signal.Name.Contains("Second")) unit = "s";
                }

                var channel = new PlotChannel(PlotChannel.DefaultBufferCapacity)
                {
                    Name = signal.Name,
                    Unit = unit,
                    Color = ((SolidColorBrush)signal.Color).Color,
                    YMin = signal.Name.Contains("RSSI") ? -200 : 0,
                    YMax = signal.Name.Contains("RSSI") ? 0 : (signal.Name.Contains("Second") ? 60 : 10)
                };

                // 应用信号理论范围（用于Y轴缩放/拖拽限制）
                if (signal.MinValue.HasValue && signal.MaxValue.HasValue)
                {
                    double limitMin = signal.MinValue.Value;
                    double limitMax = signal.MaxValue.Value;
                    if (limitMin > limitMax)
                    {
                        (limitMin, limitMax) = (limitMax, limitMin);
                    }

                    channel.LimitMin = limitMin;
                    channel.LimitMax = limitMax;
                    channel.YMin = limitMin;
                    channel.YMax = limitMax;
                }

                _channels.Add(channel);
                DebugLog.WriteLine($"[InitChannelsFromSignals] Created channel '{channel.Name}' with color {channel.Color} (IsVisible: {signal.IsVisible})\n");
            }

            DebugLog.WriteLine($"[InitChannelsFromSignals] Total channels created: {_channels.Count}\n");

            if (!IsListMode)
            {
                ApplyOverlayYRangeFromVisibleData();
            }
        }

        // Fix 8：复用可见通道列表，避免每帧 OnRender 都 new List<PlotChannel>
        private readonly List<PlotChannel> _visibleChannelsCache = new();

        private List<PlotChannel> GetVisibleChannels()
        {
            _visibleChannelsCache.Clear();
            for (int i = 0; i < _channels.Count; i++)
            {
                var channel = _channels[i];
                bool isVisible = true;
                if (Signals != null && i < Signals.Count)
                {
                    isVisible = Signals[i].IsVisible;
                    channel.Color = ((SolidColorBrush)Signals[i].Color).Color;
                }
                if (isVisible) _visibleChannelsCache.Add(channel);
            }
            return _visibleChannelsCache;
        }

        // ═══════════════════════════════════════════════════
        //  渲染入口
        // ═══════════════════════════════════════════════════

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);

            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            // 绘制整体背景
            dc.DrawRectangle(_bgBrush, null, new Rect(0, 0, w, h));

            // 计算可见通道
            var visibleChannels = GetVisibleChannels();
            if (visibleChannels.Count == 0) return;

            string? selectedName = SelectedSignalName;
            bool canHighlight = false;
            if (!string.IsNullOrEmpty(selectedName))
            {
                for (int i = 0; i < visibleChannels.Count; i++)
                {
                    var channel = visibleChannels[i];
                    if (channel.Name == selectedName && channel.TimeData.Count >= 2)
                    {
                        canHighlight = true;
                        break;
                    }
                }
            }

            // 布局计算
            double plotLeft = YAxisWidth;
            double plotRight = w;
            double plotTop = 0;
            double plotBottom = h - XAxisHeight;
            double plotWidth = plotRight - plotLeft;
            double plotHeight = plotBottom - plotTop;

            if (plotWidth <= 0 || plotHeight <= 0) return;

            if (IsListMode)
            {
                // ═══ 列表模式：每个通道独立 Y 轴，上下排列 ═══
                double trackHeight = plotHeight / visibleChannels.Count;
                if (trackHeight < MinTrackHeight)
                    trackHeight = MinTrackHeight;

                // 缓存布局信息供鼠标事件使用
                _cachedPlotLeft = plotLeft;
                _cachedPlotRight = plotRight;
                _cachedPlotTop = plotTop;
                _cachedPlotBottom = plotBottom;
                _cachedTrackHeight = trackHeight;
                _cachedVisibleCount = visibleChannels.Count;
                _cachedVisibleChannels = visibleChannels;

                // 绘制 Y 轴背景
                dc.DrawRectangle(_yAxisBgBrush, null, new Rect(0, 0, YAxisWidth, plotBottom));
                // 绘制 X 轴背景
                dc.DrawRectangle(_xAxisBgBrush, null, new Rect(0, plotBottom, w, XAxisHeight));

                // 逐通道绘制
                for (int i = 0; i < visibleChannels.Count; i++)
                {
                    var channel = visibleChannels[i];
                    double trackTop = plotTop + i * trackHeight;
                    double trackBottom = trackTop + trackHeight;
                    var trackRect = new Rect(plotLeft, trackTop, plotWidth, trackHeight);

                    if (_showGrid)
                        DrawTrackGrid(dc, trackRect, channel.YMin, channel.YMax, true);

                    // 曲线裁剪到通道区域
                    dc.PushClip(new RectangleGeometry(trackRect));
                    DrawChannelCurve(dc, channel, trackRect, null, null, selectedName, canHighlight);
                    dc.Pop();

                    DrawYAxis(dc, channel, trackTop, trackHeight);

                    // 通道分隔线（不覆盖Y轴区域）
                    if (i < visibleChannels.Count - 1)
                    {
                        double sepY = Snap(trackBottom);
                        dc.DrawLine(_separatorPen, new Point(YAxisWidth, sepY), new Point(w, sepY));
                    }
                }
            }
            else
            {
                // ═══ 合并模式：所有信号叠加在同一区域，各自保留独立 Y 轴范围 ═══
                double trackHeight = plotHeight;

                // 缓存布局信息（合并模式视为单通道高度）
                _cachedPlotLeft = plotLeft;
                _cachedPlotRight = plotRight;
                _cachedPlotTop = plotTop;
                _cachedPlotBottom = plotBottom;
                _cachedTrackHeight = trackHeight;
                _cachedVisibleCount = visibleChannels.Count;
                _cachedVisibleChannels = visibleChannels;

                // 绘制 Y 轴背景
                dc.DrawRectangle(_yAxisBgBrush, null, new Rect(0, 0, YAxisWidth, plotBottom));
                // 绘制 X 轴背景
                dc.DrawRectangle(_xAxisBgBrush, null, new Rect(0, plotBottom, w, XAxisHeight));

                var overlayRect = new Rect(plotLeft, plotTop, plotWidth, trackHeight);

                // 合并模式：根据当前数据动态自适应全局Y轴范围
                var (globalYMin, globalYMax) = GetGlobalDataRange(visibleChannels);

                // 绘制网格（只画一次）
                if (_showGrid)
                    DrawTrackGrid(dc, overlayRect, globalYMin, globalYMax, false);

                // 裁剪到绘图区域，所有曲线共享
                dc.PushClip(new RectangleGeometry(overlayRect));
                foreach (var channel in visibleChannels)
                {
                    // 统一使用全局 Y 轴范围绘制，保证同一尺度对齐
                    DrawChannelCurve(dc, channel, overlayRect, globalYMin, globalYMax, selectedName, canHighlight);
                }
                dc.Pop();

                // 合并模式 Y 轴：用各信号自身颜色绘制 Y 轴刻度
                DrawOverlayYAxis(dc, visibleChannels, plotTop, trackHeight, globalYMin, globalYMax);
            }

            // ── 绘制 X 轴刻度（仅底部） ──
            DrawXAxis(dc, plotLeft, plotRight, plotBottom);

            // ── 绘制绘图区外框 ──
            dc.DrawRectangle(null, _axisBorderPen,
                new Rect(Snap(plotLeft), Snap(plotTop), plotWidth, plotBottom - plotTop));

            // ── 绘制光标 ──
            DrawCursors(dc, plotLeft, plotTop, plotRight, plotBottom);
        }

        // ═══════════════════════════════════════════════════
        //  通道内网格
        // ═══════════════════════════════════════════════════

        private void DrawTrackGrid(DrawingContext dc, Rect trackRect, double yMin, double yMax, bool forceIntegerStep)
        {
            // 水平网格线：按漂亮刻度绘制
            double drawHeight = Math.Max(0, trackRect.Height - TrackPaddingTop - TrackPaddingBottom);
            double labelHeight = GetTickLabelHeight();
            var (niceMin, niceMax, majorStep, _) = CalcNiceYTicks(yMin, yMax, drawHeight, labelHeight, forceIntegerStep);
            if (majorStep > 0)
            {
                for (double v = niceMin; v <= niceMax + 0.0001; v += majorStep)
                {
                    if (v < yMin || v > yMax) continue;
                    double y = MapY(v, yMin, yMax, trackRect.Top + TrackPaddingTop, trackRect.Bottom - TrackPaddingBottom);
                    y = Snap(y);
                    dc.DrawLine(_gridPen, new Point(trackRect.Left, y), new Point(trackRect.Right, y));
                }
            }

            // 垂直网格线：与 X 轴刻度对齐
            var (tickStep, _, _) = CalcXTickStep(trackRect.Width);
            if (tickStep <= 0) return;

            double firstTick = Math.Floor(_viewXMin / tickStep) * tickStep;
            for (double t = firstTick; t <= _viewXMax + tickStep; t += tickStep)
            {
                double x = Snap(MapX(t, trackRect.Left, trackRect.Right));
                if (x > trackRect.Left && x < trackRect.Right)
                {
                    dc.DrawLine(_gridPen, new Point(x, trackRect.Top), new Point(x, trackRect.Bottom));
                }
            }
        }

        // ═══════════════════════════════════════════════════
        //  信号曲线绘制
        // ═══════════════════════════════════════════════════

        private void DrawChannelCurve(DrawingContext dc, PlotChannel channel, Rect trackRect, double? yMinOverride = null, double? yMaxOverride = null, string? selectedName = null, bool canHighlight = false)
        {
            if (channel.TimeData.Count < 2) return;

            double yMin = yMinOverride ?? channel.YMin;
            double yMax = yMaxOverride ?? channel.YMax;

            // 确定可视范围内数据的起止索引
            int rawStartIdx = FindTimeIndex(channel, _viewXMin);
            int rawEndIdx = FindTimeIndex(channel, _viewXMax);
            if (rawStartIdx >= rawEndIdx) return;

            // 根据缩放范围选择 LOD 缓存
            var (timeData, valueData) = SelectLodBuffers(channel, rawStartIdx, rawEndIdx);
            if (timeData.Count < 2) return;

            var (startIdx, endIdx) = GetVisibleSegment(channel, timeData, valueData);
            if (startIdx >= endIdx) return;

            // 多取一个点确保曲线边缘完整
            if (startIdx > 0) startIdx--;
            if (endIdx < timeData.Count - 1) endIdx++;

            int pointCount = endIdx - startIdx + 1;

            // 内容绘制区域（留上下边距）
            double drawTop = trackRect.Top + TrackPaddingTop;
            double drawBottom = trackRect.Bottom - TrackPaddingBottom;
            double drawHeight = drawBottom - drawTop;
            if (drawHeight <= 0) return;

            // Fix 8b：复用 Pen/Brush（Color 不变时不重新分配）
            channel.EnsurePen();
            bool isHighlighted = canHighlight && !string.IsNullOrEmpty(selectedName) && channel.Name == selectedName;
            var signalPen   = isHighlighted ? channel.CachedPen2! : channel.CachedPen1!;
            var signalBrush = channel.CachedBrush!;

            // 仅绘制可视范围内的内容，减少无效绘制
            dc.PushClip(new RectangleGeometry(trackRect));
            try
            {
                // 构建曲线几何
                if (UseMinMaxSampling)
                {
                    DrawMinMaxSampledGeometry(dc, channel, trackRect, timeData, valueData, startIdx, endIdx, yMin, yMax, drawTop, drawBottom, signalPen);
                }
                else
                {
                    // Fix 8b：复用 StreamGeometry（Open() 清空旧路径，不 new）
                    var geometry = channel.CurveGeometry;
                    using (var ctx = geometry.Open())
                    {
                        bool started = false;
                        int step = Math.Max(1, pointCount / MaxDrawPointsPerChannel);

                        if (step <= 1)
                        {
                            // 无需降采样，逐点绘制
                            for (int i = startIdx; i <= endIdx; i++)
                            {
                                double t = timeData[i];
                                double v = valueData[i];

                                double x = MapX(t, trackRect.Left, trackRect.Right);
                                double y = MapY(v, yMin, yMax, drawTop, drawBottom);

                                if (!started)
                                {
                                    ctx.BeginFigure(new Point(x, y), false, false);
                                    started = true;
                                }
                                else
                                {
                                    ctx.LineTo(new Point(x, y), true, false);
                                }
                            }
                        }
                        else
                        {
                            // 降采样时保留每个窗口的 min/max，防止峰值丢失
                            for (int windowStart = startIdx; windowStart <= endIdx; windowStart += step)
                            {
                                int windowEnd = Math.Min(windowStart + step - 1, endIdx);

                                // 查找窗口内的 min 和 max 值及其索引
                                int minIdx = windowStart;
                                int maxIdx = windowStart;
                                float minVal = valueData[windowStart];
                                float maxVal = valueData[windowStart];

                                for (int j = windowStart + 1; j <= windowEnd; j++)
                                {
                                    float v = valueData[j];
                                    if (v < minVal) { minVal = v; minIdx = j; }
                                    if (v > maxVal) { maxVal = v; maxIdx = j; }
                                }

                                // 按时间顺序输出 min/max 两个点（保留峰谷形状）
                                int firstIdx = Math.Min(minIdx, maxIdx);
                                int secondIdx = Math.Max(minIdx, maxIdx);

                                // 如果 min 和 max 相同，只画一个点
                                if (minIdx == maxIdx)
                                {
                                    double x = MapX(timeData[firstIdx], trackRect.Left, trackRect.Right);
                                    double y = MapY(valueData[firstIdx], yMin, yMax, drawTop, drawBottom);
                                    if (!started) { ctx.BeginFigure(new Point(x, y), false, false); started = true; }
                                    else { ctx.LineTo(new Point(x, y), true, false); }
                                }
                                else
                                {
                                    double x1 = MapX(timeData[firstIdx], trackRect.Left, trackRect.Right);
                                    double y1 = MapY(valueData[firstIdx], yMin, yMax, drawTop, drawBottom);
                                    double x2 = MapX(timeData[secondIdx], trackRect.Left, trackRect.Right);
                                    double y2 = MapY(valueData[secondIdx], yMin, yMax, drawTop, drawBottom);

                                    if (!started) { ctx.BeginFigure(new Point(x1, y1), false, false); started = true; }
                                    else { ctx.LineTo(new Point(x1, y1), true, false); }
                                    ctx.LineTo(new Point(x2, y2), true, false);
                                }
                            }
                        }
                    }
                    // Fix 8b：geometry 复用，不 Freeze
                    dc.DrawGeometry(null, signalPen, geometry);
                }

                // ── 数据点圆圈（#11 点线切换） ──
                // 使用原始数据判断可视范围内实际采样点数量
                // 只在原始点数不超过阈值时绘制，确保每个圆圈都是真实采样点
                int rawVisibleCount = rawEndIdx - rawStartIdx + 1;
                if (ShowDataPoints && rawVisibleCount <= MaxDrawPointsPerChannel)
                {
                    const double pointRadius = 2.5;
                    var rawTimeData = channel.TimeData;
                    var rawValueData = channel.ValueData;
                    for (int i = rawStartIdx; i <= rawEndIdx; i++)
                    {
                        double t = rawTimeData[i];
                        double v = rawValueData[i];
                        double px = MapX(t, trackRect.Left, trackRect.Right);
                        double py = MapY(v, yMin, yMax, drawTop, drawBottom);

                        // 只绘制可视区域内的点
                        dc.DrawEllipse(signalBrush, null, new Point(px, py), pointRadius, pointRadius);
                    }
                }
            }
            finally
            {
                dc.Pop();
            }
        }

        /// <summary>
        /// 像素桶 Min/Max 采样绘制：每个像素列取最小/最大值，保留峰值
        /// </summary>
        private void DrawMinMaxSampledGeometry(
            DrawingContext dc,
            PlotChannel channel,
            Rect trackRect,
            RingBuffer<float> timeData,
            RingBuffer<float> valueData,
            int startIdx,
            int endIdx,
            double yMin,
            double yMax,
            double drawTop,
            double drawBottom,
            Pen signalPen)
        {
            double span = _viewXMax - _viewXMin;
            if (span <= 0) return;

            int pixelWidth = Math.Max(1, (int)Math.Round(trackRect.Width));
            double pixelsPerSecond = (pixelWidth - 1) / span;

            // Fix 8b：复用 channel.CurveGeometry，不 new StreamGeometry
            var geometry = channel.CurveGeometry;
            using (var ctx = geometry.Open())
            {
                bool started = false;
                int currentPixel = -1;
                float bucketMin = 0;
                float bucketMax = 0;
                bool hasBucket = false;

                void FlushBucket()
                {
                    if (!hasBucket || currentPixel < 0) return;

                    double x = trackRect.Left + currentPixel + 0.5;
                    double y1 = MapY(bucketMin, yMin, yMax, drawTop, drawBottom);
                    double y2 = MapY(bucketMax, yMin, yMax, drawTop, drawBottom);

                    if (!started)
                    {
                        ctx.BeginFigure(new Point(x, y1), false, false);
                        ctx.LineTo(new Point(x, y2), true, false);
                        started = true;
                    }
                    else
                    {
                        ctx.LineTo(new Point(x, y1), true, false);
                        ctx.LineTo(new Point(x, y2), true, false);
                    }
                }

                for (int i = startIdx; i <= endIdx; i++)
                {
                    double t = timeData[i];
                    double v = valueData[i];

                    int pixel = (int)Math.Floor((t - _viewXMin) * pixelsPerSecond);
                    if (pixel < 0 || pixel >= pixelWidth) continue;

                    if (!hasBucket)
                    {
                        currentPixel = pixel;
                        bucketMin = (float)v;
                        bucketMax = (float)v;
                        hasBucket = true;
                        continue;
                    }

                    if (pixel != currentPixel)
                    {
                        FlushBucket();
                        currentPixel = pixel;
                        bucketMin = (float)v;
                        bucketMax = (float)v;
                        continue;
                    }

                    if (v < bucketMin) bucketMin = (float)v;
                    if (v > bucketMax) bucketMax = (float)v;
                }

                FlushBucket();
            }

            // Fix 8b：geometry 复用，不 Freeze（Freeze 后无法 Open() 重写）
            dc.DrawGeometry(null, signalPen, geometry);
        }

        // ═══════════════════════════════════════════════════
        //  Y 轴绘制
        // ═══════════════════════════════════════════════════

        private void DrawYAxis(DrawingContext dc, PlotChannel channel, double trackTop, double trackHeight)
        {
            double drawTop = trackTop + TrackPaddingTop;
            double drawBottom = trackTop + trackHeight - TrackPaddingBottom;

            // 注：不再在 Y 轴区域绘制信号名称，信号名称由左侧信号列表面板显示

            // Fix 8b：复用 channel.CachedPen1/CachedBrush（颜色不变时不重新分配）
            channel.EnsurePen();
            var axisBrush = channel.CachedBrush!;
            var majorTickPen = channel.CachedPen1!;
            var minorTickPen = channel.CachedPen1!;

            double drawHeight = Math.Max(0, drawBottom - drawTop);
            double labelHeight = GetTickLabelHeight();
            var (niceMin, niceMax, majorStep, minorStep) = CalcNiceYTicks(channel.YMin, channel.YMax, drawHeight, labelHeight, true);
            if (majorStep <= 0) return;

            for (double v = niceMin; v <= niceMax + 0.0001; v += majorStep)
            {
                if (v < channel.YMin || v > channel.YMax) continue;
                double y = MapY(v, channel.YMin, channel.YMax, drawTop, drawBottom);
                string label = FormatYValue(v, majorStep, true);
                var text = MakeText(label, 9, axisBrush, _monoTypeface);
                double textX = YAxisWidth - text.Width - 6;
                double textY = y - text.Height / 2;
                if (Math.Abs(v - niceMin) < 0.0001)
                {
                    textY = Math.Min(textY, drawBottom - text.Height);
                }
                DrawTickLabel(dc, text, textX, textY);

                dc.DrawLine(majorTickPen,
                    new Point(YAxisWidth - 6, Snap(y)),
                    new Point(YAxisWidth, Snap(y)));
            }

            if (minorStep > 0)
            {
                for (double v = niceMin; v <= niceMax + 0.0001; v += minorStep)
                {
                    if (Math.Abs((v - niceMin) % majorStep) < 0.0001) continue;
                    if (v < channel.YMin || v > channel.YMax) continue;
                    double y = MapY(v, channel.YMin, channel.YMax, drawTop, drawBottom);
                    dc.DrawLine(minorTickPen,
                        new Point(YAxisWidth - 3, Snap(y)),
                        new Point(YAxisWidth, Snap(y)));
                }
            }
        }

        /// <summary>
        /// 合并模式 Y 轴绘制：多个信号的 Y 轴刻度叠加显示，各用信号自身颜色
        /// 只显示第一个通道的刻度值（用灰色），其余通道用彩色短线标示
        /// </summary>
        private void DrawOverlayYAxis(DrawingContext dc, List<PlotChannel> channels, double trackTop, double trackHeight, double globalYMin, double globalYMax)
        {
            double drawTop = trackTop + TrackPaddingTop;
            double drawBottom = trackTop + trackHeight - TrackPaddingBottom;
            if (drawBottom <= drawTop) return;

            double drawHeight = Math.Max(0, drawBottom - drawTop);
            double labelHeight = GetTickLabelHeight();
            var (niceMin, niceMax, majorStep, minorStep) = CalcNiceYTicks(globalYMin, globalYMax, drawHeight, labelHeight, false);

            double maxLabelWidth = 0;
            int labelChannelIndex = FindFirstAnalogIndex(channels);
            if (labelChannelIndex >= 0 && majorStep > 0)
            {
                for (double value = niceMin; value <= niceMax + 0.0001; value += majorStep)
                {
                    if (value < globalYMin || value > globalYMax) continue;
                    string label = FormatYValue(value, majorStep, false);
                    var text = MakeText(label, 9, _tickLabelBrush, _monoTypeface);
                    if (text.Width > maxLabelWidth) maxLabelWidth = text.Width;
                }
            }

            double labelAreaLeft = YAxisWidth - maxLabelWidth - 6;
            double minLineLeft = labelAreaLeft + 2;
            double maxTickLength = Math.Max(0, YAxisWidth - minLineLeft);
            double labelOffset = maxTickLength * 1.1;

            // 先绘制次刻度线（中性颜色）
            if (minorStep > 0)
            {
                for (double value = niceMin; value <= niceMax + 0.0001; value += minorStep)
                {
                    if (Math.Abs((value - niceMin) % majorStep) < 0.0001) continue;
                    if (value < globalYMin || value > globalYMax) continue;
                    double y = MapY(value, globalYMin, globalYMax, drawTop, drawBottom);
                    dc.DrawLine(_minorTickPen,
                        new Point(YAxisWidth - 3, Snap(y)),
                        new Point(YAxisWidth, Snap(y)));
                }
            }

            // 逐通道绘制 Y 轴刻度（每个通道用自己的颜色）
            for (int ci = 0; ci < channels.Count; ci++)
            {
                var channel = channels[ci];
                // Fix 8b：复用通道 Pen，颜色不变时不重新分配
                channel.EnsurePen();
                var colorBrush = channel.CachedBrush!;
                var colorPen   = channel.CachedPen1!;

                // 统一数值刻度显示：用彩色短刻度线 + 第一个通道显示刻度值
                bool showLabel = (ci == labelChannelIndex); // 仅第一个通道显示数值
                if (majorStep <= 0) continue;
                for (double value = niceMin; value <= niceMax + 0.0001; value += majorStep)
                {
                    if (value < globalYMin || value > globalYMax) continue;
                    double y = MapY(value, globalYMin, globalYMax, drawTop, drawBottom);

                    // 彩色刻度线（每个通道偏移一点避免重叠）
                    double lineLeft = YAxisWidth - 3 - ci * 3;
                    if (lineLeft < 2) lineLeft = 2;
                    if (maxLabelWidth > 0) lineLeft = Math.Max(minLineLeft, lineLeft);
                    if (lineLeft >= YAxisWidth) lineLeft = YAxisWidth - 1;
                    dc.DrawLine(colorPen,
                        new Point(lineLeft, Snap(y)),
                        new Point(YAxisWidth, Snap(y)));

                    if (showLabel)
                    {
                        string label = FormatYValue(value, majorStep, false);
                        var text = MakeText(label, 9, _tickLabelBrush, _monoTypeface);
                        double textX = YAxisWidth - labelOffset - text.Width;
                        if (textX < 2) textX = 2;
                        double textY = y - text.Height / 2;
                        if (Math.Abs(value - niceMin) < 0.0001)
                        {
                            textY = Math.Min(textY, drawBottom - text.Height);
                        }
                        DrawTickLabel(dc, text, textX, textY);
                    }
                }
            }
        }

        /// <summary>找到第一个通道的索引</summary>
        private int FindFirstAnalogIndex(List<PlotChannel> channels)
        {
            return channels.Count > 0 ? 0 : -1;
        }

        // ═══════════════════════════════════════════════════
        //  X 轴绘制（仅底部唯一）
        // ═══════════════════════════════════════════════════

        /// <summary>
        /// 绘制X轴刻度线和标签
        /// 实现两行布局：
        /// 第一行：主刻度标签（每5个小刻度一个大刻度）
        /// 第二行：上下文时间戳（只在时间戳变化时显示，避免歧义）
        /// 最右侧显示单位格式标识：[s]/[min:s]/[h:min]
        /// </summary>
        private void DrawXAxis(DrawingContext dc, double left, double right, double top)
        {
            // X 轴上边界线
            dc.DrawLine(_axisBorderPen,
                new Point(Snap(left), Snap(top)),
                new Point(Snap(right), Snap(top)));

            var (tickStep, format, unitLabel) = CalcXTickStep(right - left);
            if (tickStep <= 0) return;

            const int subDivisions = 5;            // 每个大格固定分为 5 个小刻度
            double subStep = tickStep / subDivisions; // 小刻度间距
            const double majorTickLen = 12;        // 大刻度线长度
            const double minorTickLen = 6;         // 小刻度线长度

            // 从比可视范围稍早的位置开始，确保小刻度也能画出来
            double startTick = Math.Floor(_viewXMin / tickStep) * tickStep;

            // 跟踪上一个显示的时间戳，避免重复显示相同的标签
            string lastDisplayedTimestamp = string.Empty;

            for (double t = startTick; t <= _viewXMax + tickStep; t += subStep)
            {
                double x = MapX(t, left, right);
                if (x < left - 1 || x > right + 1) continue;

                double sx = Snap(x);

                // 判断是否为大刻度（容忍浮点误差）
                double remainder = Math.Abs(Math.Round(t / tickStep) * tickStep - t);
                bool isMajor = remainder < subStep * 0.1;

                if (isMajor)
                {
                    // 大刻度：长线 + 标签
                    dc.DrawLine(_majorTickPen,
                        new Point(sx, top),
                        new Point(sx, top + majorTickLen));

                    string label = FormatXValue(t, format, unitLabel);
                    var text = MakeText(label, 9, _tickLabelBrush, _monoTypeface);
                    dc.DrawText(text, new Point(x - text.Width / 2, top + majorTickLen + 2));

                    // 在产生歧义的刻度下方显示上下文时间戳（只有不同的时间戳才显示）
                    string contextLabel = GetContextLabel(t, unitLabel, tickStep);
                    if (!string.IsNullOrEmpty(contextLabel) && contextLabel != lastDisplayedTimestamp)
                    {
                        var contextText = MakeText(contextLabel, 8, _tickLabelBrush, _monoTypeface);
                        dc.DrawText(contextText, new Point(x - contextText.Width / 2, top + majorTickLen + 16));
                        lastDisplayedTimestamp = contextLabel; // 更新上一个显示的时间戳
                    }
                }
                else
                {
                    // 小刻度：短线，无标签
                    dc.DrawLine(_minorTickPen,
                        new Point(sx, top),
                        new Point(sx, top + minorTickLen));
                }
            }

            // 在右下角显示单位标签
            if (!string.IsNullOrEmpty(unitLabel))
            {
                var unitText = MakeText($"[{unitLabel}]", 9, _tickLabelBrush, _monoTypeface);
                dc.DrawText(unitText, new Point(right - unitText.Width - 5, top + majorTickLen + 16));
            }
        }

        // ═══════════════════════════════════════════════════
        //  X 轴刻度步长计算（动态粒度）
        // ═══════════════════════════════════════════════════

        /// <summary>
        /// 根据可视范围和像素宽度计算合适的刻度步长、格式和单位标签，使密度固定不随窗口大小变化
        /// 时间轴显示规则：
        /// 1. 两行布局：第一行主刻度标签，第二行上下文时间戳（只在歧义时显示）
        /// 2. 动态单位切换：基于完整周期检测（头尾衔接或连续覆盖）
        ///    - 秒级[s]：显示范围<60秒，显示0-59秒循环
        ///    - 分:秒[min:s]：显示范围包含完整60秒周期，显示0:00-59:59循环
        ///    - 小时:分钟[h:min]：显示范围包含完整3600秒周期，显示0:00-23:59循环
        /// 3. 上下文显示：只在时间戳变化时显示第二行，避免重复
        /// </summary>
        private (double step, string format, string unitLabel) CalcXTickStep(double plotWidth)
        {
            double span = _viewXMax - _viewXMin;
            if (span <= 0 || plotWidth <= 0) return (0, "", "");

            // 固定密度：每 80 像素一个大刻度
            const double pixelsPerTick = 80.0;
            double targetTicks = plotWidth / pixelsPerTick;

            double rawStep = span / targetTicks;

            // 根据窗口内容判断是否需要切换显示格式
            string unitLabel;
            double unitMultiplier;

            // 检查是否包含完整的秒循环（0-59秒）
            bool hasCompleteSecondCycle = span >= 60 && ContainsCompleteCycle(_viewXMin, _viewXMax, 60);
            // 检查是否包含完整的分钟循环（0-59分钟）
            bool hasCompleteMinuteCycle = span >= 3600 && ContainsCompleteCycle(_viewXMin, _viewXMax, 3600);

            if (hasCompleteMinuteCycle)
            {
                // 包含完整分钟循环，切换到小时:分钟格式
                unitLabel = "h:min";
                unitMultiplier = 1.0 / 3600.0;
                rawStep *= unitMultiplier;
            }
            else if (hasCompleteSecondCycle)
            {
                // 包含完整秒循环，切换到分钟:秒格式
                unitLabel = "min:s";
                unitMultiplier = 1.0 / 60.0;
                rawStep *= unitMultiplier;
            }
            else
            {
                // 秒级显示
                unitLabel = "s";
                unitMultiplier = 1.0;
            }

            // 规整到 1-2-5 系列
            double magnitude = Math.Pow(10, Math.Floor(Math.Log10(rawStep)));
            double normalized = rawStep / magnitude;

            double niceStep;
            if (normalized < 1.5) niceStep = 1;
            else if (normalized < 3.5) niceStep = 2;
            else if (normalized < 7.5) niceStep = 5;
            else niceStep = 10;

            double step = niceStep * magnitude;

            // 转换回原始单位（秒）
            step /= unitMultiplier;

            // 根据单位确定格式
            string format;
            if (unitLabel == "s")
            {
                format = "F0"; // 秒数显示为整数
            }
            else if (unitLabel == "min:s")
            {
                format = "F0"; // 秒数部分
            }
            else // h:min
            {
                format = "D2"; // 分钟部分
            }

            return (step, format, unitLabel);
        }

        private static (double niceMin, double niceMax, double majorStep, double minorStep) CalcNiceYTicks(double min, double max, double pixelHeight, double minPixelSpacing, bool forceIntegerStep)
        {
            if (double.IsNaN(min) || double.IsNaN(max)) return (0, 0, 0, 0);
            if (max <= min)
            {
                max = min + 1;
            }

            double range = max - min;
            if (range <= 0) range = 1;

            double niceRange = NiceNumber(range, false);
            double targetTicks = 7.0;
            double rawStep = niceRange / targetTicks;
            double niceStep = NiceNumber(rawStep, true);
            if (forceIntegerStep && niceStep < 1) niceStep = 1; // 列表模式保持整数

            double niceMin = Math.Floor(min / niceStep) * niceStep;
            double niceMax = Math.Ceiling(max / niceStep) * niceStep;

            int majorCount = (int)Math.Round((niceMax - niceMin) / niceStep) + 1;
            while (majorCount < 5 && niceStep > 1)
            {
                niceStep = Math.Max(1, niceStep / 2);
                niceMin = Math.Floor(min / niceStep) * niceStep;
                niceMax = Math.Ceiling(max / niceStep) * niceStep;
                majorCount = (int)Math.Round((niceMax - niceMin) / niceStep) + 1;
            }
            while (majorCount > 10)
            {
                niceStep *= 2;
                niceMin = Math.Floor(min / niceStep) * niceStep;
                niceMax = Math.Ceiling(max / niceStep) * niceStep;
                majorCount = (int)Math.Round((niceMax - niceMin) / niceStep) + 1;
            }

            if (pixelHeight > 0 && minPixelSpacing > 0)
            {
                double span = max - min;
                if (span <= 0) span = 1;
                double pixelSpacing = niceStep / span * pixelHeight;
                while (pixelSpacing < minPixelSpacing)
                {
                    niceStep *= 2;
                    niceMin = Math.Floor(min / niceStep) * niceStep;
                    niceMax = Math.Ceiling(max / niceStep) * niceStep;
                    span = max - min;
                    if (span <= 0) span = 1;
                    pixelSpacing = niceStep / span * pixelHeight;
                }
            }

            double minorStep;
            double candidateA = niceStep / 5.0;
            double candidateB = niceStep / 2.0;
            double candidateC = niceStep / 10.0;
            minorStep = 0;

            if (pixelHeight > 0 && minPixelSpacing > 0)
            {
                double span = niceMax - niceMin;
                if (span <= 0) span = 1;
                double pixelA = candidateA / span * pixelHeight;
                double pixelB = candidateB / span * pixelHeight;
                double pixelC = candidateC / span * pixelHeight;

                // 按倍率自适应：保持主刻度的像素间距规则不变，优先选择更细但仍满足间距的次级刻度
                if (candidateC > 0 && candidateC < niceStep && pixelC >= minPixelSpacing)
                    minorStep = candidateC; // 1/10
                else if (candidateA > 0 && candidateA < niceStep && pixelA >= minPixelSpacing)
                    minorStep = candidateA; // 1/5
                else if (candidateB > 0 && candidateB < niceStep && pixelB >= minPixelSpacing)
                    minorStep = candidateB; // 1/2
                else
                    minorStep = 0;
            }
            else
            {
                minorStep = candidateA;
            }

            return (niceMin, niceMax, niceStep, minorStep);
        }

        // Fix 8b：GetTickLabelHeight 结果缓存（字体高度不随数据变化）
        private double _cachedTickLabelHeight = -1;

        private double GetTickLabelHeight()
        {
            if (_cachedTickLabelHeight > 0) return _cachedTickLabelHeight;
            var text = MakeText("0000", 9, _tickLabelBrush, _monoTypeface);
            _cachedTickLabelHeight = text.Height + 5;
            return _cachedTickLabelHeight;
        }

        private static double NiceNumber(double value, bool round)
        {
            if (value == 0) return 0;
            double exponent = Math.Floor(Math.Log10(Math.Abs(value)));
            double fraction = Math.Abs(value) / Math.Pow(10, exponent);

            double niceFraction;
            if (round)
            {
                if (fraction < 1.5) niceFraction = 1;
                else if (fraction < 3) niceFraction = 2;
                else if (fraction < 7) niceFraction = 5;
                else niceFraction = 10;
            }
            else
            {
                if (fraction <= 1) niceFraction = 1;
                else if (fraction <= 2) niceFraction = 2;
                else if (fraction <= 5) niceFraction = 5;
                else niceFraction = 10;
            }

            return niceFraction * Math.Pow(10, exponent);
        }

        /// <summary>
        /// 检查时间范围是否包含完整的循环周期
        /// 完整周期可以是头尾衔接组成的，也可以是连续的
        /// </summary>
        private bool ContainsCompleteCycle(double startTime, double endTime, double cycleLength)
        {
            double startPhase = startTime % cycleLength;
            double endPhase = endTime % cycleLength;

            // 情况1：跨越循环起点（头尾衔接组成完整周期）
            bool crossesBoundary = startPhase > endPhase;

            // 情况2：连续覆盖完整周期（时间范围长度 >= cycleLength）
            bool coversFullCycle = (endTime - startTime) >= cycleLength;

            return crossesBoundary || coversFullCycle;
        }

        /// <summary>
        /// 根据单位标签格式化 X 轴时间值
        /// 根据显示格式动态调整：秒/分:秒/小时:分钟
        /// </summary>
        private string FormatXValue(double time, string format, string unitLabel)
        {
            if (AbsoluteTimeBase.HasValue)
            {
                DateTime currentTime = AbsoluteTimeBase.Value.AddSeconds(time);
                if (unitLabel == "s")
                {
                    return currentTime.Second.ToString(format);
                }
                else if (unitLabel == "min:s")
                {
                    int minutes = currentTime.Minute;
                    double seconds = currentTime.Second + currentTime.Millisecond / 1000.0;
                    if (seconds >= 59.995)
                    {
                        minutes = (minutes + 1) % 60;
                        seconds = 0;
                    }
                    return $"{minutes}:{seconds.ToString(format)}";
                }
                else if (unitLabel == "h:min")
                {
                    int hours = currentTime.Hour;
                    int minutes = currentTime.Minute;
                    if (minutes >= 60)
                    {
                        hours = (hours + 1) % 24;
                        minutes = 0;
                    }
                    return $"{hours}:{minutes.ToString(format)}";
                }
            }

            if (unitLabel == "s")
            {
                // 秒级显示：只显示秒数(0-59)，跨分钟回绕
                int seconds = (int)(time % 60);
                return seconds.ToString(format);
            }
            else if (unitLabel == "min:s")
            {
                // 分钟:秒显示：显示相对于当前小时的分钟和秒（0:00-59:59循环）
                int minutes = (int)((time / 60) % 60);
                double seconds = time % 60;
                if (seconds >= 59.995) // 处理浮点精度问题
                {
                    minutes = (minutes + 1) % 60;
                    seconds = 0;
                }
                return $"{minutes}:{seconds.ToString(format)}";
            }
            else if (unitLabel == "h:min")
            {
                // 小时:分钟显示：显示相对于当前天的小时和分钟（0:00-23:59循环）
                int hours = (int)((time / 3600) % 24);
                int minutes = (int)((time % 3600) / 60);
                if (minutes >= 60) // 处理边界情况
                {
                    hours = (hours + 1) % 24;
                    minutes = 0;
                }
                return $"{hours}:{minutes.ToString(format)}";
            }
            else
            {
                return time.ToString(format);
            }
        }

        /// <summary>
        /// 获取上下文时间戳标签（第二行显示）
        /// 只在时间戳发生变化时显示，避免重复
        /// 秒级[s]：显示完整时间戳，年/月/日 时:分
        /// 分:秒[min:s]：显示日期+小时，年/月/日 时
        /// 小时:分钟[h:min]：显示日期，年/月/日
        /// </summary>
        private string GetContextLabel(double time, string unitLabel, double tickStep)
        {
            // 根据刻度单位确定时间戳的显示精度
            DateTime baseTime = AbsoluteTimeBase.HasValue
                ? AbsoluteTimeBase.Value
                : DateTime.Now.Date;
            DateTime currentTime = baseTime.AddSeconds(time);

            if (unitLabel == "s")
            {
                // 秒级显示：显示完整时间戳 2025/12/03 10:37
                return $"{currentTime.Year}/{currentTime.Month:D2}/{currentTime.Day:D2} {currentTime.Hour:D2}:{currentTime.Minute:D2}";
            }
            else if (unitLabel == "min:s")
            {
                // 分钟:秒显示：显示日期+小时 2025/12/03 10
                return $"{currentTime.Year}/{currentTime.Month:D2}/{currentTime.Day:D2} {currentTime.Hour:D2}";
            }
            else if (unitLabel == "h:min")
            {
                // 小时:分钟显示：显示日期 2025/12/03
                return $"{currentTime.Year}/{currentTime.Month:D2}/{currentTime.Day:D2}";
            }

            return string.Empty;
        }

        // ═══════════════════════════════════════════════════
        //  光标绘制
        // ═══════════════════════════════════════════════════

        private void DrawCursors(DrawingContext dc, double left, double top, double right, double bottom)
        {
            // 测量光标（单光标）
            if (IsCursorActive)
            {
                double clamped = Math.Max(_viewXMin, Math.Min(_viewXMax, CursorPosition));
                double x = MapX(clamped, left, right);
                dc.DrawLine(_cursorPen, new Point(x, top), new Point(x, bottom));
            }

            // 差分光标（双光标）
            if (IsDiffCursorActive)
            {
                // 光标A
                double clampedA = Math.Max(_viewXMin, Math.Min(_viewXMax, CursorAPosition));
                double xA = MapX(clampedA, left, right);
                dc.DrawLine(_cursorAPen, new Point(xA, top), new Point(xA, bottom));

                // 光标B
                double clampedB = Math.Max(_viewXMin, Math.Min(_viewXMax, CursorBPosition));
                double xB = MapX(clampedB, left, right);
                dc.DrawLine(_cursorBPen, new Point(xB, top), new Point(xB, bottom));
            }
        }

        // ═══════════════════════════════════════════════════
        //  坐标映射
        // ═══════════════════════════════════════════════════

        /// <summary>时间值 → 屏幕 X 坐标</summary>
        private double MapX(double time, double screenLeft, double screenRight)
        {
            double ratio = (time - _viewXMin) / (_viewXMax - _viewXMin);
            return screenLeft + ratio * (screenRight - screenLeft);
        }

        /// <summary>信号值 → 屏幕 Y 坐标（Y 轴向下为正）</summary>
        private static double MapY(double value, double yMin, double yMax, double screenTop, double screenBottom)
        {
            double ratio = (value - yMin) / (yMax - yMin);
            return screenBottom - ratio * (screenBottom - screenTop); // 反转：值大→屏幕上方
        }

        // ═══════════════════════════════════════════════════
        //  数据查找
        // ═══════════════════════════════════════════════════

        /// <summary>二分查找时间对应的数据索引</summary>
        private static int FindTimeIndex(PlotChannel channel, double time)
        {
            return FindTimeIndex(channel.TimeData, time);
        }

        private static int FindTimeIndex(RingBuffer<float> timeData, double time)
        {
            if (timeData.Count == 0) return 0;

            int lo = 0, hi = timeData.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (timeData[mid] < time)
                    lo = mid + 1;
                else
                    hi = mid - 1;
            }
            return Math.Clamp(lo, 0, timeData.Count - 1);
        }

        private (RingBuffer<float> timeData, RingBuffer<float> valueData) SelectLodBuffers(PlotChannel channel, int rawStartIdx, int rawEndIdx)
        {
            int rawCount = Math.Max(0, rawEndIdx - rawStartIdx + 1);
            if (rawCount <= 0)
            {
                return (channel.TimeData, channel.ValueData);
            }

            // 根据可视范围内点数选择采样级别，优先更粗的 LOD
            if (rawCount > MaxDrawPointsPerChannel * 50 && channel.TimeDataL2.Count > 1)
            {
                return (channel.TimeDataL2, channel.ValueDataL2);
            }

            if (rawCount > MaxDrawPointsPerChannel * 10 && channel.TimeDataL1.Count > 1)
            {
                return (channel.TimeDataL1, channel.ValueDataL1);
            }

            return (channel.TimeData, channel.ValueData);
        }

        private (int startIndex, int endIndex) GetVisibleSegment(PlotChannel channel, RingBuffer<float> timeData, RingBuffer<float> valueData)
        {
            if (!_visibleSegmentCache.TryGetValue(channel, out var cache))
            {
                cache = new VisibleSegmentCache();
                _visibleSegmentCache[channel] = cache;
            }

            bool cacheValid = cache.TimeData == timeData
                && cache.ValueData == valueData
                && cache.Count == timeData.Count
                && _viewXMin >= cache.CacheMin
                && _viewXMax <= cache.CacheMax;

            if (cacheValid)
            {
                return (cache.StartIndex, cache.EndIndex);
            }

            double span = Math.Max(0.0001, _viewXMax - _viewXMin);
            double cacheMin = _viewXMin - span * ViewCacheMarginRatio;
            double cacheMax = _viewXMax + span * ViewCacheMarginRatio;

            int startIdx = FindTimeIndex(timeData, cacheMin);
            int endIdx = FindTimeIndex(timeData, cacheMax);

            cache.TimeData = timeData;
            cache.ValueData = valueData;
            cache.CacheMin = cacheMin;
            cache.CacheMax = cacheMax;
            cache.Count = timeData.Count;
            cache.StartIndex = startIdx;
            cache.EndIndex = endIdx;

            return (startIdx, endIdx);
        }

        // ═══════════════════════════════════════════════════
        //  格式化工具
        // ═══════════════════════════════════════════════════

        private static string FormatYValue(double value, double step, bool forceInteger)
        {
            if (forceInteger || step >= 1)
            {
                return Math.Round(value).ToString("F0");
            }

            int decimals;
            if (step >= 0.1) decimals = 1;
            else if (step >= 0.01) decimals = 2;
            else decimals = 3;

            return Math.Round(value, decimals).ToString("F" + decimals);
        }

        // Fix 8b：FormattedText 缓存（刻度标签字符串有限，按 (text+fontSize) 缓存复用）
        // 对于 _tickLabelBrush 路径直接用字符串 key；对于彩色通道 Brush，用 brush 实例地址作 key 前缀
        private readonly Dictionary<string, FormattedText> _textCache = new(128);

        /// <summary>创建 FormattedText（带最大宽度裁切）。刻度标签会被缓存复用。</summary>
        private FormattedText MakeText(string text, double fontSize, Brush brush, Typeface typeface, double maxWidth = double.MaxValue)
        {
            // 有 maxWidth 限制的调用不缓存（宽度约束会改变布局）
            if (maxWidth < double.MaxValue)
            {
                var ftu = new FormattedText(
                    text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    typeface, fontSize, brush,
                    VisualTreeHelper.GetDpi(this).PixelsPerDip);
                ftu.MaxTextWidth = maxWidth;
                ftu.Trimming = TextTrimming.CharacterEllipsis;
                return ftu;
            }

            // 可缓存路径：Brush 和字体固定，按 (brushAddr_fontSize_text) 为 key
            // Brush 为 Frozen SolidColorBrush，同一通道每帧引用相同实例，可用地址区分
            string key = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(brush)
                         + "\x01" + fontSize.ToString("F0") + "\x01" + text;
            if (_textCache.TryGetValue(key, out var cached))
                return cached;

            // 缓存超过上限时清空，防止长期运行中缓存无限增长（刻度标签有限，一般不超过 256 条）
            if (_textCache.Count > 512) _textCache.Clear();

            var ft = new FormattedText(
                text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                typeface, fontSize, brush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            ft.Trimming = TextTrimming.CharacterEllipsis;
            _textCache[key] = ft;
            return ft;
        }

        /// <summary>像素对齐（避免 WPF 亚像素模糊）</summary>
        private static double Snap(double value) => Math.Round(value) + 0.5;

        /// <summary>
        /// 合并模式：使用共享 Y 轴范围绘制
        /// </summary>
        private (double min, double max) GetGlobalDataRange(List<PlotChannel> channels)
        {
            return GetSharedOverlayYRange(channels);
        }

        private void ApplyOverlayYRangeFromVisibleData()
        {
            var visibleChannels = GetVisibleChannels();
            if (visibleChannels.Count == 0) return;

            if (!TryGetVisibleDataRange(visibleChannels, out var min, out var max))
            {
                return;
            }

            ApplyOverlayYRange(visibleChannels, min, max);
        }

        private static void ApplyOverlayYRange(List<PlotChannel> channels, double yMin, double yMax)
        {
            for (int i = 0; i < channels.Count; i++)
            {
                channels[i].YMin = yMin;
                channels[i].YMax = yMax;
            }
        }

        private static (double min, double max) GetSharedOverlayYRange(List<PlotChannel> channels)
        {
            double min = double.MaxValue;
            double max = double.MinValue;

            for (int i = 0; i < channels.Count; i++)
            {
                var channel = channels[i];
                if (double.IsNaN(channel.YMin) || double.IsNaN(channel.YMax)) continue;
                if (channel.YMin < min) min = channel.YMin;
                if (channel.YMax > max) max = channel.YMax;
            }

            if (min == double.MaxValue || max == double.MinValue || max <= min)
            {
                return (-1, 1);
            }

            return (min, max);
        }

        private static bool TryGetVisibleDataRange(List<PlotChannel> channels, out double min, out double max)
        {
            min = double.MaxValue;
            max = double.MinValue;

            for (int i = 0; i < channels.Count; i++)
            {
                var channel = channels[i];
                if (channel.ValueData.Count == 0) continue;

                for (int j = 0; j < channel.ValueData.Count; j++)
                {
                    double v = channel.ValueData[j];
                    if (v < min) min = v;
                    if (v > max) max = v;
                }
            }

            if (min == double.MaxValue || max == double.MinValue)
            {
                return false;
            }

            double range = max - min;
            if (range <= 0) range = 1;
            double margin = Math.Max(1.0, range * 0.05);

            min -= margin;
            max += margin;
            return true;
        }

        private static void ClampYRangeToVisibleData(List<PlotChannel> channels, ref double yMin, ref double yMax)
        {
            if (!TryGetVisibleDataRange(channels, out var minBound, out var maxBound))
            {
                return;
            }

            double range = yMax - yMin;
            if (range <= 0) return;

            double boundRange = maxBound - minBound;
            if (range >= boundRange)
            {
                yMin = minBound;
                yMax = maxBound;
                return;
            }

            if (yMin < minBound)
            {
                yMax += (minBound - yMin);
                yMin = minBound;
            }
            if (yMax > maxBound)
            {
                yMin -= (yMax - maxBound);
                yMax = maxBound;
            }

            if (yMin < minBound) yMin = minBound;
            if (yMax > maxBound) yMax = maxBound;
        }

        /// <summary>
        /// 绘制刻度文字并铺底背景，避免刻度线遮挡文字
        /// </summary>
        private void DrawTickLabel(DrawingContext dc, FormattedText text, double x, double y)
        {
            const double padding = 1;
            var rect = new Rect(x - padding, y - padding, text.Width + padding * 2, text.Height + padding * 2);
            dc.DrawRectangle(_yAxisBgBrush, null, rect);
            dc.DrawText(text, new Point(x, y));
        }

        // ═══════════════════════════════════════════════════
        //  鼠标交互：缩放 / 平移
        // ═══════════════════════════════════════════════════

        /// <summary>
        /// 根据鼠标 Y 坐标判断在哪个通道（返回 -1 表示不在任何通道内）
        /// </summary>
        private int HitTestChannel(double mouseY)
        {
            if (_cachedVisibleCount <= 0) return -1;
            int index = (int)((mouseY - _cachedPlotTop) / _cachedTrackHeight);
            if (index < 0 || index >= _cachedVisibleCount) return -1;
            return index;
        }

        /// <summary>判断鼠标是否在 Y 轴区域内（且在通道范围内）</summary>
        private bool IsInYAxisArea(double mouseX, double mouseY)
            => mouseX < _cachedPlotLeft
            && mouseY >= _cachedPlotTop && mouseY <= _cachedPlotBottom;

        /// <summary>判断鼠标是否在 Y 轴区域内（仅 X 坐标判断，兼容拖拽光标）</summary>
        private bool IsInYAxisArea(double mouseX) => mouseX < _cachedPlotLeft;

        /// <summary>判断鼠标是否在绘图区域内（信号曲线区域）</summary>
        private bool IsInPlotArea(double mouseX, double mouseY)
            => mouseX >= _cachedPlotLeft && mouseX <= _cachedPlotRight
            && mouseY >= _cachedPlotTop && mouseY <= _cachedPlotBottom;

        /// <summary>判断鼠标是否在 X 轴刻度区域内（底部）</summary>
        private bool IsInXAxisArea(double mouseX, double mouseY)
            => mouseX >= _cachedPlotLeft && mouseX <= _cachedPlotRight
            && mouseY > _cachedPlotBottom;

        // ── 滚轮缩放 ──

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            var pos = e.GetPosition(this);

           if (IsInYAxisArea(pos.X, pos.Y))
            {
                int chIdx = HitTestChannel(pos.Y);
                if (chIdx < 0 || _cachedVisibleChannels == null) return;
                var channel = _cachedVisibleChannels[chIdx];

                double factor = e.Delta > 0 ? 0.85 : 1.0 / 0.85; // 更平滑的步进，可调

                double drawTop = IsListMode
                    ? _cachedPlotTop + chIdx * _cachedTrackHeight + TrackPaddingTop
                    : _cachedPlotTop + TrackPaddingTop;
                double drawBottom = IsListMode
                    ? drawTop + _cachedTrackHeight - TrackPaddingTop - TrackPaddingBottom
                    : _cachedPlotBottom - TrackPaddingBottom;
                double mouseRatio = (pos.Y - drawTop) / (drawBottom - drawTop);
                mouseRatio = Math.Clamp(mouseRatio, 0.0, 1.0);

                double oldMin;
                double oldMax;
                if (IsListMode)
                {
                    oldMin = channel.YMin;
                    oldMax = channel.YMax;
                }
                else
                {
                    (oldMin, oldMax) = GetSharedOverlayYRange(_cachedVisibleChannels);
                }
                double oldRange = oldMax - oldMin;
                if (oldRange <= 0) return;

                // 鼠标当前对应的数据值（希望缩放后尽量保持不变）
                double pivot = oldMax - mouseRatio * oldRange;

                double newRange = oldRange * factor;

                // 保持 pivot 位置不变的写法
                double fractionFromBottom = (pivot - oldMin) / oldRange; // 0=在下界，1=在上界

                double newMin = pivot - fractionFromBottom * newRange;
                double newMax = pivot + (1.0 - fractionFromBottom) * newRange;

                // 限制范围
                if (IsListMode)
                {
                    ClampYRangeToLimits(channel, ref newMin, ref newMax);
                }
                else
                {
                    ClampYRangeToVisibleData(_cachedVisibleChannels, ref newMin, ref newMax);
                }

                // 防止范围过小
                const double MIN_RANGE = 1e-10;
                if (newMax - newMin < MIN_RANGE)
                {
                    double mid = (newMin + newMax) / 2.0;
                    newMin = mid - MIN_RANGE / 2.0;
                    newMax = mid + MIN_RANGE / 2.0;
                }

                if (IsListMode)
                {
                    channel.YMin = newMin;
                    channel.YMax = newMax;
                }
                else
                {
                    ApplyOverlayYRange(_cachedVisibleChannels, newMin, newMax);
                }

                InvalidateVisual();
                e.Handled = true;
            }
            else if (IsInXAxisArea(pos.X, pos.Y) || IsInPlotArea(pos.X, pos.Y))
            {
                // X 轴缩放
                ZoomXAtScreenX(pos.X, e.Delta > 0 ? 0.85 : 1.0 / 0.85);
                e.Handled = true;
            }
            // 其他区域不响应滚轮
        }

        /// <summary>以指定屏幕 X 坐标为中心缩放 X 轴</summary>
        private void ZoomXAtScreenX(double screenX, double factor)
        {
            double plotWidth = _cachedPlotRight - _cachedPlotLeft;
            if (plotWidth <= 0) return;

            double mouseRatio = (screenX - _cachedPlotLeft) / plotWidth;
            mouseRatio = Math.Clamp(mouseRatio, 0, 1);
            double centerTime = _viewXMin + mouseRatio * (_viewXMax - _viewXMin);

            double newSpan = (_viewXMax - _viewXMin) * factor;
            // 限制最小范围 0.05 秒，最大范围 3600 秒
            newSpan = Math.Clamp(newSpan, 0.05, 3600);

            _viewXMin = centerTime - newSpan * mouseRatio;
            _viewXMax = centerTime + newSpan * (1 - mouseRatio);

            // 确保 X 轴最小值不小于 0
            if (_viewXMin < 0)
            {
                double offset = -_viewXMin;
                _viewXMin = 0;
                _viewXMax += offset;
            }

            InvalidateVisual();
        }

        // ── 鼠标按下：开始拖拽 ──

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            var pos = e.GetPosition(this);

            // ── 双击检测 ──
            if (e.ClickCount == 2)
            {
                HandleDoubleClick(pos);
                e.Handled = true;
                return;
            }

            if (IsInYAxisArea(pos.X))
            {
                // Y 轴区域拖拽：平移该通道 Y 轴
                int chIdx = HitTestChannel(pos.Y);
                if (chIdx < 0 || _cachedVisibleChannels == null) return;
                var channel = _cachedVisibleChannels[chIdx];

                _dragMode = DragMode.PanY;
                _dragStart = pos;
                _dragChannelIndex = IsListMode ? chIdx : -1;
                if (IsListMode)
                {
                    _dragStartYMin = channel.YMin;
                    _dragStartYMax = channel.YMax;
                }
                else
                {
                    (_dragStartYMin, _dragStartYMax) = GetSharedOverlayYRange(_cachedVisibleChannels);
                }
                CaptureMouse();
                Cursor = Cursors.ScrollNS;
            }
            else if (IsInPlotArea(pos.X, pos.Y))
            {
                // 检查是否点击在光标上
                if (IsCursorActive && IsNearCursor(pos.X, CursorPosition, _cachedPlotLeft, _cachedPlotRight))
                {
                    _dragMode = DragMode.Cursor;
                    _dragStart = pos;
                    _dragStartCursorPos = CursorPosition;
                    CaptureMouse();
                    Cursor = Cursors.SizeWE;
                }
                else if (IsDiffCursorActive)
                {
                    if (IsNearCursor(pos.X, CursorAPosition, _cachedPlotLeft, _cachedPlotRight))
                    {
                        _dragMode = DragMode.CursorA;
                        _dragStart = pos;
                        _dragStartCursorPos = CursorAPosition;
                        CaptureMouse();
                        Cursor = Cursors.SizeWE;
                    }
                    else if (IsNearCursor(pos.X, CursorBPosition, _cachedPlotLeft, _cachedPlotRight))
                    {
                        _dragMode = DragMode.CursorB;
                        _dragStart = pos;
                        _dragStartCursorPos = CursorBPosition;
                        CaptureMouse();
                        Cursor = Cursors.SizeWE;
                    }
                    else
                    {
                        // 绘图区域拖拽：平移 X 轴
                        _dragMode = DragMode.PanX;
                        _dragStart = pos;
                        _dragStartXMin = _viewXMin;
                        _dragStartXMax = _viewXMax;
                        CaptureMouse();
                        Cursor = Cursors.ScrollWE;
                    }
                }
                else
                {
                    // 绘图区域拖拽：平移 X 轴
                    _dragMode = DragMode.PanX;
                    _dragStart = pos;
                    _dragStartXMin = _viewXMin;
                    _dragStartXMax = _viewXMax;
                    CaptureMouse();
                    Cursor = Cursors.ScrollWE;
                }
            }
            else if (IsInXAxisArea(pos.X, pos.Y))
            {
                // X 轴区域拖拽：复用现有 PanX 逻辑，连续平移时间轴
                _dragMode = DragMode.PanX;
                _dragStart = pos;
                _dragStartXMin = _viewXMin;
                _dragStartXMax = _viewXMax;
                CaptureMouse();
                Cursor = Cursors.ScrollWE;
            }

            e.Handled = true;
        }

        // ── 鼠标移动：执行拖拽 ──

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (_dragMode == DragMode.None)
            {
                // 更新光标样式
                var pos = e.GetPosition(this);
                if (IsInYAxisArea(pos.X, pos.Y))
                {
                    int chIdx = HitTestChannel(pos.Y);
                    if (chIdx >= 0 && _cachedVisibleChannels != null)
                        Cursor = Cursors.SizeNS;
                    else
                        Cursor = Cursors.Arrow;
                }
                else if (IsInPlotArea(pos.X, pos.Y))
                {
                    // 检查是否靠近光标，如果是则显示双向箭头
                    bool nearCursor = false;
                    if (IsCursorActive && IsNearCursor(pos.X, CursorPosition, _cachedPlotLeft, _cachedPlotRight))
                        nearCursor = true;
                    else if (IsDiffCursorActive && (IsNearCursor(pos.X, CursorAPosition, _cachedPlotLeft, _cachedPlotRight) ||
                                                   IsNearCursor(pos.X, CursorBPosition, _cachedPlotLeft, _cachedPlotRight)))
                        nearCursor = true;

                    Cursor = nearCursor ? Cursors.SizeWE : Cursors.Cross;
                }
                else if (IsInXAxisArea(pos.X, pos.Y))
                {
                    Cursor = Cursors.SizeWE;
                }
                else
                {
                    Cursor = Cursors.Arrow;
                }
                return;
            }

            var currentPos = e.GetPosition(this);
            double dx = currentPos.X - _dragStart.X;
            double dy = currentPos.Y - _dragStart.Y;

            if (_dragMode == DragMode.PanX)
            {
                // X 轴平移：鼠标右拖 = 看更早的数据（时间减小）
                double plotWidth = _cachedPlotRight - _cachedPlotLeft;
                if (plotWidth <= 0) return;

                double timeSpan = _dragStartXMax - _dragStartXMin;
                double timeDelta = -dx / plotWidth * timeSpan;

                _viewXMin = _dragStartXMin + timeDelta;
                _viewXMax = _dragStartXMax + timeDelta;

                // 确保 X 轴最小值不小于 0
                if (_viewXMin < 0)
                {
                    double offset = -_viewXMin;
                    _viewXMin = 0;
                    _viewXMax += offset;
                }

                // 调整光标位置，确保它们不会超出当前显示区域
                if (CursorPosition < _viewXMin || CursorPosition > _viewXMax)
                {
                    CursorPosition = Math.Max(_viewXMin, Math.Min(_viewXMax, CursorPosition));
                }
                if (CursorAPosition < _viewXMin || CursorAPosition > _viewXMax)
                {
                    CursorAPosition = Math.Max(_viewXMin, Math.Min(_viewXMax, CursorAPosition));
                }
                if (CursorBPosition < _viewXMin || CursorBPosition > _viewXMax)
                {
                    CursorBPosition = Math.Max(_viewXMin, Math.Min(_viewXMax, CursorBPosition));
                }

                _isAutoScroll = false;

                InvalidateVisual();
            }
            else if (_dragMode == DragMode.PanY)
            {
                // Y 轴平移：鼠标上拖 = 值增大（范围向上平移）
                if (_cachedVisibleChannels == null || _cachedVisibleChannels.Count == 0) return;
                double drawHeight = _cachedTrackHeight - TrackPaddingTop - TrackPaddingBottom;
                if (drawHeight <= 0) return;

                double valueRange = _dragStartYMax - _dragStartYMin;
                double valueDelta = dy / drawHeight * valueRange; // 鼠标下移 → dy > 0 → 值减小

                double newYMin = _dragStartYMin + valueDelta;
                double newYMax = _dragStartYMax + valueDelta;
                if (IsListMode)
                {
                    if (_dragChannelIndex < 0 || _dragChannelIndex >= _cachedVisibleChannels.Count) return;
                    var channel = _cachedVisibleChannels[_dragChannelIndex];
                    ClampYRangeToLimits(channel, ref newYMin, ref newYMax);
                    channel.YMin = newYMin;
                    channel.YMax = newYMax;
                }
                else
                {
                    ClampYRangeToVisibleData(_cachedVisibleChannels, ref newYMin, ref newYMax);
                    ApplyOverlayYRange(_cachedVisibleChannels, newYMin, newYMax);
                }

                InvalidateVisual();
            }
            else if (_dragMode == DragMode.Cursor)
            {
                // 测量光标拖拽
                double plotWidth = _cachedPlotRight - _cachedPlotLeft;
                if (plotWidth <= 0) return;

                double timeSpan = _viewXMax - _viewXMin;
                double timeDelta = dx / plotWidth * timeSpan;

                double newPos = _dragStartCursorPos + timeDelta;
                // 限制光标在当前显示区域内，确保始终可见
                newPos = Math.Max(_viewXMin, Math.Min(_viewXMax, newPos));

                CursorPosition = newPos;
            }
            else if (_dragMode == DragMode.CursorA)
            {
                // 差分光标A拖拽
                double plotWidth = _cachedPlotRight - _cachedPlotLeft;
                if (plotWidth <= 0) return;

                double timeSpan = _viewXMax - _viewXMin;
                double timeDelta = dx / plotWidth * timeSpan;

                double newPos = _dragStartCursorPos + timeDelta;
                // 限制光标在当前显示区域内，确保始终可见
                newPos = Math.Max(_viewXMin, Math.Min(_viewXMax, newPos));

                CursorAPosition = newPos;
            }
            else if (_dragMode == DragMode.CursorB)
            {
                // 差分光标B拖拽
                double plotWidth = _cachedPlotRight - _cachedPlotLeft;
                if (plotWidth <= 0) return;

                double timeSpan = _viewXMax - _viewXMin;
                double timeDelta = dx / plotWidth * timeSpan;

                double newPos = _dragStartCursorPos + timeDelta;
                // 限制光标在当前显示区域内，确保始终可见
                newPos = Math.Max(_viewXMin, Math.Min(_viewXMax, newPos));

                CursorBPosition = newPos;
            }
        }

        // ── 鼠标释放：结束拖拽 ──

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);

            if (_dragMode != DragMode.None)
            {
                _dragMode = DragMode.None;
                _dragChannelIndex = -1;
                ReleaseMouseCapture();

                // 恢复光标
                var pos = e.GetPosition(this);
                if (IsInPlotArea(pos.X, pos.Y))
                    Cursor = Cursors.Cross;
                else if (IsInXAxisArea(pos.X, pos.Y))
                    Cursor = Cursors.SizeWE;
                else
                    Cursor = Cursors.Arrow;
            }
        }

        private static void ClampYRangeToLimits(PlotChannel channel, ref double yMin, ref double yMax)
        {
            if (!channel.LimitMin.HasValue || !channel.LimitMax.HasValue) return;

            double limitMin = channel.LimitMin.Value;
            double limitMax = channel.LimitMax.Value;
            if (limitMin > limitMax)
            {
                (limitMin, limitMax) = (limitMax, limitMin);
            }

            if (yMin < limitMin) yMin = limitMin;
            if (yMax > limitMax) yMax = limitMax;

            if (yMax <= yMin)
            {
                yMin = limitMin;
                yMax = limitMax;
            }
        }

        // ── 双击处理 ──

        private void HandleDoubleClick(Point pos)
        {
            if (IsInYAxisArea(pos.X))
            {
                // 双击 Y 轴区域：自动适配该通道 Y 轴
                int chIdx = HitTestChannel(pos.Y);
                if (chIdx < 0 || _cachedVisibleChannels == null) return;
                var channel = _cachedVisibleChannels[chIdx];

                if (IsListMode)
                {
                    channel.AutoFitY();
                }
                else
                {
                    ApplyOverlayYRangeFromVisibleData();
                }
                InvalidateVisual();
            }
            else if (IsInPlotArea(pos.X, pos.Y))
            {
                // 双击绘图区域：自适应 X 轴（显示所有数据）
                AutoFitX();
            }
        }

        /// <summary>自适应 X 轴：显示所有通道的全部数据范围</summary>
        private void AutoFitX()
        {
            double globalMin = double.MaxValue;
            double globalMax = double.MinValue;

            foreach (var ch in _channels)
            {
                if (!ch.IsVisible || ch.TimeData.Count == 0) continue;
                double tMin = ch.TimeData.First();
                double tMax = ch.TimeData.Last();
                if (tMin < globalMin) globalMin = tMin;
                if (tMax > globalMax) globalMax = tMax;
            }

            if (globalMin >= globalMax) return;

            double margin = (globalMax - globalMin) * 0.02;
            _viewXMin = Math.Max(0, globalMin - margin);  // 确保不小于0
            _viewXMax = globalMax + margin;
            _isAutoScroll = false;

            InvalidateVisual();
        }

        /// <summary>检查鼠标位置是否靠近光标（用于拖拽检测）</summary>
        private bool IsNearCursor(double mouseX, double cursorTime, double plotLeft, double plotRight)
        {
            double cursorX = MapX(cursorTime, plotLeft, plotRight);
            const double tolerance = 12.0; // 12像素容差，增加点击区域
            return Math.Abs(mouseX - cursorX) <= tolerance;
        }

        /// <summary>获取指定时间点的所有信号值（供View层调用）</summary>
        public Dictionary<int, double> GetSignalValuesAtTime(double time)
        {
            var result = new Dictionary<int, double>();

            for (int i = 0; i < _channels.Count; i++)
            {
                var channel = _channels[i];
                if (!channel.IsVisible || channel.TimeData.Count == 0)
                {
                    result[i] = double.NaN;
                    continue;
                }

                // 找到最接近的时间点
                int idx = FindTimeIndex(channel, time);
                if (idx >= 0 && idx < channel.ValueData.Count)
                {
                    result[i] = channel.ValueData[idx];
                }
                else
                {
                    result[i] = double.NaN;
                }
            }

            return result;
        }
    }
}
