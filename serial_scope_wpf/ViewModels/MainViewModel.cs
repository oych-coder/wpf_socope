using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using serial_scope_wpf.Services;
using serial_scope_wpf.Models;
using serial_scope_wpf.ViewModels.Base;
using serial_scope_wpf.Infrastructure.Logging;
using serial_scope_wpf.Infrastructure.Config;
using serial_scope_wpf.Helpers;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>数据源模式枚举</summary>
    public enum DataSourceMode
    {
        Serial,     // 串口数据
        Playback    // 回放数据
    }

    /// <summary>
    /// 主窗口 ViewModel
    /// 管理布局、工具栏、状态栏、串口配置、子页面 ViewModel
    /// 管理5个可停靠面板的生命周期和布局模式切换
    /// </summary>
    public sealed class MainViewModel : ObservableObject
    {
        // ── 全局暂停标志（由工具栏按钮控制） ──
        private bool _isPausedAll = false;
        /// <summary>是否全局暂停（true = 暂停 Trace 更新 & 停止 Plot 自动更新）</summary>
        public bool IsPausedAll
        {
            get => _isPausedAll;
            set => SetProperty(ref _isPausedAll, value);
        }
        // ── 数据源模式 ──
        private DataSourceMode _dataSourceMode = DataSourceMode.Serial;
        // ── 串口配置（工具栏） ──
        private SerialPortInfo _selectedPort = new SerialPortInfo { PortName = "COM3", DisplayName = "COM3" };
        private string _selectedBaudRate = "115200";
        private bool _isConnected;
        private string _connectedPortInfo = "未连接";

        // ── 状态栏 ──
        private string _connectionStatus = "未连接";
        private Brush _connectionIndicator = Brushes.Red;
        private int _rxCount;
        private int _txCount;
        private int _errorCount;
        private Brush _txIndicator = Brushes.Gray;
        private Brush _rxIndicator = Brushes.Gray;
        private string _statusMessage = "就绪";


        // ── 数据源模式 ──
        /// <summary>当前数据源模式</summary>
        public DataSourceMode DataSourceMode
        {
            get => _dataSourceMode;
            set
            {
                if (_dataSourceMode != value)
                {
                    _dataSourceMode = value;
                    OnPropertyChanged();
                    OnDataSourceModeChanged();
                }
            }
        }

        private void ExecuteClear()
        {
            // Ensure UI thread
            if (System.Windows.Application.Current?.Dispatcher != null)
            {
                System.Windows.Application.Current.Dispatcher.Invoke(() =>
                {
                    try
                    {
                        TraceViewModel?.Clear();
                        PlotViewModel?.Clear();
                        StatusMessage = "已清空 Trace 与 Plot 数据";
                    }
                    catch (Exception ex)
                    {
                        AppLogger.Error("Clear command failed", ex);
                        StatusMessage = "清空操作失败";
                    }
                });
            }
            else
            {
                TraceViewModel?.Clear();
                PlotViewModel?.Clear();
            }
        }

        private bool CanExecuteClear()
        {
            bool traceHas = (TraceEntries?.Count ?? 0) > 0;
            bool plotHas = (Signals?.Count ?? 0) > 0; // conservative
            return traceHas || plotHas;
        }

        private void ExecuteToggleTimeDisplay()
        {
            if (System.Windows.Application.Current?.Dispatcher != null)
            {
                System.Windows.Application.Current.Dispatcher.Invoke(() =>
                {
                    TraceViewModel?.ToggleTimeDisplayFormat();
                    PlotViewModel?.ToggleTimeDisplayFormat();
                });
            }
            else
            {
                TraceViewModel?.ToggleTimeDisplayFormat();
                PlotViewModel?.ToggleTimeDisplayFormat();
            }
        }

        private bool CanExecuteToggleTimeDisplay()
        {
            return (TraceViewModel?.CanToggleTimeDisplay ?? false) || (PlotViewModel?.CanToggleTimeDisplay ?? false);
        }

        // ── 布局模式 ──
        private string _layoutMode = "DataControl";

        // ── 配置文件路径 ──
        private string _configFilePath = "未选择配置文件";

    // ── 串口刷新定时器 ──
    private readonly DispatcherTimer _portRefreshTimer;
    private readonly DateTime _baseTime; // 系统时间基准时间

        // ── 服务 ──
        private readonly ISerialService _serialService;
        private readonly IProtocolParser _protocolParser;
        private readonly SignalMappingService _mappingService;
        private readonly ExternalFileManager _externalFileManager;
        private readonly IDbcSender _dbcSender;
        private readonly ILogFileService _logFileService;
    private readonly ISendListConfigService _sendListConfigService;
    // 串口协议帧日志文件路径（仅记录满足协议帧格式的数据）
    private string _serialFrameLogFilePath;
    private const long SerialFrameLogMaxBytes = 100L * 1024L * 1024L; // 100MB

        // ── 集合 ──
        public ObservableCollection<SignalItemViewModel> Signals { get; } = new();
        public ObservableCollection<TraceEntryViewModel> TraceEntries { get; } = new();
        public ObservableCollection<ReplayFileViewModel> ReplayFiles { get; } = new();
        public ObservableCollection<SerialPortInfo> AvailablePorts { get; } = new();
        public ObservableCollection<string> AvailableBaudRates { get; } = new() { "9600", "19200", "38400", "57600", "115200", "230400", "460800", "921600" };

        // ── 子 ViewModel ──
        public PlotViewModel PlotViewModel { get; }
        public TraceViewModel TraceViewModel { get; }
        public SendReplayViewModel SendReplayViewModel { get; }

        // ── 面板管理 ──
        /// <summary>所有可停靠面板的集合</summary>
        public ObservableCollection<DockPanelViewModel> DockPanels { get; } = new();

        /// <summary>Plot 面板</summary>
        public DockPanelViewModel PlotPanel { get; }
        /// <summary>Trace 面板</summary>
        public DockPanelViewModel TracePanel { get; }
        /// <summary>发送/回放面板</summary>
        public DockPanelViewModel SendReplayPanel { get; }

        // ── 命令 ──
        public AsyncRelayCommand ConnectCommand { get; }
        public RelayCommand SetLayoutCommand { get; }
        public RelayCommand ShowPanelCommand { get; }
        /// <summary>选择配置文件</summary>
        public RelayCommand SelectConfigFileCommand { get; }
    /// <summary>清空 Trace 与 Plot（集中命令）</summary>
    public RelayCommand ClearCommand { get; }
    /// <summary>全局暂停/恢复（控制 Plot 更新 与 Trace 暂停）</summary>
    public RelayCommand TogglePauseAllCommand { get; }
        /// <summary>切换到串口模式</summary>
        public RelayCommand SwitchToSerialModeCommand { get; }
        /// <summary>切换到回放模式</summary>
    /// <summary>切换时间显示格式（集中命令）</summary>
    public RelayCommand ToggleTimeDisplayModeCommand { get; }
        public RelayCommand SwitchToPlaybackModeCommand { get; }
        
        public AsyncRelayCommand SaveTraceLogCommand { get; }

        public MainViewModel()
        {
            // 初始化基准时间为当前系统时间
            _baseTime = DateTime.Now;

            // 初始化服务
            _serialService = new SerialService();
            _protocolParser = new ProtocolParser();
            _dbcSender = new DbcSender(_serialService);
            _logFileService = new LogFileService();
            _sendListConfigService = new SendListConfigService();
            // 初始化串口协议帧日志文件路径
            _serialFrameLogFilePath = _logFileService.GetDefaultSerialFrameLogFilePath();

            // 初始化外部文件管理器
            _externalFileManager = new ExternalFileManager(new DbcParser(), _protocolParser);
            _mappingService = new SignalMappingService();
            _externalFileManager.SetSignalMappingService(_mappingService);

            // 初始化串口列表
            RefreshAvailablePorts();

            // 加载应用配置
            LoadAppSettings();

            EnsureConfigFilePath();

            // 加载外部文件
            Task.Run(async () => await _externalFileManager.LoadAllFilesAsync()).Wait();
            ReloadSignalMappingsAndSignals();
            _serialService.ConnectionStatusChanged += OnConnectionStatusChanged;
            // 注意：DataReceived和DataSent事件在连接成功时注册，断开时取消注册
            ConnectCommand = new AsyncRelayCommand(async _ => await ToggleConnectionAsync());
            SetLayoutCommand = new RelayCommand(p => { if (p is string m) LayoutMode = m; });
            ShowPanelCommand = new RelayCommand(p =>
            {
                if (p is string panelId)
                    ShowPanel(panelId);
            });
            SelectConfigFileCommand = new RelayCommand(_ => SelectConfigFile());
            SwitchToSerialModeCommand = new RelayCommand(_ => DataSourceMode = DataSourceMode.Serial);
            SwitchToPlaybackModeCommand = new RelayCommand(_ => DataSourceMode = DataSourceMode.Playback);
            SaveTraceLogCommand = new AsyncRelayCommand(async _ => await SaveTraceLogAsync());

            LoadTraceEntries();
            LoadReplayFiles();

            PlotViewModel = new PlotViewModel(Signals);
            TraceViewModel = new TraceViewModel(TraceEntries, _baseTime, _logFileService);
            
            // 设置子ViewModel的MainViewModel引用，用于数据源模式切换
            TraceViewModel.MainViewModel = this;
            PlotViewModel.MainViewModel = this;

            // 中央命令：清空 Plot 与 Trace（将转发到子 ViewModel）
            ClearCommand = new RelayCommand(_ => ExecuteClear(), _ => CanExecuteClear());

            // 中央命令：全局暂停/恢复（控制 Plot 更新 与 Trace 暂停）
            TogglePauseAllCommand = new RelayCommand(_ =>
            {
                // IsPausedAll 由 ToggleButton 的 TwoWay 绑定自动翻转
                // Propagate to sub viewmodels
                try
                {
                    if (TraceViewModel != null)
                        TraceViewModel.IsPaused = IsPausedAll;
                }
                catch { }
                try
                {
                    if (PlotViewModel != null)
                        PlotViewModel.ApplyGlobalPause(IsPausedAll);
                }
                catch { }
            });

            // 中央命令：切换时间显示格式（转发到子 ViewModel）
            ToggleTimeDisplayModeCommand = new RelayCommand(_ => ExecuteToggleTimeDisplay(), _ => CanExecuteToggleTimeDisplay());

            // 当 TraceEntries 变化时，更新 ClearCommand 的可用性
            TraceEntries.CollectionChanged += (s, e) => ClearCommand.RaiseCanExecuteChanged();
            // 当 Signals 变化时，也触发 ClearCommand 可用性刷新（Plot 可能有数据）
            Signals.CollectionChanged += (s, e) => ClearCommand.RaiseCanExecuteChanged();
            
            // 将 PlotViewModel 一并传入 ReplayViewModel，使回放帧可以驱动 Plot 数据
            var replayViewModel = new ReplayViewModel(ReplayFiles, TraceViewModel, PlotViewModel, _mappingService);
            var dbcSendViewModel = new DbcSendViewModel(_serialService, _dbcSender, _externalFileManager, _sendListConfigService);
            var rawSendViewModel = new RawSendViewModel(_serialService, _sendListConfigService);
            SendReplayViewModel = new SendReplayViewModel(dbcSendViewModel, rawSendViewModel, replayViewModel);

            // 设置ReplayViewModel的帧名称回调
            replayViewModel.GetFrameNameCallback = GetFrameNameById;

            // ── 初始化3个可停靠面板 ──
            PlotPanel = new DockPanelViewModel("Plot", "Plot", "\uE9D9") { Content = PlotViewModel };
            TracePanel = new DockPanelViewModel("Trace", "Trace", "\uE7BC") { Content = TraceViewModel };
            SendReplayPanel = new DockPanelViewModel("SendReplay", "发送/回放", "\uE724") { Content = SendReplayViewModel };

            DockPanels.Add(PlotPanel);
            DockPanels.Add(TracePanel);
            DockPanels.Add(SendReplayPanel);

            ApplySignalPalette();

            // 初始化串口刷新定时器，每2秒刷新一次串口列表
            _portRefreshTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(2)
            };
            _portRefreshTimer.Tick += (s, e) => RefreshAvailablePorts();
            _portRefreshTimer.Start();
        }


        /// <summary>保存Trace日志到文件</summary>
        private async Task SaveTraceLogAsync()
        {
            try
            {
                // 获取默认日志文件路径
                var filePath = _logFileService.GetDefaultLogFilePath();

                // 转换TraceEntryViewModel为TraceEntry
                var traceRecords = TraceEntries.Select(vm => new TraceEntry
                {
                    Index = vm.Index,
                    RealTimeStamp = vm.RealTimeStamp,
                    TimeStamp = vm.TimeStamp,
                    FrameId = vm.FrameId,
                    FrameName = "", // 可以后续扩展
                    Direction = vm.Direction,
                    Length = vm.Length,
                    Data = vm.Data,
                    CheckStatus = vm.CheckStatus,
                    RawData = vm.RawData,
                    LastRawData = vm.LastRawData,
                    HighlightMask = vm.HighlightMask,
                    HighlightOpacity = vm.HighlightOpacity,
                    HighlightStartTime = DateTime.Now
                });

                // 保存到文件
                var success = await _logFileService.SaveTraceRecordsAsync(filePath, traceRecords);

                if (success)
                {
                    // 可以在这里显示保存成功的消息
                    System.Windows.MessageBox.Show($"Trace日志已保存到：{filePath}", "保存成功", 
                        System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                }
                else
                {
                    System.Windows.MessageBox.Show("保存Trace日志失败", "保存失败", 
                        System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"保存Trace日志时发生错误：{ex.Message}", "保存错误", 
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        /// <summary>刷新可用串口列表</summary>
        private void RefreshAvailablePorts()
        {
            // 保存当前选择的端口
            var currentSelectedPort = SelectedPort?.PortName;

            var ports = _serialService.GetAvailablePorts();

            // 在UI线程上更新集合（如果有Application上下文的话）
            if (System.Windows.Application.Current?.Dispatcher != null)
            {
                System.Windows.Application.Current.Dispatcher.Invoke(() =>
                {
                    UpdateAvailablePorts(ports, currentSelectedPort);
                });
            }
            else
            {
                // 在测试环境或非UI线程中直接更新
                UpdateAvailablePorts(ports, currentSelectedPort);
            }
        }

        /// <summary>更新可用串口列表</summary>
        private void UpdateAvailablePorts(SerialPortInfo[] ports, string? currentSelectedPort)
        {
            AvailablePorts.Clear();
            foreach (var port in ports)
            {
                AvailablePorts.Add(port);
            }

            // 如果没有可用串口，添加一些默认选项用于测试
            if (AvailablePorts.Count == 0)
            {
                AvailablePorts.Add(new SerialPortInfo { PortName = "COM1", DisplayName = "COM1" });
                AvailablePorts.Add(new SerialPortInfo { PortName = "COM2", DisplayName = "COM2" });
                AvailablePorts.Add(new SerialPortInfo { PortName = "COM3", DisplayName = "COM3" });
            }

            // 尝试恢复之前选择的端口
            if (!string.IsNullOrEmpty(currentSelectedPort))
            {
                var portToSelect = AvailablePorts.FirstOrDefault(p => p.PortName == currentSelectedPort);
                if (portToSelect != null)
                {
                    SelectedPort = portToSelect;
                }
            }
        }
        private void OnConnectionStatusChanged(object? sender, bool isConnected)
        {
            AppLogger.Info($"MainViewModel.OnConnectionStatusChanged: Connection status changed to {(isConnected ? "Connected" : "Disconnected")}");
            IsConnected = isConnected;
            // 连接状态变化时刷新串口列表（可能有新设备插入）
            RefreshAvailablePorts();
        }

        // ── 串口配置属性 ──

        public SerialPortInfo SelectedPort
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
                    ConnectedPortInfo = value ? $"{SelectedPort.PortName}@{SelectedBaudRate}" : "未连接";
                }
            }
        }

        // ── 状态栏属性 ──

        public string ConnectionStatus
        {
            get => _connectionStatus;
            set => SetProperty(ref _connectionStatus, value);
        }

        public string ConnectedPortInfo
        {
            get => _connectedPortInfo;
            set => SetProperty(ref _connectedPortInfo, value);
        }

        public Brush ConnectionIndicator
        {
            get => _connectionIndicator;
            set => SetProperty(ref _connectionIndicator, value);
        }

        public Brush TxIndicator
        {
            get => _txIndicator;
            set => SetProperty(ref _txIndicator, value);
        }

        public Brush RxIndicator
        {
            get => _rxIndicator;
            set => SetProperty(ref _rxIndicator, value);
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
        // ── 布局 ──

        public string LayoutMode
        {
            get => _layoutMode;
            set => SetProperty(ref _layoutMode, value);
        }

        // ── 配置文件 ──

        public string ConfigFilePath
        {
            get => _configFilePath;
            set => SetProperty(ref _configFilePath, value);
        }

        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        // ── 私有方法 ──

        /// <summary>
        /// 加载应用配置
        /// </summary>
        private void LoadAppSettings()
        {
            try
            {
                var baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
                var settings = SettingsLoader.Load(baseDirectory);

                // 恢复串口配置
                SelectedPort = AvailablePorts.FirstOrDefault(p => p.PortName == settings.Serial.Port)
                    ?? new SerialPortInfo { PortName = settings.Serial.Port, DisplayName = settings.Serial.Port };
                SelectedBaudRate = settings.Serial.BaudRate.ToString();

                // 恢复DBC配置
                if (!string.IsNullOrEmpty(settings.Dbc.ConfigDirectory))
                {
                    ConfigFilePath = settings.Dbc.ConfigDirectory;
                    _externalFileManager.SetConfigDirectory(settings.Dbc.ConfigDirectory);

                    // 异步加载DBC文件
                    Task.Run(async () =>
                    {
                        var success = await _externalFileManager.ReloadAllFilesAsync();
                        System.Windows.Application.Current.Dispatcher.Invoke(() =>
                        {
                            if (success)
                            {
                                SendReplayViewModel.ReloadDbcMessages();
                                ReloadSignalMappingsAndSignals();
                                ApplySignalPalette();
                                StatusMessage = "DBC配置已恢复";
                            }
                            else
                            {
                                StatusMessage = "DBC配置恢复失败";
                            }
                        });
                    });
                }

                // 应用Plot缓冲区容量配置
                if (settings.Plot != null)
                {
                    if (settings.Plot.BufferCapacity > 0)
                    {
                        Models.PlotChannel.DefaultBufferCapacity = settings.Plot.BufferCapacity;
                    }
                    Models.PlotChannel.EnableLodBuffers = settings.Plot.EnableLodBuffers;
                }

                EnsureConfigFilePath();

                AppLogger.Info("应用配置已加载");
            }
            catch (Exception ex)
            {
                AppLogger.Error("加载应用配置失败", ex);
                StatusMessage = "配置加载失败";
            }
        }

        /// <summary>
        /// 保存应用配置
        /// </summary>
        private void SaveAppSettings()
        {
            try
            {
                var baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
                var settings = SettingsLoader.Load(baseDirectory);

                // 保存串口配置
                settings.Serial.Port = SelectedPort?.PortName ?? "COM3";
                if (int.TryParse(SelectedBaudRate, out var baudRate))
                {
                    settings.Serial.BaudRate = baudRate;
                }

                // 保存DBC配置
                settings.Dbc.ConfigDirectory = ConfigFilePath != "未选择配置文件" ? ConfigFilePath : "";

                SettingsLoader.Save(baseDirectory, settings);
                AppLogger.Info("应用配置已保存");
            }
            catch (Exception ex)
            {
                AppLogger.Error("保存应用配置失败", ex);
            }
        }

        private async Task ToggleConnectionAsync()
        {
            if (IsConnected)
            {
                // 断开连接
                AppLogger.Info($"MainViewModel.ToggleConnectionAsync: Disconnecting from serial port");
                await _serialService.DisconnectAsync();
                _serialService.DataReceived -= OnDataReceived;
                _serialService.DataSent -= OnDataSent;
                AppLogger.Info($"MainViewModel.ToggleConnectionAsync: Disconnected from serial port");
                // 连接状态由事件处理器更新
            }
            else
            {
                // 连接
                var port = SelectedPort.PortName;
                var baud = int.Parse(SelectedBaudRate);
                AppLogger.Info($"MainViewModel.ToggleConnectionAsync: Connecting to port {port} at {baud} baud");
                var success = await _serialService.ConnectAsync(port, baud);
                if (success)
                {
                    _serialService.DataReceived += OnDataReceived;
                    _serialService.DataSent += OnDataSent;
                    AppLogger.Info($"MainViewModel.ToggleConnectionAsync: Successfully connected to port {port}");

                    // 保存串口配置
                    SaveAppSettings();

                    // 连接状态由事件处理器更新
                }
                else
                {
                    // 连接失败，可以在这里显示错误消息
                    AppLogger.Error($"MainViewModel.ToggleConnectionAsync: Failed to connect to port {port} at {baud} baud");
                    System.Diagnostics.Debug.WriteLine("串口连接失败");
                }
            }
        }

        /// <summary>
        /// 串口数据接收处理
        /// </summary>
        private void OnDataReceived(object? sender, SerialFrame frame)
        {
            try
            {
                // 如果全局暂停，则丢弃数据，不更新UI
                if (IsPausedAll)
                {
                    return;
                }

                // 只有在Serial模式下才处理串口数据
                if (DataSourceMode != DataSourceMode.Serial)
                {
                    AppLogger.Info($"MainViewModel.OnDataReceived: Ignoring serial data because DataSourceMode is {DataSourceMode}");
                    return;
                }

                AppLogger.Info($"MainViewModel.OnDataReceived: Processing {frame.RawData.Length} bytes: {BitConverter.ToString(frame.RawData)}");

                var dispatcher = System.Windows.Application.Current?.Dispatcher;
                if (dispatcher != null)
                {
                    // 合并UI更新为单次Dispatcher调用，减少跨线程切换
                    dispatcher.BeginInvoke(() =>
                    {
                        // 接收指示器闪烁
                        RxIndicator = Brushes.Green;
                        Task.Delay(100).ContinueWith(_ =>
                        {
                            dispatcher.BeginInvoke(() => RxIndicator = Brushes.Gray);
                        });

                        RxCount += frame.RawData.Length;

                        // 更新RawSend显示区域（显示所有接收到的数据）
                        AppLogger.Info($"MainViewModel.OnDataReceived: SendReplayViewModel.RawSendViewModel is null: {SendReplayViewModel.RawSendViewModel == null}");
                        if (SendReplayViewModel.RawSendViewModel != null)
                        {
                            AppLogger.Info($"MainViewModel.OnDataReceived: Calling SendReplayViewModel.RawSendViewModel.AddReceivedData");
                            SendReplayViewModel.RawSendViewModel.AddReceivedData(frame.RawData);
                            AppLogger.Info($"MainViewModel.OnDataReceived: SendReplayViewModel.RawSendViewModel.AddReceivedData completed");
                        }
                        else
                        {
                            AppLogger.Error($"MainViewModel.OnDataReceived: SendReplayViewModel.RawSendViewModel is null!");
                        }

                        // 更新Plot时间为当前相对时间（同时提供绝对基准以显示真实时间刻度）
                        if (!PlotViewModel.AbsoluteTimeBase.HasValue)
                        {
                            PlotViewModel.AbsoluteTimeBase = _baseTime;
                        }
                        PlotViewModel.CurrentTime = (DateTime.Now - _baseTime).TotalSeconds;

                        // 创建Trace条目
                        var traceEntry = new TraceEntry
                        {
                            RealTimeStamp = DateTime.Now.ToString("HH:mm:ss:fff"),
                            TimeStamp = $"{(DateTime.Now - _baseTime).TotalSeconds:F3}",
                            FrameId = $"0x{frame.Cmd:X2}",
                            FrameName = GetFrameNameById(frame.Cmd), // 使用DBC消息名称
                            Direction = "Rx",
                            Length = frame.Length.ToString(),
                            Data = BitConverter.ToString(frame.Data).Replace("-", " "),
                            CheckStatus = "OK",
                            RawData = frame.Data
                        };

                        var traceEntryVm = TraceViewModel.CreateTraceEntryViewModel(traceEntry);
                        TraceViewModel.AddTraceEntry(traceEntryVm);

                        // 解码信号并更新Plot
                        DecodeAndUpdateSignals(frame);

                        // 记录协议帧到日志文件（格式：yyyy-MM-dd HH:mm:ss.fff - RX ...）
                        _ = Task.Run(async () =>
                        {
                            var actualPath = await _logFileService.AppendSerialFrameRecordWithRotationAsync(
                                _serialFrameLogFilePath,
                                "RX",
                                frame.RawData,
                                frame.Timestamp,
                                SerialFrameLogMaxBytes);
                            _serialFrameLogFilePath = actualPath;
                        });
                    });
                }
                else
                {
                    // 无Dispatcher时直接更新（用于非UI线程场景）
                    RxIndicator = Brushes.Green;
                    RxCount += frame.RawData.Length;
                    SendReplayViewModel.RawSendViewModel?.AddReceivedData(frame.RawData);

                    if (!PlotViewModel.AbsoluteTimeBase.HasValue)
                    {
                        PlotViewModel.AbsoluteTimeBase = _baseTime;
                    }
                    PlotViewModel.CurrentTime = (DateTime.Now - _baseTime).TotalSeconds;

                    var traceEntry = new TraceEntry
                    {
                        RealTimeStamp = DateTime.Now.ToString("HH:mm:ss:fff"),
                        TimeStamp = $"{(DateTime.Now - _baseTime).TotalSeconds:F3}",
                        FrameId = $"0x{frame.Cmd:X2}",
                        FrameName = GetFrameNameById(frame.Cmd),
                        Direction = "Rx",
                        Length = frame.Length.ToString(),
                        Data = BitConverter.ToString(frame.Data).Replace("-", " "),
                        CheckStatus = "OK",
                        RawData = frame.Data
                    };

                    var traceEntryVm = TraceViewModel.CreateTraceEntryViewModel(traceEntry);
                    TraceViewModel.AddTraceEntry(traceEntryVm);
                    DecodeAndUpdateSignals(frame);

                    // 记录协议帧到日志文件（格式：yyyy-MM-dd HH:mm:ss.fff - RX ...）
                    _ = Task.Run(async () =>
                    {
                        var actualPath = await _logFileService.AppendSerialFrameRecordWithRotationAsync(
                            _serialFrameLogFilePath,
                            "RX",
                            frame.RawData,
                            frame.Timestamp,
                            SerialFrameLogMaxBytes);
                        _serialFrameLogFilePath = actualPath;
                    });
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error($"MainViewModel.OnDataReceived: Exception occurred", ex);
            }
        }

        /// <summary>
        /// 串口数据发送处理
        /// </summary>
        private void OnDataSent(object? sender, SerialFrame frame)
        {
            // 在UI线程上更新所有UI相关属性
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                // 发送指示器闪烁
                TxIndicator = Brushes.Green;
                Task.Delay(100).ContinueWith(_ =>
                {
                    System.Windows.Application.Current.Dispatcher.Invoke(() =>
                        TxIndicator = Brushes.Gray);
                });

                TxCount += frame.RawData.Length;

                // 更新RawSend显示区域（显示所有发送的数据）
                AppLogger.Info($"MainViewModel.OnDataSent: Calling SendReplayViewModel.RawSendViewModel.AddSentData");
                SendReplayViewModel.RawSendViewModel?.AddSentData(frame.RawData);

                // 记录协议帧到日志文件（格式：yyyy-MM-dd HH:mm:ss.fff - TX ...）
                _ = Task.Run(async () =>
                {
                    var actualPath = await _logFileService.AppendSerialFrameRecordWithRotationAsync(
                        _serialFrameLogFilePath,
                        "TX",
                        frame.RawData,
                        frame.Timestamp,
                        SerialFrameLogMaxBytes);
                    _serialFrameLogFilePath = actualPath;
                });
            });
        }


        /// <summary>
        /// 解码信号并更新Plot
        /// 注意：目前更新所有信号，阶段5完成后将只更新已添加到Plot的信号
        /// </summary>
        private void DecodeAndUpdateSignals(SerialFrame frame)
        {
            // 添加帧数据调试信息
            var hexData = BitConverter.ToString(frame.Data).Replace("-", " ");
            DebugLog.WriteLine( 
                $"[MainViewModel] Processing frame CMD 0x{frame.Cmd:X2}, Data: {hexData}\n");

            var fields = _mappingService.GetFieldsForCmd(frame.Cmd);
            foreach (var field in fields)
            {
                var signal = Signals.FirstOrDefault(s => s.Name == field.Signal);
                if (signal != null)
                {
                    var decodedValue = SignalMappingService.DecodeField(frame.Data, field);
                    signal.Value = decodedValue ?? "decode error";
                    signal.Unit = field.Unit;
                    
                    // 添加调试信息
                    DebugLog.WriteLine( 
                        $"[MainViewModel] Updated signal '{field.Signal}' at offset {field.Offset}, bit {field.Bit}, value: {decodedValue ?? "null"}, frame.Data.Length: {frame.Data.Length}\n");
                }
            }
        }

        /// <summary>
        /// 根据帧ID获取DBC消息名称
        /// </summary>
        private string GetFrameNameById(byte frameId)
        {
            try
            {
                var frames = _externalFileManager.GetLoadedFrames();
                if (frames == null) return $"CMD_{frameId:X2}";

                // 查找匹配的帧定义（通过ID匹配）
                foreach (var kvp in frames)
                {
                    var frameDef = kvp.Value;
                    if (frameDef.IdHex == frameId.ToString("X2"))
                    {
                        return frameDef.Name;
                    }
                }

                return $"CMD_{frameId:X2}";
            }
            catch (Exception ex)
            {
                AppLogger.Error($"MainViewModel.GetFrameNameById: Exception occurred for frameId {frameId:X2}", ex);
                return $"CMD_{frameId:X2}";
            }
        }

        /// <summary>
        /// 数据源模式改变处理
        /// </summary>
        private void OnDataSourceModeChanged()
        {
            DebugLog.WriteLine( $"[MainViewModel.OnDataSourceModeChanged] DataSourceMode changed to: {DataSourceMode}\n");

            try
            {
                AppLogger.Info($"MainViewModel.OnDataSourceModeChanged: Switching to {DataSourceMode} mode");

                if (DataSourceMode == DataSourceMode.Serial)
                {
                    // 切换到串口模式：停止回放，启动串口监听
                    DebugLog.WriteLine( $"[MainViewModel.OnDataSourceModeChanged] Switching to Serial mode, stopping replay\n");
                    if (SendReplayViewModel.ReplayViewModel?.IsPlaying == true)
                    {
                        SendReplayViewModel.ReplayViewModel.TogglePlayStopCommand.Execute(null);
                    }
                    if (SendReplayViewModel.ReplayViewModel != null)
                    {
                        SendReplayViewModel.ReplayViewModel.IsPlaybackMode = false;
                        DebugLog.WriteLine( $"[MainViewModel.OnDataSourceModeChanged] Set IsPlaybackMode to false\n");
                    }
                    // 串口连接状态保持不变，由用户手动控制
                    StatusMessage = "已切换到串口数据模式";
                }
                else if (DataSourceMode == DataSourceMode.Playback)
                {
                    // 切换到回放模式：断开串口连接，停止串口监听
                    DebugLog.WriteLine( $"[MainViewModel.OnDataSourceModeChanged] Switching to Playback mode, disconnecting serial\n");
                    if (IsConnected)
                    {
                        _serialService.DisconnectAsync();
                        _serialService.DataReceived -= OnDataReceived;
                        _serialService.DataSent -= OnDataSent;
                        // 连接状态会通过事件处理器自动更新
                        DebugLog.WriteLine( $"[MainViewModel.OnDataSourceModeChanged] Serial disconnected and events removed\n");
                    }
                    if (SendReplayViewModel.ReplayViewModel != null)
                    {
                        SendReplayViewModel.ReplayViewModel.IsPlaybackMode = true;
                        DebugLog.WriteLine( $"[MainViewModel.OnDataSourceModeChanged] Set IsPlaybackMode to true\n");
                    }
                    StatusMessage = "已切换到回放数据模式";
                }

                DebugLog.WriteLine( $"[MainViewModel.OnDataSourceModeChanged] Mode switch completed\n");
                AppLogger.Info($"MainViewModel.OnDataSourceModeChanged: Mode switch completed");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine( $"[MainViewModel.OnDataSourceModeChanged] Exception: {ex.Message}\n{ex.StackTrace}\n");
                AppLogger.Error("MainViewModel.OnDataSourceModeChanged: Exception occurred", ex);
            }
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
            // 从信号映射配置中动态加载所有信号
            var allFields = _mappingService.GetAllFields();
            var dbcRanges = BuildDbcSignalRanges();
            foreach (var field in allFields)
            {
                var (minValue, maxValue) = GetSignalRange(field, dbcRanges);
                var signalItem = new SignalItem
                {
                    Name = field.Signal,
                    Value = "no active",
                    Unit = field.Unit,
                    MinValue = minValue,
                    MaxValue = maxValue
                };
                Signals.Add(new SignalItemViewModel(signalItem));
            }
        }

        /// <summary>
        /// 获取信号范围：优先DBC定义，否则使用字段类型的理论范围
        /// </summary>
        private static (double? Min, double? Max) GetSignalRange(FieldMapping field, Dictionary<string, (double Min, double Max)> dbcRanges)
        {
            if (!string.IsNullOrWhiteSpace(field.Signal) && dbcRanges.TryGetValue(field.Signal, out var dbcRange))
            {
                return (dbcRange.Min, dbcRange.Max);
            }

            if (string.IsNullOrWhiteSpace(field.Type)) return (null, null);

            string type = field.Type.Trim().ToLowerInvariant();
            long rawMin;
            long rawMax;

            switch (type)
            {
                case "bit":
                    rawMin = 0;
                    rawMax = 1;
                    break;
                case "uint8":
                    rawMin = 0;
                    rawMax = byte.MaxValue;
                    break;
                case "int8":
                    rawMin = sbyte.MinValue;
                    rawMax = sbyte.MaxValue;
                    break;
                case "uint16":
                    rawMin = 0;
                    rawMax = ushort.MaxValue;
                    break;
                case "int16":
                    rawMin = short.MinValue;
                    rawMax = short.MaxValue;
                    break;
                case "uint32":
                    rawMin = 0;
                    rawMax = uint.MaxValue;
                    break;
                case "int32":
                    rawMin = int.MinValue;
                    rawMax = int.MaxValue;
                    break;
                default:
                    // float32 或未知类型不强行限制
                    return (null, null);
            }

            double factor = field.Factor == 0 ? 1.0 : field.Factor;
            double min = rawMin * factor;
            double max = rawMax * factor;
            if (min > max)
            {
                (min, max) = (max, min);
            }

            return (min, max);
        }

        private Dictionary<string, (double Min, double Max)> BuildDbcSignalRanges()
        {
            var result = new Dictionary<string, (double Min, double Max)>(StringComparer.OrdinalIgnoreCase);
            var frames = _externalFileManager.GetLoadedFrames();
            if (frames == null || frames.Count == 0) return result;

            foreach (var frame in frames.Values)
            {
                foreach (var signal in frame.Signals)
                {
                    if (string.IsNullOrWhiteSpace(signal.Name)) continue;
                    result[signal.Name] = (signal.Min, signal.Max);
                }
            }

            return result;
        }

        private void ReloadSignalMappingsAndSignals()
        {
            var mappingPath = _externalFileManager.GetSignalMappingFilePath();
            if (!_mappingService.Reload(mappingPath))
            {
                AppLogger.Warn($"Signal mapping reload failed: {mappingPath}");
            }

            Signals.Clear();
            LoadSignals();
        }

        private void EnsureConfigFilePath()
        {
            if (string.IsNullOrWhiteSpace(ConfigFilePath) || ConfigFilePath == "未选择配置文件")
            {
                var currentDirectory = _externalFileManager.GetCurrentConfigDirectory();
                if (!string.IsNullOrWhiteSpace(currentDirectory))
                {
                    ConfigFilePath = currentDirectory;
                }
            }
        }

        private void LoadTraceEntries()
        {
            // 删除预设的Trace数据，让Trace页面从空的开始
            // 这样可以更好地观察模拟数据生成的效果
        }

        private void LoadReplayFiles()
        {
            ReplayFiles.Clear();

            var configDir = _externalFileManager.GetCurrentConfigDirectory();
            if (string.IsNullOrWhiteSpace(configDir))
            {
                return;
            }

            var logsDir = System.IO.Path.Combine(configDir, "replayLogs");
            if (!System.IO.Directory.Exists(logsDir))
            {
                return;
            }

            var logFiles = System.IO.Directory.GetFiles(logsDir, "*.txt");
            if (logFiles.Length == 0)
            {
                return;
            }

            foreach (var logFilePath in logFiles)
            {
                string startTime = "未知";
                string endTime = "未知";

                try
                {
                    var parser = new SerialLogParser();
                    var frames = parser.ParseLogFile(logFilePath);
                    if (frames != null && frames.Count > 0)
                    {
                        var minTime = frames[0].Timestamp;
                        var maxTime = frames[0].Timestamp;
                        foreach (var frame in frames)
                        {
                            if (frame.Timestamp < minTime) minTime = frame.Timestamp;
                            if (frame.Timestamp > maxTime) maxTime = frame.Timestamp;
                        }
                        startTime = minTime.ToString("yyyy-MM-dd HH:mm:ss");
                        endTime = maxTime.ToString("yyyy-MM-dd HH:mm:ss");
                    }
                }
                catch (Exception ex)
                {
                    AppLogger.Error($"Failed to parse log file timestamps: {ex.Message}");
                }

                ReplayFiles.Add(new ReplayFileViewModel(new ReplayFile
                {
                    FileName = System.IO.Path.GetFileName(logFilePath),
                    StartTime = startTime,
                    EndTime = endTime,
                    SendStatus = "完成",
                    FilePath = logFilePath
                }));
            }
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
        /// 选择配置文件目录
        /// </summary>
        private async void SelectConfigFile()
        {
            try
            {
                // 使用文件选择对话框，让用户选择一个代表性配置文件，然后推断目录
                var openFileDialog = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "选择配置文件目录（选择任意配置文件）",
                    Filter = "配置文件 (*.dbc;*.yaml;*.json)|*.dbc;*.yaml;*.json|DBC文件 (*.dbc)|*.dbc|协议文件 (*.yaml)|*.yaml|映射文件 (*.json)|*.json|所有文件 (*.*)|*.*",
                    Multiselect = false,
                    InitialDirectory = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location) ?? Directory.GetCurrentDirectory()
                };

                if (openFileDialog.ShowDialog() == true)
                {
                    var selectedFile = openFileDialog.FileName;
                    var selectedDirectory = Path.GetDirectoryName(selectedFile);

                    if (!string.IsNullOrEmpty(selectedDirectory))
                    {
                        ConfigFilePath = selectedDirectory;
                        AppLogger.Info($"用户选择了配置目录: {selectedDirectory}");

                        // 设置新的配置目录
                        _externalFileManager.SetConfigDirectory(selectedDirectory);

                        // 重新加载所有配置文件
                        StatusMessage = "正在加载DBC配置...";
                        var reloadResult = await _externalFileManager.ReloadAllFilesAsync();
                        if (reloadResult)
                        {
                            AppLogger.Info("配置文件重新加载成功");

                            // 通知相关ViewModel重新加载数据
                            SendReplayViewModel.ReloadDbcMessages();
                            ReloadSignalMappingsAndSignals();
                            ApplySignalPalette();
                            AppLogger.Info("已通知ViewModel重新加载数据");

                            // 保存配置
                            SaveAppSettings();

                            StatusMessage = $"DBC配置加载成功 - {Path.GetFileName(selectedDirectory)}";
                        }
                        else
                        {
                            AppLogger.Warn("配置文件重新加载失败");
                            StatusMessage = "DBC配置加载失败";
                            System.Windows.MessageBox.Show(
                                "配置文件重新加载失败，请检查目录中是否有必要的配置文件。",
                                "配置更新失败",
                                System.Windows.MessageBoxButton.OK,
                                System.Windows.MessageBoxImage.Warning);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("选择配置文件目录时发生错误", ex);
                System.Windows.MessageBox.Show(
                    $"选择配置文件目录时发生错误: {ex.Message}",
                    "错误",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// 清理资源
        /// </summary>
        public void Dispose()
        {
            _portRefreshTimer?.Stop();
        }

    }
}
