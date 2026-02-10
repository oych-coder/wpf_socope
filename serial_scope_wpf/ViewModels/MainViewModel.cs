using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;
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
            StartCommand = new RelayCommand(_ => { /* 阶段2实现 */ });
            StopCommand = new RelayCommand(_ => { /* 阶段2实现 */ });
            ResetCommand = new RelayCommand(_ => { /* 阶段2实现 */ });
            ConnectCommand = new RelayCommand(_ => ToggleConnection());
            SetLayoutCommand = new RelayCommand(p => { if (p is string m) LayoutMode = m; });
            OpenSettingsCommand = new RelayCommand(_ => { /* 阶段5实现 */ });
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
            TraceViewModel = new TraceViewModel(TraceEntries);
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
            foreach (var signal in Signals)
            {
                signal.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(signal.IsVisible))
                    {
                        ApplySignalPalette();
                    }
                };
            }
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
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_BLE_Polling_RSSI", Value = "-254" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_Connected_2", Value = "--" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_Connected_3", Value = "--" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_HeartBeat", Value = "--" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_IndicateEnable_1", Value = "--" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_IndicateEnable_2", Value = "--" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_IndicateEnable_3", Value = "--" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_Role_1", Value = "--" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_Role_2", Value = "--" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_Role_3", Value = "--" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_SwVer", Value = "--" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_UserRstRsn", Value = "90" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_TBOX_CDCU_RTCDate_Hour", Value = "10" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_TBOX_CDCU_RTCDate_Minute", Value = "18" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_TBOX_CDCU_RTCDate_Second", Value = "23" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_BLE_RSSI_KEY2", Value = "--" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_BLE_RSSI_KEY3", Value = "--" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_RstCntr", Value = "1" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MMCU_RstBleCntr", Value = "0" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MMCU_RstBleRsn", Value = "0" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MMCU_RstSource", Value = "6" }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MMCU_SelfRstRsn", Value = "0" }));
        }

        private void LoadTraceEntries()
        {
            // Mock 多条 Trace 数据（含帧名称、校验状态）
            TraceEntries.Add(new TraceEntryViewModel(new TraceEntry
            {
                Index = 9974, TimeStamp = "7079.521000", Channel = "0",
                FrameId = "0x33E", FrameName = "BLE_Status", Direction = "Rx",
                Length = "16", Data = "00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00",
                CheckStatus = "OK"
            }));
            TraceEntries.Add(new TraceEntryViewModel(new TraceEntry
            {
                Index = 9975, TimeStamp = "7079.625000", Channel = "0",
                FrameId = "0x1F0", FrameName = "MCU_Debug", Direction = "Rx",
                Length = "8", Data = "5A 01 02 03 04 05 06 07",
                CheckStatus = "OK"
            }));
            TraceEntries.Add(new TraceEntryViewModel(new TraceEntry
            {
                Index = 9976, TimeStamp = "7079.730000", Channel = "0",
                FrameId = "0x03", FrameName = "BLE_RSSI", Direction = "Tx",
                Length = "4", Data = "AA 55 03 D2",
                CheckStatus = "Error"
            }));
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

        private void ApplySignalPalette()
        {
            var palette = new ColorPaletteService().GetDefaultPalette();
            var index = 0;
            foreach (var signal in Signals)
            {
                if (signal.IsVisible)
                {
                    if (index < palette.Length)
                        signal.Color = palette[index];
                    index++;
                }
                else
                {
                    signal.Color = Brushes.LightGray;
                }
            }
        }

    }
}
