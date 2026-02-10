using System.Collections.ObjectModel;
using System.Windows;
using serial_scope_wpf.ViewModels.Base;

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
        private GridLength _signalListWidth = new GridLength(280);
        private double _lastSignalListWidth = 280;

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
                if (SetProperty(ref _signalListWidth, value))
                {
                    if (value.Value > 0)
                        _lastSignalListWidth = value.Value;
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
        /// <summary>更新/暂停 Toggle（Skill #3），默认更新中</summary>
        public bool IsUpdating
        {
            get => _isUpdating;
            set => SetProperty(ref _isUpdating, value);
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
                if (SetProperty(ref _isCursorActive, value) && value)
                {
                    // 互斥：激活测量光标时关闭差分光标
                    IsDiffCursorActive = false;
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
                if (SetProperty(ref _isDiffCursorActive, value) && value)
                {
                    // 互斥：激活差分光标时关闭测量光标
                    IsCursorActive = false;
                }
            }
        }

        // ── 光标读数（阶段5实现） ──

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

        public PlotViewModel(ObservableCollection<SignalItemViewModel> signals)
        {
            Signals = signals;

            ToggleSignalListCommand = new RelayCommand(_ => ToggleSignalList());

            ToggleMaximizeCommand = new RelayCommand(_ => ToggleMaximizeAction?.Invoke());
            AddSignalCommand = new RelayCommand(_ => { /* 阶段5实现：弹出信号选择对话框 */ });
            ToggleUpdateCommand = new RelayCommand(_ => IsUpdating = !IsUpdating);
            ToggleYAxisModeCommand = new RelayCommand(_ => IsListMode = !IsListMode);
            ScrollToStartCommand = new RelayCommand(_ => ScrollToStartAction?.Invoke());
            ScrollLeftCommand = new RelayCommand(_ => ScrollLeftAction?.Invoke());
            ScrollRightCommand = new RelayCommand(_ => ScrollRightAction?.Invoke());
            ScrollToEndCommand = new RelayCommand(_ => ScrollToEndAction?.Invoke());
            AutoFitCommand = new RelayCommand(_ => AutoFitAction?.Invoke());
            ToggleGridCommand = new RelayCommand(_ => ShowGrid = !ShowGrid);
            ToggleDataPointsCommand = new RelayCommand(_ => ShowDataPoints = !ShowDataPoints);
            ToggleCursorCommand = new RelayCommand(_ => IsCursorActive = !IsCursorActive);
            ToggleDiffCursorCommand = new RelayCommand(_ => IsDiffCursorActive = !IsDiffCursorActive);
        }

        /// <summary>切换信号列表面板显示/隐藏</summary>
        private void ToggleSignalList()
        {
            if (IsSignalListVisible)
            {
                if (SignalListWidth.Value > 0)
                    _lastSignalListWidth = SignalListWidth.Value;
                SignalListWidth = new GridLength(0);
                IsSignalListVisible = false;
            }
            else
            {
                SignalListWidth = new GridLength(_lastSignalListWidth);
                IsSignalListVisible = true;
            }
        }
    }
}
