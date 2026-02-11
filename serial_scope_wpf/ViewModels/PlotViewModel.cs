using System;
using System.Collections.ObjectModel;
using System.Windows;
using serial_scope_wpf.ViewModels.Base;
using serial_scope_wpf.Helpers;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// 波形图 ViewModel
    /// 按 signal-plot Skill 定义的 13 个工具栏按钮，提供对应属性和空命令
    /// 信号列表面板绑定在 Plot 页面左侧，仅 Plot 页面可见
    /// </summary>
    public sealed class PlotViewModel : ObservableObject
    {
        // ── 信号列表面板 ──
        private bool _isSignalListVisible = true;
        private GridLength _signalListWidth = new GridLength(350);
        private double _lastSignalListWidth = 350;

        /// <summary>信号列表集合（由 MainViewModel 传入共享）</summary>
        public ObservableCollection<SignalItemViewModel> Signals { get; }

        /// <summary>信号列表面板是否可见</summary>
        public bool IsSignalListVisible
        {
            get => _isSignalListVisible;
            set => SetProperty(ref _isSignalListVisible, value);
        }

        /// <summary>信号列表面板宽度</summary>
        public GridLength SignalListWidth
        {
            get => _signalListWidth;
            set
            {
                System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[SignalListWidth] Setting width from {_signalListWidth.Value} to {value.Value} at {DateTime.Now:HH:mm:ss.fff}\n");
                if (_signalListWidth.Value != value.Value)
                {
                    _signalListWidth = value;
                    if (value.Value > 0)
                        _lastSignalListWidth = value.Value;
                    OnPropertyChanged();
                    System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[SignalListWidth] Width changed to {_signalListWidth.Value}, _lastSignalListWidth = {_lastSignalListWidth}\n");
                }
                else
                {
                    System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[SignalListWidth] Width not changed (same value {_signalListWidth.Value})\n");
                }
            }
        }

        /// <summary>隐藏/显示信号列表面板</summary>
        public RelayCommand ToggleSignalListCommand { get; }
        // ── Toggle 状态属性 ──

        private bool _isMaximized;
        /// <summary>放大/还原 Toggle（Skill #1）</summary>
        public bool IsMaximized
        {
            get => _isMaximized;
            set => SetProperty(ref _isMaximized, value);
        }

        private bool _isUpdating = true;
        private bool _isPausedByUser = false; // 用户主动暂停的标志
        /// <summary>用户是否主动暂停了更新（用于控件判断是否启动渲染定时器）</summary>
        public bool IsPausedByUser => _isPausedByUser;
        /// <summary>更新/暂停 Toggle（Skill #3），默认更新中</summary>
        public bool IsUpdating
        {
            get => _isUpdating;
            set
            {
                // 如果用户主动暂停，则忽略外部设置的true值
                if (_isPausedByUser && value)
                    return;
                
                if (SetProperty(ref _isUpdating, value))
                {
                    // 如果外部强制设置为false，则清除用户暂停标志
                    if (!value)
                        _isPausedByUser = false;
                }
            }
        }

        private bool _isListMode = true;
        /// <summary>Y轴模式 Toggle（Skill #4），true=列表模式(多Y轴) false=合并单Y轴</summary>
        public bool IsListMode
        {
            get => _isListMode;
            set => SetProperty(ref _isListMode, value);
        }

        private bool _showGrid = true;
        /// <summary>网格显示 Toggle（Skill #10），默认显示</summary>
        public bool ShowGrid
        {
            get => _showGrid;
            set => SetProperty(ref _showGrid, value);
        }

        private bool _showDataPoints;
        /// <summary>点线/纯线 Toggle（Skill #11），默认纯线</summary>
        public bool ShowDataPoints
        {
            get => _showDataPoints;
            set => SetProperty(ref _showDataPoints, value);
        }

        private bool _isCursorActive;
        /// <summary>测量光标 Toggle（Skill #12），默认关闭</summary>
        public bool IsCursorActive
        {
            get => _isCursorActive;
            set
            {
                if (SetProperty(ref _isCursorActive, value))
                {
                    string log = $"[IsCursorActive Changed] OldValue={!value}, NewValue={value}\n";
                    System.IO.File.AppendAllText(@"C:\temp\debug.log", log);
                    
                    if (value)
                    {
                        // 互斥：激活测量光标时关闭差分光标
                        _isDiffCursorActive = false;
                        OnPropertyChanged(nameof(IsDiffCursorActive));
                        
                        // 激活时居中光标
                        log = $"[IsCursorActive Changed] Calling CenterCursorAction\n";
                        System.IO.File.AppendAllText(@"C:\temp\debug.log", log);
                        CenterCursorAction?.Invoke();
                    }
                    else
                    {
                        // 关闭时不需要特殊处理
                    }
                }
            }
        }

        private bool _isDiffCursorActive;
        /// <summary>差分光标 Toggle（Skill #13），默认关闭</summary>
        public bool IsDiffCursorActive
        {
            get => _isDiffCursorActive;
            set
            {
                if (SetProperty(ref _isDiffCursorActive, value))
                {
                    string log = $"[IsDiffCursorActive Changed] OldValue={!value}, NewValue={value}\n";
                    System.IO.File.AppendAllText(@"C:\temp\debug.log", log);
                    
                    if (value)
                    {
                        // 互斥：激活差分光标时关闭测量光标
                        _isCursorActive = false;
                        OnPropertyChanged(nameof(IsCursorActive));
                        
                        // 激活时居中差分光标
                        log = $"[IsDiffCursorActive Changed] Calling CenterDiffCursorsAction\n";
                        System.IO.File.AppendAllText(@"C:\temp\debug.log", log);
                        CenterDiffCursorsAction?.Invoke();
                    }
                }
            }
        }

        /// <summary>时间基准切换命令</summary>
        public RelayCommand ToggleTimeBaseCommand { get; }

        private bool _isAbsoluteTime;
        /// <summary>时间基准 Toggle，true=绝对时间 false=相对时间</summary>
        public bool IsAbsoluteTime
        {
            get => _isAbsoluteTime;
            set
            {
                if (SetProperty(ref _isAbsoluteTime, value))
                {
                    // 切换时间基准时自动设置基准时间
                    if (value)
                    {
                        // 启用绝对时间：设置基准时间为当前时间
                        AbsoluteTimeBase = DateTime.Now;
                    }
                    else
                    {
                        // 禁用绝对时间：清除基准时间
                        AbsoluteTimeBase = null;
                    }
                }
            }
        }

        private DateTime? _absoluteTimeBase;
        /// <summary>绝对时间基准时间</summary>
        public DateTime? AbsoluteTimeBase
        {
            get => _absoluteTimeBase;
            set => SetProperty(ref _absoluteTimeBase, value);
        }

        // ── 光标读数（阶段5实现） ──

        private double _cursorPosition;
        /// <summary>测量光标时间位置（秒）</summary>
        public double CursorPosition
        {
            get => _cursorPosition;
            set
            {
                if (SetProperty(ref _cursorPosition, value))
                {
                    UpdateCursorValues();
                    CursorTime = FormatTime(_cursorPosition);
                }
            }
        }

        private double _cursorAPosition;
        /// <summary>差分光标A时间位置（秒）</summary>
        public double CursorAPosition
        {
            get => _cursorAPosition;
            set
            {
                if (SetProperty(ref _cursorAPosition, value))
                {
                    UpdateDiffCursorValues();
                }
            }
        }

        private double _cursorBPosition;
        /// <summary>差分光标B时间位置（秒）</summary>
        public double CursorBPosition
        {
            get => _cursorBPosition;
            set
            {
                if (SetProperty(ref _cursorBPosition, value))
                {
                    UpdateDiffCursorValues();
                }
            }
        }

        private string _cursorTime = "--";
        /// <summary>光标时间显示</summary>
        public string CursorTime
        {
            get => _cursorTime;
            set => SetProperty(ref _cursorTime, value);
        }

        private string _deltaTime = "--";
        /// <summary>差分时间 Δt 显示</summary>
        public string DeltaTime
        {
            get => _deltaTime;
            set => SetProperty(ref _deltaTime, value);
        }

        // ── 命令 ──

        /// <summary>放大/还原（#1）</summary>
        public RelayCommand ToggleMaximizeCommand { get; }
        /// <summary>添加信号（#2）</summary>
        public RelayCommand AddSignalCommand { get; }
        /// <summary>更新/暂停（#3）</summary>
        public RelayCommand ToggleUpdateCommand { get; }
        /// <summary>Y轴模式切换（#4）</summary>
        public RelayCommand ToggleYAxisModeCommand { get; }
        /// <summary>滚动到起始（#5）</summary>
        public RelayCommand ScrollToStartCommand { get; }
        /// <summary>向左一步（#6）</summary>
        public RelayCommand ScrollLeftCommand { get; }
        /// <summary>向右一步（#7）</summary>
        public RelayCommand ScrollRightCommand { get; }
        /// <summary>滚动到结束（#8）</summary>
        public RelayCommand ScrollToEndCommand { get; }
        /// <summary>自适应显示（#9）</summary>
        public RelayCommand AutoFitCommand { get; }
        /// <summary>网格显示/隐藏（#10）</summary>
        public RelayCommand ToggleGridCommand { get; }
        /// <summary>点线/纯线切换（#11）</summary>
        public RelayCommand ToggleDataPointsCommand { get; }
        /// <summary>测量光标（#12）</summary>
        public RelayCommand ToggleCursorCommand { get; }
        /// <summary>差分光标（#13）</summary>
        public RelayCommand ToggleDiffCursorCommand { get; }

        // ── 控件操作委托（由 PlotView.xaml.cs 注入，实现 MVVM 与控件方法的桥接） ──

        /// <summary>滚动到起始位置的委托</summary>
        public Action? ScrollToStartAction { get; set; }
        /// <summary>向左滚动一步的委托</summary>
        public Action? ScrollLeftAction { get; set; }
        /// <summary>向右滚动一步的委托</summary>
        public Action? ScrollRightAction { get; set; }
        /// <summary>滚动到结束位置的委托</summary>
        public Action? ScrollToEndAction { get; set; }
        /// <summary>自适应显示所有数据的委托</summary>
        public Action? AutoFitAction { get; set; }
        /// <summary>放大/还原 MdiChildWindow 的委托</summary>
        public Action? ToggleMaximizeAction { get; set; }

        /// <summary>更新测量光标值的委托</summary>
        public Action<double>? UpdateCursorValuesAction { get; set; }

        /// <summary>更新差分光标值的委托</summary>
        public Action<double, double>? UpdateDiffCursorValuesAction { get; set; }

        /// <summary>将测量光标居中到当前视图的委托</summary>
        public Action? CenterCursorAction { get; set; }

        /// <summary>将差分光标居中到当前视图的委托</summary>
        public Action? CenterDiffCursorsAction { get; set; }

        /// <summary>当前模拟时间</summary>
        public double CurrentTime { get; set; }

        public PlotViewModel(ObservableCollection<SignalItemViewModel> signals)
        {
            Signals = signals;

            // 初始化时启用绝对时间基准
            IsAbsoluteTime = true;

            ToggleSignalListCommand = new RelayCommand(_ => ToggleSignalList());

            ToggleMaximizeCommand = new RelayCommand(_ => ToggleMaximizeAction?.Invoke());
            AddSignalCommand = new RelayCommand(_ => { /* 阶段5实现：弹出信号选择对话框 */ });
            ToggleUpdateCommand = new RelayCommand(_ => 
            {
                _isPausedByUser = !_isPausedByUser;
                // 直接设置 _isUpdating，避免 setter 的副作用
                SetProperty(ref _isUpdating, !_isPausedByUser, nameof(IsUpdating));
            });
            ToggleYAxisModeCommand = new RelayCommand(_ => IsListMode = !IsListMode);
            ScrollToStartCommand = new RelayCommand(_ => ScrollToStartAction?.Invoke());
            ScrollLeftCommand = new RelayCommand(_ => ScrollLeftAction?.Invoke());
            ScrollRightCommand = new RelayCommand(_ => ScrollRightAction?.Invoke());
            ScrollToEndCommand = new RelayCommand(_ => ScrollToEndAction?.Invoke());
            AutoFitCommand = new RelayCommand(_ => AutoFitAction?.Invoke());
            ToggleGridCommand = new RelayCommand(_ => ShowGrid = !ShowGrid);
            ToggleDataPointsCommand = new RelayCommand(_ => ShowDataPoints = !ShowDataPoints);
            ToggleCursorCommand = new RelayCommand(_ => 
            {
                // 由于 ToggleButton 的 IsChecked 绑定会自动处理状态切换，
                // 这里只需要记录日志
                string log = $"[ToggleCursorCommand] Executed\n";
                System.IO.File.AppendAllText(@"C:\temp\debug.log", log);
            });
            ToggleDiffCursorCommand = new RelayCommand(_ => 
            {
                // 由于 ToggleButton 的 IsChecked 绑定会自动处理状态切换，
                // 这里只需要记录日志
                string log = $"[ToggleDiffCursorCommand] Executed\n";
                System.IO.File.AppendAllText(@"C:\temp\debug.log", log);
            });
            ToggleTimeBaseCommand = new RelayCommand(_ => IsAbsoluteTime = !IsAbsoluteTime);
        }

        /// <summary>切换信号列表面板显示/隐藏</summary>
        private void ToggleSignalList()
        {
            System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[ToggleSignalList] Starting - IsSignalListVisible: {IsSignalListVisible}, CurrentWidth: {SignalListWidth.Value}, LastWidth: {_lastSignalListWidth}\n");
            if (IsSignalListVisible)
            {
                if (SignalListWidth.Value > 0)
                    _lastSignalListWidth = SignalListWidth.Value;
                SignalListWidth = new GridLength(0);
                IsSignalListVisible = false;
                System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[ToggleSignalList] Hidden signal list\n");
            }
            else
            {
                SignalListWidth = new GridLength(_lastSignalListWidth);
                IsSignalListVisible = true;
                System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[ToggleSignalList] Shown signal list\n");
            }
        }

        /// <summary>更新测量光标的值显示</summary>
        private void UpdateCursorValues()
        {
            // 由控件层实现：根据光标时间位置计算各信号值
            UpdateCursorValuesAction?.Invoke(_cursorPosition);
        }

        /// <summary>更新差分光标的值显示</summary>
        private void UpdateDiffCursorValues()
        {
            double deltaTime = Math.Abs(_cursorBPosition - _cursorAPosition);
            DeltaTime = FormatTimeDelta(deltaTime);
            // 由控件层实现：根据A、B光标时间位置计算各信号差分值
            UpdateDiffCursorValuesAction?.Invoke(_cursorAPosition, _cursorBPosition);
        }

        /// <summary>格式化时间显示</summary>
        private string FormatTime(double seconds)
        {
            if (IsAbsoluteTime && AbsoluteTimeBase.HasValue)
            {
                // 绝对时间：显示完整时间戳 年/月/日 时:分:秒.毫秒
                DateTime absoluteTime = AbsoluteTimeBase.Value.AddSeconds(seconds);
                return $"{absoluteTime.Year}/{absoluteTime.Month:D2}/{absoluteTime.Day:D2} {absoluteTime.Hour:D2}:{absoluteTime.Minute:D2}:{absoluteTime.Second:D2}.{absoluteTime.Millisecond:D3}";
            }
            else
            {
                // 相对时间：显示秒/毫秒格式
                if (seconds < 0.001)
                    return $"{seconds * 1000:F1}ms";
                else if (seconds < 1)
                    return $"{seconds * 1000:F0}ms";
                else if (seconds < 60)
                    return $"{seconds:F2}s";
                else
                {
                    int minutes = (int)(seconds / 60);
                    double remainingSeconds = seconds % 60;
                    return $"{minutes}:{remainingSeconds:F2}";
                }
            }
        }

        /// <summary>格式化时间差显示</summary>
        private string FormatTimeDelta(double seconds)
        {
            if (seconds < 0.001)
            {
                // < 1ms：显示毫秒
                return $"Δt = {seconds * 1000:F1}ms";
            }
            else if (seconds < 1)
            {
                // 1ms ~ 1s：显示毫秒
                return $"Δt = {seconds * 1000:F0}ms";
            }
            else if (seconds < 60)
            {
                // 1s ~ 60s：显示秒.毫秒
                return $"Δt = {seconds:F3}s";
            }
            else if (seconds < 3600)
            {
                // 1min ~ 60min：显示分钟 秒.毫秒
                int minutes = (int)(seconds / 60);
                double remainingSeconds = seconds % 60;
                return $"Δt = {minutes}分 {remainingSeconds:F3}s";
            }
            else
            {
                // >= 1hour：显示小时:分钟 秒.毫秒
                int hours = (int)(seconds / 3600);
                int minutes = (int)((seconds % 3600) / 60);
                double remainingSeconds = seconds % 60;
                return $"Δt = {hours}:{minutes:D2} {remainingSeconds:F3}s";
            }
        }
    }
}
