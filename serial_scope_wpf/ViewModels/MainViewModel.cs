using serial_scope_wpf.Helpers;
using serial_scope_wpf.Infrastructure.Config;
using serial_scope_wpf.Models;
using serial_scope_wpf.Services;
using serial_scope_wpf.ViewModels.Base;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;
using System.Windows.Threading;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>数据源模式枚举</summary>
    public enum DataSourceMode
    {
        Serial,       // 单串口（收发）
        Playback,     // 回放
        DualMonitor   // 双串口监听（只收不发）
    }

    /// <summary>
    /// 主窗口 ViewModel
    /// 管理布局、工具栏、状态栏、串口配置、子页面 ViewModel
    /// 管理5个可停靠面板的生命周期和布局模式切换
    /// </summary>
    public sealed class MainViewModel : ObservableObject, ISignalValueProvider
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

        // ── 双串口监听模式：串口2配置 ──
        private SerialPortInfo _selectedPort2 = new SerialPortInfo { PortName = "COM4", DisplayName = "COM4" };
        private bool _isConnected2;

        // ── 状态栏 ──
        private Brush _connectionIndicator = Brushes.Gray;  // 灰色=未连接，绿色=已连接，红色=异常
        private string _connectionDisplayText = "未连接";
        private int _rxCount;
        private int _txCount;
        private int _errorCount;
        private Brush _txIndicator = Brushes.Gray;
        private Brush _rxIndicator = Brushes.Gray;
    private string _statusMessage = "就绪";
    private string _signalLoadStatus = string.Empty;

        // ── 双串口监听模式：状态栏（CH2） ──
        private Brush _connectionIndicator2 = Brushes.Gray;  // 灰色=未连接，绿色=已连接，红色=异常
        private string _connectionDisplayText2 = "未连接";
        private int _rxCount2;
        private Brush _rxIndicator2 = Brushes.Gray;
    private string _appVersion = string.Empty;
    private string _appCopyright = string.Empty;

        /// <summary>应用版本（从程序集或csproj读取）</summary>
        public string AppVersion
        {
            get => _appVersion;
            set => SetProperty(ref _appVersion, value);
        }

        /// <summary>版权信息（从程序集或csproj读取）</summary>
        public string AppCopyright
        {
            get => _appCopyright;
            set => SetProperty(ref _appCopyright, value);
        }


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
                        DebugLog.WriteLine($"Clear command failed | {ex}");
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
            bool traceHas = (TraceViewModel?.VirtualList?.Count ?? 0) > 0;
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

        /// <summary>Trace 刷新批量上限（每个Tick最多处理多少条）</summary>
        private const int TraceFlushBatchLimit = 200;

        // ── 串口刷新定时器 ──
        private readonly DateTime _baseTime; // 系统时间基准时间
        private readonly DispatcherTimer _traceFlushTimer;
        private readonly DispatcherTimer _rxIndicatorTimer;
        private readonly DispatcherTimer _txIndicatorTimer;
        private DateTime _lastRxIndicatorUpdate = DateTime.MinValue;

        // ── 服务 ──
        private readonly ISerialService _serialService;
        private readonly IProtocolParser _protocolParser;
        private readonly SignalMappingService _mappingService;
        private readonly ExternalFileManager _externalFileManager;
        private readonly IDbcSender _dbcSender;
        private readonly ConcurrentQueue<TraceEntry> _traceEntryQueue = new();
        /// <summary>复用 List，避免 FlushTraceQueue 每 Tick 都 new List（Fix 3）</summary>
        private readonly List<TraceEntryViewModel> _flushBatch = new(TraceFlushBatchLimit);
        private readonly ISendListConfigService _sendListConfigService;
        private readonly SerialRawLogger _rawLogger;
    // ── 信号映射文件监听 ──
    private FileSystemWatcher? _signalMappingWatcher;
    private DispatcherTimer? _signalMappingReloadTimer;
    private string _signalMappingWatchPath = string.Empty;

        // ── 双串口监听模式：串口2 服务 ──
        private ISerialService? _serialService2;
        private DispatcherTimer? _rxIndicatorTimer2;
        private DateTime _lastRxIndicatorUpdate2 = DateTime.MinValue;

        // ── 集合 ──
        public ObservableCollection<SignalItemViewModel> Signals { get; } = new();
        public ObservableCollection<ReplayFileViewModel> ReplayFiles { get; } = new();
        public ObservableCollection<SerialPortInfo> AvailablePorts { get; } = new();
        public ObservableCollection<string> AvailableBaudRates { get; } = new() { "9600", "19200", "38400", "57600", "115200", "230400", "460800", "921600","1000000","2000000","3000000" };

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
        /// <summary>手动刷新串口列表</summary>
        public RelayCommand RefreshPortsCommand { get; }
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
        /// <summary>切换时间显示格式（集中命令）</summary>
        public RelayCommand ToggleTimeDisplayModeCommand { get; }
        /// <summary>切换到回放模式</summary>
        public RelayCommand SwitchToPlaybackModeCommand { get; }
        /// <summary>切换到双串口监听模式</summary>
        public RelayCommand SwitchToDualMonitorModeCommand { get; }

        public MainViewModel()
        {
            // 初始化基准时间为当前系统时间
            _baseTime = DateTime.Now;

            // 初始化服务
            _serialService = new SerialService();
            _protocolParser = new ProtocolParser();
            _dbcSender = new DbcSender(_serialService);
            _sendListConfigService = new SendListConfigService();
            _rawLogger = new SerialRawLogger();

            // 初始化外部文件管理器
            _externalFileManager = new ExternalFileManager(new DbcParser(), _protocolParser);
            _mappingService = new SignalMappingService();
            _externalFileManager.SetSignalMappingService(_mappingService);

            // 初始化串口列表
            RefreshAvailablePorts();

            // 加载应用配置
            LoadAppSettings();

            // 读取程序集信息（版本与版权）
            try
            {
                var asm = System.Reflection.Assembly.GetEntryAssembly() ?? System.Reflection.Assembly.GetExecutingAssembly();
                var fileVer = asm.GetCustomAttributes(false).OfType<System.Reflection.AssemblyFileVersionAttribute>().FirstOrDefault()?.Version;
                var ver = fileVer ?? asm.GetName().Version?.ToString() ?? "1.0.0";
                AppVersion = $"v{ver}";
                var cr = asm.GetCustomAttributes(false).OfType<System.Reflection.AssemblyCopyrightAttribute>().FirstOrDefault()?.Copyright;
                AppCopyright = cr ?? string.Empty;
            }
            catch { }

            EnsureConfigFilePath();

            // 加载外部文件
            Task.Run(async () => await _externalFileManager.LoadAllFilesAsync()).Wait();
            ReloadSignalMappingsAndSignals();
            SyncProtocolModeToSerialService();  // 将协议类型同步到串口服务
            SetupSignalMappingWatcher();
            _serialService.ConnectionStatusChanged += OnConnectionStatusChanged;
            _serialService.ErrorOccurred += OnSerialError;
            // 注意：DataReceived和DataSent事件在连接成功时注册，断开时取消注册
            ConnectCommand = new AsyncRelayCommand(async _ => await ToggleConnectionAsync());
            RefreshPortsCommand = new RelayCommand(_ => RefreshAvailablePorts());
            SetLayoutCommand = new RelayCommand(p => { if (p is string m) LayoutMode = m; });
            ShowPanelCommand = new RelayCommand(p =>
            {
                if (p is string panelId)
                    ShowPanel(panelId);
            });
            SelectConfigFileCommand = new RelayCommand(_ => SelectConfigFile());
            SwitchToSerialModeCommand = new RelayCommand(_ => DataSourceMode = DataSourceMode.Serial);
            SwitchToPlaybackModeCommand = new RelayCommand(_ => DataSourceMode = DataSourceMode.Playback);
            SwitchToDualMonitorModeCommand = new RelayCommand(_ => DataSourceMode = DataSourceMode.DualMonitor);

            LoadReplayFiles();

            PlotViewModel = new PlotViewModel(Signals);
            TraceViewModel = new TraceViewModel(_baseTime);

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

            // 当 VirtualList 变化时，更新 ClearCommand 的可用性
            if (TraceViewModel.VirtualList != null)
            {
                TraceViewModel.VirtualList.CollectionChanged += (s, e) => ClearCommand.RaiseCanExecuteChanged();
            }
            // 当 Signals 变化时，也触发 ClearCommand 可用性刷新（Plot 可能有数据）
            Signals.CollectionChanged += (s, e) => ClearCommand.RaiseCanExecuteChanged();

            // 将 PlotViewModel 一并传入 ReplayViewModel，使回放帧可以驱动 Plot 数据
            var replayViewModel = new ReplayViewModel(ReplayFiles, TraceViewModel, PlotViewModel, _mappingService);
            var dbcSendViewModel = new DbcSendViewModel(_serialService, _dbcSender, _externalFileManager, _sendListConfigService, this);
            var rawSendViewModel = new RawSendViewModel(_serialService, _sendListConfigService);
            SendReplayViewModel = new SendReplayViewModel(dbcSendViewModel, rawSendViewModel, replayViewModel);

            // 设置ReplayViewModel的帧名称回调
            replayViewModel.GetFrameNameCallback = GetFrameNameById;

            // ── 初始化可停靠面板 ──
            PlotPanel = new DockPanelViewModel("Plot", "Plot", "\uE9D9") { Content = PlotViewModel };
            TracePanel = new DockPanelViewModel("Trace", "Trace", "\uE7BC") { Content = TraceViewModel };
            SendReplayPanel = new DockPanelViewModel("SendReplay", "发送/回放", "\uE724") { Content = SendReplayViewModel };

            DockPanels.Add(PlotPanel);
            DockPanels.Add(TracePanel);
            DockPanels.Add(SendReplayPanel);

            ApplySignalPalette();

            // Trace 微批量刷新定时器（50ms），仅用于 Trace 刷新
            _traceFlushTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(50)
            };
            _traceFlushTimer.Tick += (s, e) => FlushTraceQueue();
            _traceFlushTimer.Start();

            // Rx 指示灯节流定时器（避免高频闪烁导致UI卡顿）
            _rxIndicatorTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(100)
            };
            _rxIndicatorTimer.Tick += (s, e) =>
            {
                RxIndicator = Brushes.Gray;
                _rxIndicatorTimer.Stop();
            };

            // Tx 指示灯节流定时器（替代 Task.Delay fire-and-forget，避免每次发送泄漏 Task 对象）
            _txIndicatorTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(100)
            };
            _txIndicatorTimer.Tick += (s, e) =>
            {
                TxIndicator = Brushes.Gray;
                _txIndicatorTimer.Stop();
            };
        }

        /// <summary>刷新可用串口列表</summary>
        private void RefreshAvailablePorts()
        {
            // 保存当前选择的端口（CH1 和 CH2）
            var currentSelectedPort = SelectedPort?.PortName;
            var currentSelectedPort2 = SelectedPort2?.PortName;

            var ports = _serialService.GetAvailablePorts();

            // 在UI线程上更新集合（如果有Application上下文的话）
            if (System.Windows.Application.Current?.Dispatcher != null)
            {
                System.Windows.Application.Current.Dispatcher.Invoke(() =>
                {
                    UpdateAvailablePorts(ports, currentSelectedPort, currentSelectedPort2);
                });
            }
            else
            {
                // 在测试环境或非UI线程中直接更新
                UpdateAvailablePorts(ports, currentSelectedPort, currentSelectedPort2);
            }
        }

        /// <summary>更新可用串口列表（同时恢复 CH1 和 CH2 的选择）</summary>
        private void UpdateAvailablePorts(SerialPortInfo[] ports, string? currentSelectedPort, string? currentSelectedPort2)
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

            // 尝试恢复之前选择的端口（CH1）
            if (!string.IsNullOrEmpty(currentSelectedPort))
            {
                var portToSelect = AvailablePorts.FirstOrDefault(p => p.PortName == currentSelectedPort);
                if (portToSelect != null)
                {
                    SelectedPort = portToSelect;
                }
            }

            // 尝试恢复之前选择的端口（CH2）
            if (!string.IsNullOrEmpty(currentSelectedPort2))
            {
                var portToSelect2 = AvailablePorts.FirstOrDefault(p => p.PortName == currentSelectedPort2);
                if (portToSelect2 != null)
                {
                    SelectedPort2 = portToSelect2;
                }
            }
        }
        private void OnConnectionStatusChanged(object? sender, bool isConnected)
        {
            DebugLog.WriteLine($"MainViewModel.OnConnectionStatusChanged: Connection status changed to {(isConnected ? "Connected" : "Disconnected")}");
            IsConnected = isConnected;
            // 连接状态变化时刷新串口列表（可能有新设备插入）
            RefreshAvailablePorts();
        }

        /// <summary>
        /// 串口错误事件处理（端口拔出、通信异常等）
        /// 根据 sender 区分 CH1/CH2，更新对应状态栏连接结果
        /// </summary>
        private void OnSerialError(object? sender, string errorMessage)
        {
            DebugLog.WriteLine($"MainViewModel.OnSerialError: {errorMessage}");
            // 判断是 CH1 还是 CH2 的错误
            bool isCH2 = sender != null && sender == _serialService2;
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher != null)
            {
                dispatcher.BeginInvoke(() =>
                {
                    if (isCH2)
                        SetConnectionResult2(false, errorMessage);
                    else
                        SetConnectionResult(false, errorMessage);
                });
            }
            else
            {
                if (isCH2)
                    SetConnectionResult2(false, errorMessage);
                else
                    SetConnectionResult(false, errorMessage);
            }
        }

        /// <summary>
        /// 设置 CH1 连接结果（更新显示文本，失败时指示灯变红）
        /// 指示灯规则：灰色=未连接/已断开，绿色=已连接，红色=打开异常
        /// 成功时不修改指示灯（由 IsConnected setter 控制绿/灰）
        /// </summary>
        private void SetConnectionResult(bool success, string message)
        {
            if (!success)
                ConnectionIndicator = Brushes.Red;
            ConnectionDisplayText = message;
        }

        /// <summary>
        /// 设置 CH2 连接结果（更新显示文本，失败时指示灯变红）
        /// </summary>
        private void SetConnectionResult2(bool success, string message)
        {
            if (!success)
                ConnectionIndicator2 = Brushes.Red;
            ConnectionDisplayText2 = message;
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
                    ConnectionIndicator = value ? Brushes.Green : Brushes.Gray;
                    // 连接状态变化时更新显示文本（具体成功/失败原因由 SetConnectionResult 设置）
                    if (!value)
                    {
                        ConnectionDisplayText = "未连接";
                    }
                }
            }
        }

        // ── 双串口监听模式属性 ──

        /// <summary>当前是否为双串口监听模式</summary>
        public bool IsDualMonitorMode => DataSourceMode == DataSourceMode.DualMonitor;

        /// <summary>当前是否为单串口模式（非双串口监听）</summary>
        public bool IsSingleSerialMode => DataSourceMode != DataSourceMode.DualMonitor;

        /// <summary>是否为单串口数据模式（仅 Serial 模式，用于状态栏计数显示）</summary>
        public bool IsSingleSerialDataMode => DataSourceMode == DataSourceMode.Serial;

        /// <summary>是否显示串口配置区域（串口选择+波特率+刷新+连接按钮，日志回放模式下隐藏）</summary>
        public bool IsSerialConfigVisible => DataSourceMode != DataSourceMode.Playback;

        /// <summary>是否显示串口状态区域（连接状态+计数+错误，日志回放模式下隐藏）</summary>
        public bool IsSerialStatusVisible => DataSourceMode != DataSourceMode.Playback;

        /// <summary>串口2选择</summary>
        public SerialPortInfo SelectedPort2
        {
            get => _selectedPort2;
            set => SetProperty(ref _selectedPort2, value);
        }

        /// <summary>串口2连接状态</summary>
        public bool IsConnected2
        {
            get => _isConnected2;
            set
            {
                if (SetProperty(ref _isConnected2, value))
                {
                    ConnectionIndicator2 = value ? Brushes.Green : Brushes.Gray;
                    if (!value)
                    {
                        ConnectionDisplayText2 = "未连接";
                    }
                }
            }
        }

        /// <summary>Trace 方向列标题（单串口="方向"，双串口="通道"）</summary>
        public string DirectionColumnHeader => IsDualMonitorMode ? "通道" : "方向";

        /// <summary>串口1标签（单串口="串口:"，双串口="CH1:"）</summary>
        public string PortLabel => IsDualMonitorMode ? "CH1:" : "串口:";

        // ── 状态栏属性 ──

        /// <summary>CH1 连接指示灯颜色（绿=已连接，红=未连接）</summary>
        public Brush ConnectionIndicator
        {
            get => _connectionIndicator;
            set => SetProperty(ref _connectionIndicator, value);
        }

        /// <summary>CH1 连接状态统一显示文本（连接成功显示端口信息，失败显示原因）</summary>
        public string ConnectionDisplayText
        {
            get => _connectionDisplayText;
            set => SetProperty(ref _connectionDisplayText, value);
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

        // ── 双串口监听模式：CH2 状态栏属性 ──

        /// <summary>CH2 连接指示灯颜色</summary>
        public Brush ConnectionIndicator2
        {
            get => _connectionIndicator2;
            set => SetProperty(ref _connectionIndicator2, value);
        }

        /// <summary>CH2 连接状态统一显示文本</summary>
        public string ConnectionDisplayText2
        {
            get => _connectionDisplayText2;
            set => SetProperty(ref _connectionDisplayText2, value);
        }

        public int RxCount2
        {
            get => _rxCount2;
            set => SetProperty(ref _rxCount2, value);
        }

        public Brush RxIndicator2
        {
            get => _rxIndicator2;
            set => SetProperty(ref _rxIndicator2, value);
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
            set
            {
                if (SetProperty(ref _statusMessage, value))
                {
                    OnPropertyChanged(nameof(StatusMessageDisplay));
                }
            }
        }

        /// <summary>
        /// 信号加载状态提示（用于状态栏括号提示）
        /// </summary>
        public string SignalLoadStatus
        {
            get => _signalLoadStatus;
            set
            {
                if (SetProperty(ref _signalLoadStatus, value))
                {
                    OnPropertyChanged(nameof(StatusMessageDisplay));
                }
            }
        }

        /// <summary>
        /// 状态栏显示文本：基础状态 + (信号加载状态)
        /// </summary>
        public string StatusMessageDisplay
        {
            get
            {
                if (string.IsNullOrWhiteSpace(SignalLoadStatus))
                {
                    return StatusMessage;
                }

                return $"{StatusMessage} ({SignalLoadStatus})";
            }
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

                    // 不在这里异步加载DBC文件，构造函数后续会同步调用
                    // LoadAllFilesAsync().Wait() + ReloadSignalMappingsAndSignals()
                    // 避免火灾遗忘的 Task.Run 与构造函数同步加载产生竞态条件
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

                DebugLog.WriteLine($"应用配置已加载 | Plot.BufferCapacity={Models.PlotChannel.DefaultBufferCapacity}, EnableLod={Models.PlotChannel.EnableLodBuffers}");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"加载应用配置失败 | {ex}");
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
                DebugLog.WriteLine("应用配置已保存");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"保存应用配置失败 | {ex}");
            }
        }

        private async Task ToggleConnectionAsync()
        {
            try
            {
                // ── 双串口监听模式：同时连接/断开两个串口 ──
                if (DataSourceMode == DataSourceMode.DualMonitor)
                {
                    await ToggleDualConnectionAsync();
                    return;
                }

                // ── 单串口模式 ──
                if (IsConnected)
                {
                    // 断开连接
                    DebugLog.WriteLine("MainViewModel.ToggleConnectionAsync: Disconnecting from serial port");
                    _rawLogger.StopSession();  // 关闭日志文件（空文件自动删除）
                    await _serialService.DisconnectAsync();
                    _serialService.DataReceived -= OnDataReceived;
                    _serialService.DataSent -= OnDataSent;
                    DebugLog.WriteLine("MainViewModel.ToggleConnectionAsync: Disconnected from serial port");
                    SetConnectionResult(true, "已断开");
                    // 连接状态由事件处理器更新
                }
                else
                {
                    // 连接
                    var port = SelectedPort?.PortName;
                    if (string.IsNullOrEmpty(port))
                    {
                        SetConnectionResult(false, "请先选择串口");
                        return;
                    }
                    var baud = int.Parse(SelectedBaudRate);
                    DebugLog.WriteLine($"MainViewModel.ToggleConnectionAsync: Connecting to port {port} at {baud} baud");
                    var success = await _serialService.ConnectAsync(port, baud);
                    if (success)
                    {
                        _serialService.DataReceived += OnDataReceived;
                        _serialService.DataSent += OnDataSent;
                        _rawLogger.StartSession();  // 开启新的日志会话
                        DebugLog.WriteLine($"MainViewModel.ToggleConnectionAsync: Successfully connected to port {port}");
                        SetConnectionResult(true, $"连接成功 {port}@{baud}");

                        // 保存串口配置
                        SaveAppSettings();

                        // 连接状态由事件处理器更新
                    }
                    else
                    {
                        // 连接失败（ErrorOccurred 事件已设置了具体原因，此处为兜底）
                        DebugLog.WriteLine($"MainViewModel.ToggleConnectionAsync: Failed to connect to port {port} at {baud} baud");
                        if (string.IsNullOrEmpty(ConnectionDisplayText) || ConnectionDisplayText == "未连接")
                        {
                            SetConnectionResult(false, $"{port} 连接失败");
                        }
                    }
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                DebugLog.WriteLine($"MainViewModel.ToggleConnectionAsync: Port access denied | {ex}");
                SetConnectionResult(false, $"{SelectedPort?.PortName} 被占用，无法打开");
            }
            catch (System.IO.IOException ex)
            {
                DebugLog.WriteLine($"MainViewModel.ToggleConnectionAsync: Port IO error | {ex}");
                SetConnectionResult(false, $"{SelectedPort?.PortName} 不存在或已拔出");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"MainViewModel.ToggleConnectionAsync: Unexpected error | {ex}");
                SetConnectionResult(false, $"串口异常：{ex.Message}");
            }
        }

        /// <summary>
        /// 双串口监听模式：同时连接/断开 CH1 和 CH2
        /// 两个串口均禁用自动应答（只收不发）
        /// </summary>
        private async Task ToggleDualConnectionAsync()
        {
            try
            {
                if (IsConnected || IsConnected2)
                {
                    // ── 断开连接（两个串口全部断开） ──
                    DebugLog.WriteLine("MainViewModel.ToggleDualConnectionAsync: Disconnecting both serial ports");
                    _rawLogger.StopSession();

                    if (IsConnected)
                    {
                        await _serialService.DisconnectAsync();
                        _serialService.DataReceived -= OnDataReceivedCH1;
                    }
                    if (IsConnected2 && _serialService2 != null)
                    {
                        await _serialService2.DisconnectAsync();
                        _serialService2.DataReceived -= OnDataReceivedCH2;
                        _serialService2.ConnectionStatusChanged -= OnConnectionStatusChanged2;
                    }
                    SetConnectionResult(true, "已断开");
                    SetConnectionResult2(true, "已断开");
                    DebugLog.WriteLine("MainViewModel.ToggleDualConnectionAsync: Both ports disconnected");
                }
                else
                {
                    // ── 连接（两个串口同时连接） ──
                    var port1 = SelectedPort?.PortName;
                    var port2 = SelectedPort2?.PortName;
                    var baud = int.Parse(SelectedBaudRate);

                    if (string.IsNullOrEmpty(port1) || string.IsNullOrEmpty(port2))
                    {
                        DebugLog.WriteLine("MainViewModel.ToggleDualConnectionAsync: CH1 or CH2 port not selected");
                        SetConnectionResult(false, "请选择 CH1 和 CH2 串口");
                        return;
                    }
                    if (port1 == port2)
                    {
                        DebugLog.WriteLine("MainViewModel.ToggleDualConnectionAsync: CH1 and CH2 are the same port");
                        SetConnectionResult(false, "CH1 和 CH2 不能选择相同串口");
                        return;
                    }

                    DebugLog.WriteLine($"MainViewModel.ToggleDualConnectionAsync: Connecting CH1={port1}, CH2={port2} at {baud} baud");

                    // 确保 _serialService2 已创建
                    EnsureSerialService2();

                    // 双串口监听模式：禁用自动应答（只收不发）
                    _serialService.EnableAutoResponse = false;
                    _serialService2!.EnableAutoResponse = false;

                    // 连接 CH1
                    string? errorMsg1 = null;
                    var success1 = await _serialService.ConnectAsync(port1, baud);
                    if (success1)
                    {
                        _serialService.DataReceived += OnDataReceivedCH1;
                        DebugLog.WriteLine($"MainViewModel.ToggleDualConnectionAsync: CH1={port1} connected");
                    }
                    else
                    {
                        errorMsg1 = $"CH1({port1}) 连接失败";
                        DebugLog.WriteLine($"MainViewModel.ToggleDualConnectionAsync: CH1={port1} connection failed");
                    }

                    // 连接 CH2
                    string? errorMsg2 = null;
                    _serialService2!.ConnectionStatusChanged += OnConnectionStatusChanged2;
                    var success2 = await _serialService2.ConnectAsync(port2, baud);
                    if (success2)
                    {
                        _serialService2.DataReceived += OnDataReceivedCH2;
                        DebugLog.WriteLine($"MainViewModel.ToggleDualConnectionAsync: CH2={port2} connected");
                    }
                    else
                    {
                        _serialService2.ConnectionStatusChanged -= OnConnectionStatusChanged2;
                        errorMsg2 = $"CH2({port2}) 连接失败";
                        DebugLog.WriteLine($"MainViewModel.ToggleDualConnectionAsync: CH2={port2} connection failed");
                    }

                    if (success1 || success2)
                    {
                        _rawLogger.StartSession();
                        SaveAppSettings();
                    }

                    // CH1/CH2 分别显示连接结果
                    if (success1)
                    {
                        SetConnectionResult(true, $"连接成功 {port1}@{baud}");
                    }
                    else
                    {
                        if (string.IsNullOrEmpty(ConnectionDisplayText) || ConnectionDisplayText == "未连接")
                        {
                            SetConnectionResult(false, errorMsg1!);
                        }
                    }

                    if (success2)
                    {
                        SetConnectionResult2(true, $"连接成功 {port2}@{baud}");
                    }
                    else
                    {
                        if (string.IsNullOrEmpty(ConnectionDisplayText2) || ConnectionDisplayText2 == "未连接")
                        {
                            SetConnectionResult2(false, errorMsg2!);
                        }
                    }
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                DebugLog.WriteLine($"MainViewModel.ToggleDualConnectionAsync: Port access denied | {ex}");
                SetConnectionResult(false, "串口被占用，无法打开");
            }
            catch (System.IO.IOException ex)
            {
                DebugLog.WriteLine($"MainViewModel.ToggleDualConnectionAsync: Port IO error | {ex}");
                SetConnectionResult(false, "串口不存在或已拔出");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"MainViewModel.ToggleDualConnectionAsync: Unexpected error | {ex}");
                SetConnectionResult(false, $"双串口异常：{ex.Message}");
            }
        }

        /// <summary>
        /// 确保 _serialService2 实例已创建（延迟初始化，仅双串口模式需要）
        /// </summary>
        private void EnsureSerialService2()
        {
            if (_serialService2 != null) return;

            _serialService2 = new SerialService();
            _serialService2.ErrorOccurred += OnSerialError;  // 串口2也订阅错误事件

            // 初始化 CH2 Rx 指示灯定时器
            _rxIndicatorTimer2 = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(100)
            };
            _rxIndicatorTimer2.Tick += (s, e) =>
            {
                RxIndicator2 = Brushes.Gray;
                _rxIndicatorTimer2.Stop();
            };
        }

        /// <summary>
        /// 串口数据接收处理
        /// </summary>
        private void OnDataReceived(object? sender, SerialFrame frame)
        {
            try
            {
                var now = DateTime.Now;
                var nowUtc = DateTime.UtcNow;

                // 如果全局暂停，则丢弃数据，不更新UI
                if (IsPausedAll)
                {
                    return;
                }

                // 只有在Serial模式下才处理串口数据
                if (DataSourceMode != DataSourceMode.Serial)
                {
                    return;
                }

                // 记录串口原始数据到日志文件（回放兼容格式）
                // AT 模式使用文本记录，Hex 模式使用二进制 hex dump
                if (frame.IsAtFrame)
                {
                    _rawLogger.LogReceivedText(frame.AtRawLine ?? "", now);
                }
                else
                {
                    _rawLogger.LogReceived(frame.RawData, now);
                }

                // 创建Trace条目并入队（由10ms定时器批量刷新到UI）
                // AT 模式：FrameId 显示命令名，Data 显示原始文本
                // Hex 模式：FrameId 显示命令码十六进制，Data 显示 hex dump
                // 注意：日志写入由 TraceViewModel._frameWriter 负责（P0 Writer），此处不再双写
                var traceEntry = new TraceEntry
                {
                    TimeStamp = $"{(now - _baseTime).TotalSeconds:F3}",
                    FrameId = frame.IsAtFrame ? $"AT:{frame.CmdName}" : $"0x{frame.Cmd:X2}",
                    Direction = "Rx",
                    Length = frame.IsAtFrame ? (frame.AtParams?.Length.ToString() ?? "0") : frame.Length.ToString(),
                    Data = frame.IsAtFrame ? (frame.AtRawLine ?? "") : BitConverter.ToString(frame.Data ?? Array.Empty<byte>()).Replace("-", " "),
                    RawData = frame.Data ?? Array.Empty<byte>()
                };
                _traceEntryQueue.Enqueue(traceEntry);

                var dispatcher = System.Windows.Application.Current?.Dispatcher;
                if (dispatcher != null)
                {
                    // 合并UI更新为单次Dispatcher调用，减少跨线程切换
                    dispatcher.BeginInvoke(() =>
                    {
                        // 接收指示器节流闪烁（避免高频更新导致UI卡顿）
                        if ((nowUtc - _lastRxIndicatorUpdate).TotalMilliseconds >= 200)
                        {
                            _lastRxIndicatorUpdate = nowUtc;
                            RxIndicator = Brushes.Green;
                            _rxIndicatorTimer.Stop();
                            _rxIndicatorTimer.Start();
                        }

                        RxCount += frame.RawData.Length;

                        // Plot 更新：设置绝对时间基准 + 更新当前时间 + 解码信号
                        if (!PlotViewModel.AbsoluteTimeBase.HasValue)
                        {
                            PlotViewModel.AbsoluteTimeBase = _baseTime;
                        }
                        PlotViewModel.CurrentTime = (now - _baseTime).TotalSeconds;
                        DecodeAndUpdateSignals(frame);
                    });
                }
                else
                {
                    // 无Dispatcher时直接更新（用于非UI线程场景）
                    if ((nowUtc - _lastRxIndicatorUpdate).TotalMilliseconds >= 200)
                    {
                        _lastRxIndicatorUpdate = nowUtc;
                        RxIndicator = Brushes.Green;
                        _rxIndicatorTimer.Stop();
                        _rxIndicatorTimer.Start();
                    }
                    RxCount += frame.RawData.Length;
                    // Plot 更新：设置绝对时间基准 + 更新当前时间 + 解码信号
                    if (!PlotViewModel.AbsoluteTimeBase.HasValue)
                    {
                        PlotViewModel.AbsoluteTimeBase = _baseTime;
                    }
                    PlotViewModel.CurrentTime = (now - _baseTime).TotalSeconds;
                    DecodeAndUpdateSignals(frame);
                }
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"MainViewModel.OnDataReceived: Exception occurred | {ex}");
            }
        }

        /// <summary>
        /// 串口数据发送处理
        /// </summary>
        private void OnDataSent(object? sender, SerialFrame frame)
        {
            // 创建Trace条目并入队（由10ms定时器批量刷新到UI）
            var now = DateTime.Now;

            // 记录串口发送数据到日志文件（回放兼容格式）
            // AT 模式使用文本记录，Hex 模式使用二进制 hex dump
            if (frame.IsAtFrame)
            {
                _rawLogger.LogReceivedText(frame.AtRawLine ?? "", now, "TX");
            }
            else
            {
                _rawLogger.LogSent(frame.RawData, now);
            }

            var txEntry = new TraceEntry
            {
                TimeStamp = $"{(now - _baseTime).TotalSeconds:F3}",
                FrameId = frame.IsAtFrame ? $"AT:{frame.CmdName}" : $"0x{frame.Cmd:X2}",
                Direction = "Tx",
                Length = frame.IsAtFrame ? (frame.AtParams?.Length.ToString() ?? "0") : frame.Length.ToString(),
                Data = frame.IsAtFrame ? (frame.AtRawLine ?? "") : BitConverter.ToString(frame.Data ?? Array.Empty<byte>()).Replace("-", " "),
                RawData = frame.Data ?? Array.Empty<byte>()
            };
            _traceEntryQueue.Enqueue(txEntry);

            // 注意：日志写入由 TraceViewModel._frameWriter 负责（P0 Writer），此处不再双写

            // 在UI线程上更新所有UI相关属性
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                // 发送指示器闪烁（使用 DispatcherTimer 节流，避免 Task.Delay fire-and-forget 泄漏）
                TxIndicator = Brushes.Green;
                _txIndicatorTimer.Stop();
                _txIndicatorTimer.Start();

                TxCount += frame.RawData.Length;
            });
        }

        // ── 双串口监听模式：CH1/CH2 分通道数据接收 ──

        /// <summary>
        /// 双串口监听模式 CH1 数据接收处理
        /// Direction 标记为 "CH1"，RxCount 累加到 CH1
        /// </summary>
        private void OnDataReceivedCH1(object? sender, SerialFrame frame)
        {
            OnDataReceivedDual(frame, "CH1", isChannel1: true);
        }

        /// <summary>
        /// 双串口监听模式 CH2 数据接收处理
        /// Direction 标记为 "CH2"，RxCount 累加到 CH2
        /// </summary>
        private void OnDataReceivedCH2(object? sender, SerialFrame frame)
        {
            OnDataReceivedDual(frame, "CH2", isChannel1: false);
        }

        /// <summary>
        /// 双串口监听模式：通用数据接收处理（CH1/CH2 共用逻辑）
        /// </summary>
        /// <param name="frame">接收到的帧</param>
        /// <param name="channelLabel">通道标签（"CH1" 或 "CH2"）</param>
        /// <param name="isChannel1">true=CH1, false=CH2（用于区分 RxCount 和指示灯）</param>
        private void OnDataReceivedDual(SerialFrame frame, string channelLabel, bool isChannel1)
        {
            try
            {
                var now = DateTime.Now;
                var nowUtc = DateTime.UtcNow;

                // 全局暂停时丢弃数据
                if (IsPausedAll) return;

                // 必须在双串口监听模式下
                if (DataSourceMode != DataSourceMode.DualMonitor) return;

                // 标记帧的通道（1=CH1, 2=CH2）
                frame.Channel = isChannel1 ? 1 : 2;

                // 记录原始数据到日志（双串口模式使用通道标签 CH1/CH2，与回放兼容）
                if (frame.IsAtFrame)
                {
                    _rawLogger.LogReceivedText(frame.AtRawLine ?? "", now, channelLabel);
                }
                else
                {
                    _rawLogger.LogChannel(frame.RawData, now, channelLabel);
                }

                // 创建 Trace 条目，Direction 使用通道标签
                var traceEntry = new TraceEntry
                {
                    TimeStamp = $"{(now - _baseTime).TotalSeconds:F3}",
                    FrameId = frame.IsAtFrame ? $"AT:{frame.CmdName}" : $"0x{frame.Cmd:X2}",
                    Direction = channelLabel,
                    Length = frame.IsAtFrame ? (frame.AtParams?.Length.ToString() ?? "0") : frame.Length.ToString(),
                    Data = frame.IsAtFrame ? (frame.AtRawLine ?? "") : BitConverter.ToString(frame.Data ?? Array.Empty<byte>()).Replace("-", " "),
                    RawData = frame.Data ?? Array.Empty<byte>()
                };
                _traceEntryQueue.Enqueue(traceEntry);

                var dispatcher = System.Windows.Application.Current?.Dispatcher;
                if (dispatcher != null)
                {
                    dispatcher.BeginInvoke(() =>
                    {
                        // Rx 指示灯节流（CH1 和 CH2 各自独立）
                        if (isChannel1)
                        {
                            if ((nowUtc - _lastRxIndicatorUpdate).TotalMilliseconds >= 200)
                            {
                                _lastRxIndicatorUpdate = nowUtc;
                                RxIndicator = Brushes.Green;
                                _rxIndicatorTimer.Stop();
                                _rxIndicatorTimer.Start();
                            }
                            RxCount += frame.RawData.Length;
                        }
                        else
                        {
                            if ((nowUtc - _lastRxIndicatorUpdate2).TotalMilliseconds >= 200)
                            {
                                _lastRxIndicatorUpdate2 = nowUtc;
                                RxIndicator2 = Brushes.Green;
                                _rxIndicatorTimer2?.Stop();
                                _rxIndicatorTimer2?.Start();
                            }
                            RxCount2 += frame.RawData.Length;
                        }

                        // Plot 更新：两个通道的数据都送入波形图
                        if (!PlotViewModel.AbsoluteTimeBase.HasValue)
                        {
                            PlotViewModel.AbsoluteTimeBase = _baseTime;
                        }
                        PlotViewModel.CurrentTime = (now - _baseTime).TotalSeconds;
                        DecodeAndUpdateSignals(frame);
                    });
                }
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"MainViewModel.OnDataReceivedDual({channelLabel}): Exception | {ex}");
            }
        }

        /// <summary>
        /// 串口2（CH2）连接状态变化处理
        /// </summary>
        private void OnConnectionStatusChanged2(object? sender, bool isConnected)
        {
            DebugLog.WriteLine($"MainViewModel.OnConnectionStatusChanged2: CH2 status → {(isConnected ? "Connected" : "Disconnected")}");
            IsConnected2 = isConnected;
        }
        /// Fix 3：复用 _flushBatch，不再每次 new List，消除高频 GC 压力
        /// </summary>
        private void FlushTraceQueue()
        {
            if (_traceEntryQueue.IsEmpty)
            {
                return;
            }

            if (TraceViewModel == null)
            {
                return;
            }

            // 复用预分配 List，仅 Clear，不 new（Fix 3）
            _flushBatch.Clear();
            int count = 0;
            while (count < TraceFlushBatchLimit && _traceEntryQueue.TryDequeue(out var entry))
            {
                var vm = TraceViewModel.CreateTraceEntryViewModel(entry);
                _flushBatch.Add(vm);
                count++;
            }

            if (_flushBatch.Count > 0)
            {
                TraceViewModel.AddTraceEntries(_flushBatch);
            }
        }


        /// <summary>
        /// 解码信号并更新Plot
        /// 支持 Hex 模式（按 Cmd 字节匹配）和 AT 模式（按 CmdName 字符串匹配）
        /// 注意：目前更新所有信号，阶段5完成后将只更新已添加到Plot的信号
        /// </summary>
        private void DecodeAndUpdateSignals(SerialFrame frame)
        {
            // AT 模式帧：按命令名称查找映射，按参数索引解码
            if (frame.IsAtFrame)
            {
                DecodeAtSignals(frame);
                return;
            }

            // Hex 模式帧：按命令码查找映射，按字节偏移解码（原有逻辑）
            var fields = _mappingService.GetFieldsForCmd(frame.Cmd);
            // 调试日志：记录0x16/0xA7解析过程
            if (frame.Cmd == 0x16 || frame.Cmd == 0xA7)
            {
                DebugLog.WriteLine($"[DecodeSignals] CMD=0x{frame.Cmd:X2}, Data.Length={frame.Data.Length}, fields.Count={fields.Count}");
            }
            foreach (var field in fields)
            {
                var signal = Signals.FirstOrDefault(s => s.Name == field.Signal);
                if (signal != null)
                {
                    var decodedValue = SignalMappingService.DecodeField(frame.Data, field);
                    signal.Value = decodedValue ?? "decode error";
                    signal.Unit = field.Unit;
                    // 调试日志：记录关键信号解码结果（仅限handle/connect_state信号，避免刷屏）
                    if ((frame.Cmd == 0x16 || frame.Cmd == 0xA7) &&
                        (field.Signal.Contains("handle") || field.Signal.Contains("connect_state")))
                    {
                        DebugLog.WriteLine($"[DecodeSignals] {field.Signal} = {signal.Value} (offsetByte={field.OffsetByte}, type={field.Type})");
                    }
                }
                else if (frame.Cmd == 0x16 || frame.Cmd == 0xA7)
                {
                    // 调试日志：信号在Signals集合中找不到
                    DebugLog.WriteLine($"[DecodeSignals] WARNING: signal '{field.Signal}' not found in Signals collection!");
                }
            }
        }

        /// <summary>
        /// AT 模式信号解码：按 CmdName 查找映射，按 ParamIndex 从参数列表中提取值
        /// </summary>
        private void DecodeAtSignals(SerialFrame frame)
        {
            if (string.IsNullOrEmpty(frame.CmdName) || frame.AtParams == null) return;

            var fields = _mappingService.GetFieldsForCmdName(frame.CmdName);
            if (fields.Count == 0) return;

            foreach (var field in fields)
            {
                var signal = Signals.FirstOrDefault(s => s.Name == field.Signal);
                if (signal != null)
                {
                    var decodedValue = SignalMappingService.DecodeAtField(frame.AtParams, field);
                    signal.Value = decodedValue ?? "decode error";
                    signal.Unit = field.Unit;
                }
            }
        }

        // ── ISignalValueProvider 实现 ──

        /// <summary>
        /// 获取指定信号的当前值（已解码的字符串值）
        /// </summary>
        public string? GetSignalValue(string signalName)
        {
            var signal = Signals.FirstOrDefault(s => s.Name == signalName);
            // 调试日志：仅对 handle 信号打印查询结果
            if (signalName.Contains("blm_handle"))
            {
                DebugLog.WriteLine($"[GetSignalValue] '{signalName}' → found={signal != null}, value={signal?.Value ?? "NULL"}");
            }
            return signal?.Value;
        }

        /// <summary>
        /// 获取指定信号的当前数值（尝试解析为 double）
        /// </summary>
        public double? GetSignalNumericValue(string signalName)
        {
            var raw = GetSignalValue(signalName);
            if (raw != null && double.TryParse(raw, System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out var v))
            {
                return v;
            }
            return null;
        }

        /// <summary>
        /// 获取下拉选择可用的信号名称列表（仅限 0x16/0xA7 指令中的信号，即 BLMEventState）
        /// </summary>
        public IReadOnlyList<string> GetDropdownSignalNames()
        {
            // 从 DBC 解析的帧定义中获取 BLMEventState 的所有信号名称
            var frames = _externalFileManager.GetLoadedFrames();
            if (frames != null && frames.TryGetValue("BLMEventState", out var frameDef))
            {
                return frameDef.Signals.Select(s => s.Name).ToList().AsReadOnly();
            }
            // 回退：返回当前已接收的信号中匹配 dev*_blm_* 模式的
            return Signals.Select(s => s.Name)
                .Where(n => n.StartsWith("dev", StringComparison.OrdinalIgnoreCase) ||
                            n.StartsWith("blm_", StringComparison.OrdinalIgnoreCase))
                .ToList().AsReadOnly();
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
                DebugLog.WriteLine($"MainViewModel.GetFrameNameById: Exception occurred for frameId {frameId:X2} | {ex}");
                return $"CMD_{frameId:X2}";
            }
        }

        /// <summary>
        /// 从双串口监听模式切换走时，断开两个串口并恢复状态
        /// </summary>
        private async Task DisconnectDualIfNeededAsync()
        {
            // 断开 CH1（双串口模式下的事件是 OnDataReceivedCH1）
            if (IsConnected)
            {
                _rawLogger.StopSession();
                await _serialService.DisconnectAsync();
                _serialService.DataReceived -= OnDataReceivedCH1;
            }
            // 断开 CH2
            if (IsConnected2 && _serialService2 != null)
            {
                await _serialService2.DisconnectAsync();
                _serialService2.DataReceived -= OnDataReceivedCH2;
                _serialService2.ConnectionStatusChanged -= OnConnectionStatusChanged2;
            }
        }

        /// <summary>
        /// 数据源模式改变处理
        /// </summary>
        private async void OnDataSourceModeChanged()
        {
            try
            {
                DebugLog.WriteLine($"[MainViewModel] DataSourceMode changed to: {DataSourceMode}");

                if (DataSourceMode == DataSourceMode.Serial)
                {
                    // 切换到单串口模式：停止回放，断开双串口，停止所有发送
                    await DisconnectDualIfNeededAsync();
                    if (SendReplayViewModel.ReplayViewModel?.IsPlaying == true)
                    {
                        SendReplayViewModel.ReplayViewModel.TogglePlayStopCommand.Execute(null);
                    }
                    if (SendReplayViewModel.ReplayViewModel != null)
                    {
                        SendReplayViewModel.ReplayViewModel.IsPlaybackMode = false;
                    }
                    // 恢复自动应答（单串口模式需要）
                    _serialService.EnableAutoResponse = true;
                    // 单串口模式：显示发送Tab，隐藏回放Tab
                    SendReplayViewModel.IsSendEnabled = true;
                    SendReplayViewModel.IsReplayEnabled = false;
                    SendReplayViewModel.SwitchToDbcSend();

                    // 重置 Plot 光标时间上下文，避免沿用回放模式留下的绝对时间基准
                    PlotViewModel?.ResetCursorTimeContext();

                    // 恢复发送/回放面板显示
                    if (SendReplayPanel.IsClosed)
                        SendReplayPanel.State = PanelState.Docked;
                    StatusMessage = "已切换到串口数据模式";
                }
                else if (DataSourceMode == DataSourceMode.Playback)
                {
                    // 切换到回放模式：断开串口连接（含双串口），停止所有发送
                    await DisconnectDualIfNeededAsync();
                    if (IsConnected)
                    {
                        await _serialService.DisconnectAsync();
                        _serialService.DataReceived -= OnDataReceived;
                        _serialService.DataSent -= OnDataSent;
                    }
                    // 停止所有循环发送
                    SendReplayViewModel.StopAllSending();
                    // 恢复自动应答（回放模式不影响）
                    _serialService.EnableAutoResponse = true;
                    if (SendReplayViewModel.ReplayViewModel != null)
                    {
                        SendReplayViewModel.ReplayViewModel.IsPlaybackMode = true;
                    }
                    // 回放模式：隐藏发送Tab，显示回放Tab
                    SendReplayViewModel.IsSendEnabled = false;
                    SendReplayViewModel.IsReplayEnabled = true;
                    SendReplayViewModel.SwitchToReplay();
                    // 恢复发送/回放面板显示
                    if (SendReplayPanel.IsClosed)
                        SendReplayPanel.State = PanelState.Docked;
                    StatusMessage = "已切换到日志回放模式";
                }
                else if (DataSourceMode == DataSourceMode.DualMonitor)
                {
                    // 切换到双串口监听模式：断开当前单串口连接，停止回放，停止所有发送
                    if (IsConnected)
                    {
                        await _serialService.DisconnectAsync();
                        _serialService.DataReceived -= OnDataReceived;
                        _serialService.DataSent -= OnDataSent;
                    }
                    if (SendReplayViewModel.ReplayViewModel?.IsPlaying == true)
                    {
                        SendReplayViewModel.ReplayViewModel.TogglePlayStopCommand.Execute(null);
                    }
                    if (SendReplayViewModel.ReplayViewModel != null)
                    {
                        SendReplayViewModel.ReplayViewModel.IsPlaybackMode = false;
                    }
                    // 停止所有循环发送
                    SendReplayViewModel.StopAllSending();
                    // 双串口模式：关闭整个发送/回放面板，只保留 Plot + Trace
                    SendReplayViewModel.IsSendEnabled = false;
                    SendReplayViewModel.IsReplayEnabled = false;
                    SendReplayPanel.State = PanelState.Closed;
                    StatusMessage = "已切换到双串口监听模式（只收不发）";
                }

                // 通知 UI 更新模式相关的属性
                OnPropertyChanged(nameof(IsDualMonitorMode));
                OnPropertyChanged(nameof(IsSingleSerialMode));
                OnPropertyChanged(nameof(IsSingleSerialDataMode));
                OnPropertyChanged(nameof(IsSerialConfigVisible));
                OnPropertyChanged(nameof(IsSerialStatusVisible));
                OnPropertyChanged(nameof(DirectionColumnHeader));
                OnPropertyChanged(nameof(PortLabel));

                DebugLog.WriteLine($"[MainViewModel] Mode switch to {DataSourceMode} completed");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"[MainViewModel] OnDataSourceModeChanged exception | {ex}");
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

        private int LoadSignals()
        {
            // 从信号映射配置中动态加载所有信号
            var allFields = _mappingService.GetAllFields();
            DebugLog.WriteLine($"[LoadSignals] Loading {allFields.Count} signal fields from mappings");
            var dbcRanges = BuildDbcSignalRanges();
            foreach (var field in allFields)
            {
                var (minValue, maxValue) = GetSignalRange(field, dbcRanges);
                var signalItem = new SignalItem
                {
                    Name = field.Signal,
                    Value = "0",
                    Unit = field.Unit,
                    MinValue = minValue,
                    MaxValue = maxValue
                };
                Signals.Add(new SignalItemViewModel(signalItem));
                // 调试日志：记录handle信号加载
                if (field.Signal.Contains("blm_handle"))
                {
                    DebugLog.WriteLine($"[LoadSignals] Added signal: '{field.Signal}' (offsetByte={field.OffsetByte}, type={field.Type})");
                }
            }
            DebugLog.WriteLine($"[LoadSignals] Total signals loaded: {Signals.Count}");
            return Signals.Count;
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

        /// <summary>
        /// 将 ProtocolParser 加载的协议类型同步到 SerialService
        /// 在加载/重新加载配置后调用
        /// </summary>
        private void SyncProtocolModeToSerialService()
        {
            var protocolType = _protocolParser.ProtocolType;
            var mode = string.Equals(protocolType, "at", StringComparison.OrdinalIgnoreCase)
                ? ProtocolMode.AT
                : ProtocolMode.Hex;

            _serialService.CurrentProtocolMode = mode;
            if (_serialService2 != null)
            {
                _serialService2.CurrentProtocolMode = mode;
            }

            DebugLog.WriteLine($"[MainViewModel] SerialService protocol mode synced to: {mode} (from protocol_type='{protocolType}')");
        }

        private void ReloadSignalMappingsAndSignals()
        {
            var signalStatus = string.Empty;
            SetupSignalMappingWatcher();

            var mappingPath = _externalFileManager.GetSignalMappingFilePath();
            if (string.IsNullOrWhiteSpace(mappingPath))
            {
                signalStatus = "信号加载[GetSignalMappingFilePath]为空";
                DebugLog.WriteLine("Signal mapping path is empty.");
            }

            var reloadOk = _mappingService.Reload(mappingPath);
            if (!reloadOk)
            {
                DebugLog.WriteLine($"Signal mapping reload failed: {mappingPath}");
                var errorDetail = _mappingService.LastError;
                if (!string.IsNullOrWhiteSpace(errorDetail))
                {
                    // 缩短错误信息，避免状态栏过长
                    if (errorDetail.Length > 60)
                    {
                        errorDetail = errorDetail.Substring(0, 60) + "...";
                    }
                    signalStatus = $"信号加载[ReloadMapping]失败: {errorDetail}";
                }
                else
                {
                    signalStatus = "信号加载[ReloadMapping]失败";
                }
                SignalLoadStatus = signalStatus;
                return;
            }

            Signals.Clear();
            try
            {
                var loadedCount = LoadSignals();
                if (loadedCount == 0)
                {
                    signalStatus = "信号加载[LoadSignals]为空";
                }
                else if (reloadOk)
                {
                    signalStatus = string.Empty;
                }
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"[LoadSignals] Exception: {ex}");
                signalStatus = "信号加载[LoadSignals]异常";
            }

            SignalLoadStatus = signalStatus;
        }

        /// <summary>
        /// 监听信号映射文件变更（手动编辑 JSON 后自动刷新状态栏/信号列表）
        /// </summary>
        private void SetupSignalMappingWatcher()
        {
            var mappingPath = _externalFileManager.GetSignalMappingFilePath();
            if (string.IsNullOrWhiteSpace(mappingPath))
            {
                StopSignalMappingWatcher();
                return;
            }

            if (string.Equals(mappingPath, _signalMappingWatchPath, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            StopSignalMappingWatcher();

            var directory = Path.GetDirectoryName(mappingPath);
            var fileName = Path.GetFileName(mappingPath);
            if (string.IsNullOrWhiteSpace(directory) || string.IsNullOrWhiteSpace(fileName))
            {
                DebugLog.WriteLine($"[SignalMappingWatcher] Invalid mapping path: {mappingPath}");
                return;
            }

            _signalMappingWatcher = new FileSystemWatcher(directory, fileName)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName
            };
            _signalMappingWatcher.Changed += OnSignalMappingFileChanged;
            _signalMappingWatcher.Created += OnSignalMappingFileChanged;
            _signalMappingWatcher.Renamed += OnSignalMappingFileChanged;
            _signalMappingWatcher.EnableRaisingEvents = true;
            _signalMappingWatchPath = mappingPath;

            if (_signalMappingReloadTimer == null)
            {
                _signalMappingReloadTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(300)
                };
                _signalMappingReloadTimer.Tick += (s, e) =>
                {
                    _signalMappingReloadTimer.Stop();
                    ReloadSignalMappingsAndSignals();
                    ApplySignalPalette();
                };
            }

            DebugLog.WriteLine($"[SignalMappingWatcher] Watching mapping file: {mappingPath}");
        }

        /// <summary>
        /// 释放信号映射文件监听器
        /// </summary>
        private void StopSignalMappingWatcher()
        {
            if (_signalMappingWatcher != null)
            {
                _signalMappingWatcher.EnableRaisingEvents = false;
                _signalMappingWatcher.Changed -= OnSignalMappingFileChanged;
                _signalMappingWatcher.Created -= OnSignalMappingFileChanged;
                _signalMappingWatcher.Renamed -= OnSignalMappingFileChanged;
                _signalMappingWatcher.Dispose();
                _signalMappingWatcher = null;
            }

            _signalMappingWatchPath = string.Empty;
        }

        /// <summary>
        /// 信号映射文件变化事件（后台线程触发）
        /// </summary>
        private void OnSignalMappingFileChanged(object sender, FileSystemEventArgs e)
        {
            if (System.Windows.Application.Current?.Dispatcher != null)
            {
                System.Windows.Application.Current.Dispatcher.Invoke(() =>
                {
                    SignalLoadStatus = "信号配置变更，重新加载中";
                    _signalMappingReloadTimer?.Stop();
                    _signalMappingReloadTimer?.Start();
                });
            }
            else
            {
                SignalLoadStatus = "信号配置变更，重新加载中";
                _signalMappingReloadTimer?.Stop();
                _signalMappingReloadTimer?.Start();
            }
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
                    // 使用快速头尾读取，避免全量解析日志文件
                    var parser = new SerialLogParser();
                    var (firstTs, lastTs) = parser.GetFirstLastTimestamp(logFilePath);
                    if (firstTs.HasValue)
                        startTime = firstTs.Value.ToString("yyyy-MM-dd HH:mm:ss");
                    if (lastTs.HasValue)
                        endTime = lastTs.Value.ToString("yyyy-MM-dd HH:mm:ss");
                }
                catch (Exception ex)
                {
                    DebugLog.WriteLine($"Failed to parse log file timestamps: {ex}");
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
                        DebugLog.WriteLine($"用户选择了配置目录: {selectedDirectory}");

                        // 设置新的配置目录
                        _externalFileManager.SetConfigDirectory(selectedDirectory);

                        // 重新加载所有配置文件
                        StatusMessage = "正在加载DBC配置...";
                        var reloadResult = await _externalFileManager.ReloadAllFilesAsync();
                        if (reloadResult)
                        {
                            DebugLog.WriteLine("配置文件重新加载成功");

                            // 通知相关ViewModel重新加载数据
                            SendReplayViewModel.ReloadDbcMessages();
                            ReloadSignalMappingsAndSignals();
                            SyncProtocolModeToSerialService();  // 配置切换后同步协议模式
                            ApplySignalPalette();
                            SetupSignalMappingWatcher();
                            DebugLog.WriteLine("已通知ViewModel重新加载数据");

                            // 保存配置
                            SaveAppSettings();

                            StatusMessage = $"DBC配置加载成功 - {Path.GetFileName(selectedDirectory)}";
                        }
                        else
                        {
                            DebugLog.WriteLine("配置文件重新加载失败");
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
                DebugLog.WriteLine($"选择配置文件目录时发生错误 | {ex}");
                System.Windows.MessageBox.Show(
                    $"选择配置文件目录时发生错误: {ex.Message}",
                    "错误",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// 清理资源（包括 Trace 分块存储临时文件）
        /// </summary>
        public void Dispose()
        {
            _traceFlushTimer?.Stop();
            _rxIndicatorTimer?.Stop();
            _txIndicatorTimer?.Stop();
            _rxIndicatorTimer2?.Stop();
            _signalMappingReloadTimer?.Stop();
            StopSignalMappingWatcher();

            // 取消串口1服务事件订阅，防止内存泄漏
            _serialService.ConnectionStatusChanged -= OnConnectionStatusChanged;
            _serialService.DataReceived -= OnDataReceived;
            _serialService.DataReceived -= OnDataReceivedCH1;
            _serialService.DataSent -= OnDataSent;
            _serialService.ErrorOccurred -= OnSerialError;

            // 取消串口2服务事件订阅（如果存在）
            if (_serialService2 != null)
            {
                _serialService2.ConnectionStatusChanged -= OnConnectionStatusChanged2;
                _serialService2.DataReceived -= OnDataReceivedCH2;
                _serialService2.ErrorOccurred -= OnSerialError;
            }

            TraceViewModel?.Dispose();
            _rawLogger.Dispose();  // 关闭日志写入线程并释放资源
        }

    }
}
