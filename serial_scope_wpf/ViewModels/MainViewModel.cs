using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using serial_scope_wpf.Services;
using serial_scope_wpf.Models;
using serial_scope_wpf.ViewModels.Base;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// 主窗口 ViewModel
    /// 管理布局、工具栏、状态栏、串口配置、子页面 ViewModel
    /// 管理5个可停靠面板的生命周期和布局模式切换
    /// </summary>
    public sealed class MainViewModel : ObservableObject
    {
        // ── 串口配置（工具栏） ──
        private string _selectedPort = "COM3";
        private string _selectedBaudRate = "115200";
        private bool _isConnected;

        // ── 状态栏 ──
        private string _connectionStatus = "未连接";
        private Brush _connectionIndicator = Brushes.Red;
        private int _rxCount;
        private int _txCount;
        private int _errorCount;
        private double _bufferUsage;
        private string _dataRate = "0 KB/s";
        private string _runTime = "00:00:00";

        // ── 布局模式 ──
        private string _layoutMode = "Cascade";

        // ── 模拟数据生成 ──
        private readonly DispatcherTimer _mockDataTimer;
        private double _mockTime;
        private int _traceIndex;
        private readonly DateTime _baseTime; // 系统时间基准时间

        // ── 集合 ──
        public ObservableCollection<SignalItemViewModel> Signals { get; } = new();
        public ObservableCollection<TraceEntryViewModel> TraceEntries { get; } = new();
        public ObservableCollection<ReplayFileViewModel> ReplayFiles { get; } = new();
        public ObservableCollection<string> AvailablePorts { get; } = new() { "COM1", "COM3", "COM5", "COM8" };
        public ObservableCollection<string> AvailableBaudRates { get; } = new() { "9600", "19200", "38400", "57600", "115200", "230400", "460800", "921600" };

        // ── 子 ViewModel ──
        public PlotViewModel PlotViewModel { get; }
        public TraceViewModel TraceViewModel { get; }
        public ReplayViewModel ReplayViewModel { get; }
        public DbcSendViewModel DbcSendViewModel { get; }
        public RawSendViewModel RawSendViewModel { get; }

        // ── 面板管理 ──
        /// <summary>所有可停靠面板的集合</summary>
        public ObservableCollection<DockPanelViewModel> DockPanels { get; } = new();

        /// <summary>Plot 面板</summary>
        public DockPanelViewModel PlotPanel { get; }
        /// <summary>Trace 面板</summary>
        public DockPanelViewModel TracePanel { get; }
        /// <summary>DBC 发送面板</summary>
        public DockPanelViewModel DbcSendPanel { get; }
        /// <summary>普通发送面板</summary>
        public DockPanelViewModel RawSendPanel { get; }
        /// <summary>回放面板</summary>
        public DockPanelViewModel ReplayPanel { get; }

        // ── 命令 ──
        public RelayCommand StartCommand { get; }
        public RelayCommand StopCommand { get; }
        public RelayCommand ResetCommand { get; }
        public RelayCommand ConnectCommand { get; }
        public RelayCommand SetLayoutCommand { get; }
        public RelayCommand OpenSettingsCommand { get; }
        /// <summary>显示指定面板命令（参数为 PanelId）</summary>
        public RelayCommand ShowPanelCommand { get; }
        /// <summary>显示所有面板</summary>
        public RelayCommand ShowAllPanelsCommand { get; }

        public MainViewModel()
        {
            // 初始化基准时间为当前系统时间
            _baseTime = DateTime.Now;

            StartCommand = new RelayCommand(_ => { /* 阶段2实现 */ });
            StopCommand = new RelayCommand(_ => { /* 阶段2实现 */ });
            ResetCommand = new RelayCommand(_ => { /* 阶段2实现 */ });
            ConnectCommand = new RelayCommand(_ => ToggleConnection());
            SetLayoutCommand = new RelayCommand(p => { if (p is string m) LayoutMode = m; });
            OpenSettingsCommand = new RelayCommand(_ => OpenSettings());
            ShowPanelCommand = new RelayCommand(p =>
            {
                if (p is string panelId)
                    ShowPanel(panelId);
            });
            ShowAllPanelsCommand = new RelayCommand(_ => ShowAllPanels());

            LoadSignals();
            LoadTraceEntries();
            LoadReplayFiles();

            PlotViewModel = new PlotViewModel(Signals);
            TraceViewModel = new TraceViewModel(TraceEntries, _baseTime);
            ReplayViewModel = new ReplayViewModel(ReplayFiles);
            DbcSendViewModel = new DbcSendViewModel();
            RawSendViewModel = new RawSendViewModel();

            // ── 初始化5个可停靠面板 ──
            PlotPanel = new DockPanelViewModel("Plot", "Plot", "\uE9D9") { Content = PlotViewModel };
            TracePanel = new DockPanelViewModel("Trace", "Trace", "\uE7BC") { Content = TraceViewModel };
            DbcSendPanel = new DockPanelViewModel("DbcSend", "DBC发送", "\uE724") { Content = DbcSendViewModel };
            RawSendPanel = new DockPanelViewModel("RawSend", "普通发送", "\uE8F3") { Content = RawSendViewModel };
            ReplayPanel = new DockPanelViewModel("Replay", "回放", "\uE768") { Content = ReplayViewModel };

            DockPanels.Add(PlotPanel);
            DockPanels.Add(TracePanel);
            DockPanels.Add(DbcSendPanel);
            DockPanels.Add(RawSendPanel);
            DockPanels.Add(ReplayPanel);

            ApplySignalPalette();

            // ── 初始化模拟数据生成器 ──
            _mockDataTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(200) // 每200ms生成一条数据
            };
            _mockDataTimer.Tick += OnMockDataTimerTick;
            _mockDataTimer.Start();
        }

        // ── 串口配置属性 ──

        public string SelectedPort
        {
            get => _selectedPort;
            set => SetProperty(ref _selectedPort, value);
        }

        public string SelectedBaudRate
        {
            get => _selectedBaudRate;
            set => SetProperty(ref _selectedBaudRate, value);
        }

        public bool IsConnected
        {
            get => _isConnected;
            set
            {
                if (SetProperty(ref _isConnected, value))
                {
                    ConnectionStatus = value ? "已连接" : "未连接";
                    ConnectionIndicator = value ? Brushes.Green : Brushes.Red;
                }
            }
        }

        // ── 状态栏属性 ──

        public string ConnectionStatus
        {
            get => _connectionStatus;
            set => SetProperty(ref _connectionStatus, value);
        }

        public Brush ConnectionIndicator
        {
            get => _connectionIndicator;
            set => SetProperty(ref _connectionIndicator, value);
        }

        public int RxCount
        {
            get => _rxCount;
            set => SetProperty(ref _rxCount, value);
        }

        public int TxCount
        {
            get => _txCount;
            set => SetProperty(ref _txCount, value);
        }

        public int ErrorCount
        {
            get => _errorCount;
            set => SetProperty(ref _errorCount, value);
        }

        public double BufferUsage
        {
            get => _bufferUsage;
            set => SetProperty(ref _bufferUsage, value);
        }

        public string DataRate
        {
            get => _dataRate;
            set => SetProperty(ref _dataRate, value);
        }

        public string RunTime
        {
            get => _runTime;
            set => SetProperty(ref _runTime, value);
        }

        // ── 布局 ──

        public string LayoutMode
        {
            get => _layoutMode;
            set => SetProperty(ref _layoutMode, value);
        }

        // ── 私有方法 ──

        private void ToggleConnection()
        {
            IsConnected = !IsConnected;
            // 阶段2：接入 SerialService 实现真实连接/断开
        }

        /// <summary>显示指定面板（如果已关闭则恢复为停靠状态）</summary>
        private void ShowPanel(string panelId)
        {
            var panel = DockPanels.FirstOrDefault(p => p.PanelId == panelId);
            if (panel != null && panel.IsClosed)
            {
                panel.State = PanelState.Docked;
            }
        }

        /// <summary>显示所有面板（将所有关闭的面板恢复）并重新排列</summary>
        private void ShowAllPanels()
        {
            foreach (var panel in DockPanels)
            {
                if (panel.IsClosed)
                {
                    panel.State = PanelState.Docked;
                }
            }
            // 触发重新排列
            var current = LayoutMode;
            OnPropertyChanged(nameof(LayoutMode));
        }

        private void LoadSignals()
        {
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_AdvSts", Value = "active" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_ScanSts", Value = "active" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_Connected_1", Value = "no active" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_BLE_Polling_RSSI", Value = "-254", Unit = "dBm" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_TBOX_CDCU_RTCDate_Second", Value = "23", Unit = "s" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_RstCntr", Value = "1" }));
        }

        private void LoadTraceEntries()
        {
            // 删除预设的Trace数据，让Trace页面从空的开始
            // 这样可以更好地观察模拟数据生成的效果
        }

        private void LoadReplayFiles()
        {
            ReplayFiles.Add(new ReplayFileViewModel(new ReplayFile
            {
                FileName = "can_20250214134447.asc",
                StartTime = "2025-02-14 13:44:50",
                EndTime = "2025-02-14 13:46:19",
                SendStatus = "无",
                FilePath = "D:/Project/companyProject/D01A/日志/can_20250214134447.asc"
            }));
            ReplayFiles.Add(new ReplayFileViewModel(new ReplayFile
            {
                FileName = "log_20250215_ble.slog",
                StartTime = "2025-02-15 08:30:00",
                EndTime = "2025-02-15 09:15:00",
                SendStatus = "无",
                FilePath = "D:/Project/logs/log_20250215_ble.slog"
            }));
        }

        /// <summary>
        /// 按信号的固定位置索引分配颜色，颜色一旦分配不再改变
        /// 不受 IsVisible 影响，避免勾选/取消导致后续信号颜色串位
        /// </summary>
        private void ApplySignalPalette()
        {
            var palette = new ColorPaletteService().GetDefaultPalette();
            for (int i = 0; i < Signals.Count; i++)
            {
                Signals[i].Color = palette[i % palette.Length];
            }
        }

        /// <summary>
        /// 模拟数据定时器回调：生成Trace数据并更新Plot信号
        /// </summary>
        private void OnMockDataTimerTick(object? sender, EventArgs e)
        {
            _mockTime += 0.2; // 每次增加0.2秒
            _traceIndex++;

            // 更新Plot时间
            PlotViewModel.CurrentTime = _mockTime;

            // 生成模拟Trace数据（BLE协议格式）
            var traceEntry = GenerateMockTraceEntry();
            if (traceEntry != null)
            {
                TraceViewModel.AddTraceEntry(traceEntry);
            }

            // 更新Plot信号数据
            UpdatePlotSignals();
        }

        /// <summary>
        /// 生成模拟Trace条目
        /// </summary>
        private TraceEntryViewModel? GenerateMockTraceEntry()
        {
            // 随机选择帧类型
            var frameTypes = new[]
            {
                ("0x33E", "BLE_Status", 16),
                ("0x1F0", "MCU_Debug", 8),
                ("0x03", "BLE_RSSI", 4)
            };

            var random = new Random();
            var frameType = frameTypes[random.Next(frameTypes.Length)];
            var frameId = frameType.Item1;
            var frameName = frameType.Item2;
            var length = frameType.Item3;

            // 生成随机数据
            var data = new byte[length];
            random.NextBytes(data);

            // 特殊处理某些帧的数据
            if (frameName == "BLE_Status")
            {
                // BLE状态帧：模拟一些状态数据
                data[0] = (byte)(Math.Sin(_mockTime) > 0 ? 1 : 0); // AdvSts
                data[1] = (byte)(Math.Sin(_mockTime * 0.8) > 0 ? 1 : 0); // ScanSts
                data[2] = (byte)((_mockTime % 5) > 3 ? 1 : 0); // Connected
                data[3] = (byte)(-80 + Math.Sin(_mockTime * 1.2) * 25); // RSSI
            }
            else if (frameName == "BLE_RSSI")
            {
                // RSSI帧：只包含RSSI值
                data[0] = (byte)(-80 + Math.Sin(_mockTime * 1.2) * 25);
            }

            // 转换为十六进制字符串
            var dataString = BitConverter.ToString(data).Replace("-", " ");

            var traceEntry = new TraceEntry
            {
                Index = _traceIndex,
                TimeStamp = $"{_mockTime:F3}",
                Channel = "0",
                FrameId = frameId,
                FrameName = frameName,
                Direction = "Rx",
                Length = length.ToString(),
                Data = dataString,
                CheckStatus = "OK",
                RawData = data
            };

            return new TraceEntryViewModel(traceEntry);
        }

        /// <summary>
        /// 更新Plot信号数据
        /// </summary>
        private void UpdatePlotSignals()
        {
            foreach (var signal in Signals)
            {
                double value = 0.0;

                if (signal.Name.Contains("AdvSts"))
                {
                    value = Math.Sin(_mockTime * 3.0) > 0.3 ? 1.0 : 0.0;
                }
                else if (signal.Name.Contains("ScanSts"))
                {
                    value = Math.Sin(_mockTime * 2.0 + 0.7) > 0.5 ? 1.0 : 0.0;
                }
                else if (signal.Name.Contains("Connected"))
                {
                    value = (_mockTime % 5.0) > 3.0 ? 1.0 : 0.0;
                }
                else if (signal.Name.Contains("RSSI"))
                {
                    value = -80 + Math.Sin(_mockTime * 1.2) * 25 + Math.Cos(_mockTime * 0.4) * 15;
                }
                else if (signal.Name.Contains("Second"))
                {
                    value = (_mockTime * 2) % 60;
                }
                else if (signal.Name.Contains("RstCntr"))
                {
                    value = Math.Floor(_mockTime / 3.0) % 10;
                }

                signal.Value = FormatSignalValue(value, signal.Unit);
            }
        }

        /// <summary>
        /// 格式化信号值显示
        /// </summary>
        private string FormatSignalValue(double value, string unit)
        {
            if (unit == "dBm")
            {
                return $"{value:F1}";
            }
            else if (unit == "V" || unit == "A")
            {
                return $"{value:F3}";
            }
            else if (unit == "bytes")
            {
                return $"{value:F0}";
            }
            else
            {
                return $"{value:F2}";
            }
        }

        /// <summary>
        /// 打开设置对话框
        /// </summary>
        private void OpenSettings()
        {
            var settingsDialog = new Views.SettingsDialog();
            settingsDialog.Owner = Application.Current.MainWindow;
            settingsDialog.ShowDialog();
        }
    }
}
