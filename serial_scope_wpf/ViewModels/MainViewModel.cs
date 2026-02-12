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

        // ── 服务 ──
        private readonly ISerialService _serialService;
        private readonly IProtocolParser _protocolParser;
        private readonly SignalMappingService _mappingService;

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

            // 初始化服务
            _serialService = new SerialService();
            _protocolParser = new ProtocolParser();
            _mappingService = new SignalMappingService();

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
            // 将 PlotViewModel 一并传入 ReplayViewModel，使回放帧可以驱动 Plot 数据
            ReplayViewModel = new ReplayViewModel(ReplayFiles, TraceViewModel, PlotViewModel);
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

            // 模拟数据生成器已禁用，回放场景使用真实回放文件驱动 Trace
            // 如果需要恢复模拟数据可取消下面注释并调整逻辑
            _mockDataTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(200) // 每200ms生成一条数据
            };
            _mockDataTimer.Tick += OnMockDataTimerTick;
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
            if (IsConnected)
            {
                // 断开连接
                _serialService.DisconnectAsync();
                _serialService.DataReceived -= OnDataReceived;
                IsConnected = false;
            }
            else
            {
                // 连接
                var port = SelectedPort;
                var baud = int.Parse(SelectedBaudRate);
                var success = _serialService.ConnectAsync(port, baud).Result;
                if (success)
                {
                    _serialService.DataReceived += OnDataReceived;
                    IsConnected = true;
                }
            }
        }

        /// <summary>
        /// 串口数据接收处理
        /// </summary>
        private void OnDataReceived(object? sender, byte[] data)
        {
            // 解析数据为 SerialFrame（类似 SerialLogParser 的逻辑）
            var frame = ParseSerialFrame(data);
            if (frame == null) return;

            // 更新Plot时间为当前相对时间
            PlotViewModel.CurrentTime = (DateTime.Now - _baseTime).TotalSeconds;

            // 创建Trace条目
            var traceEntry = new TraceEntry
            {
                Index = ++_traceIndex,
                TimeStamp = $"{(DateTime.Now - _baseTime).TotalSeconds:F3}",
                Channel = "0",
                FrameId = $"0x{frame.Cmd:X2}",
                FrameName = $"CMD_{frame.Cmd:X2}", // 简化名称
                Direction = "Rx",
                Length = frame.Length.ToString(),
                Data = BitConverter.ToString(frame.Data).Replace("-", " "),
                CheckStatus = "OK",
                RawData = frame.Data
            };

            var traceEntryVm = new TraceEntryViewModel(traceEntry);
            TraceViewModel.AddTraceEntry(traceEntryVm);

            // 解码信号并更新Plot
            DecodeAndUpdateSignals(frame);
        }

        /// <summary>
        /// 解析串口数据为 SerialFrame
        /// </summary>
        private SerialFrame? ParseSerialFrame(byte[] data)
        {
            if (data.Length < 8) return null;
            if (data[0] != 0x55 || data[1] != 0xAA) return null;

            var length = (ushort)((data[3] << 8) | data[2]);
            byte complementL = data[4];
            byte complementH = data[5];
            if (complementL != (byte)~data[2] || complementH != (byte)~data[3]) return null;

            var dataStart = 6;
            var crcStart = dataStart + length;
            var expectedTotalLength = crcStart + 2;
            if (data.Length != expectedTotalLength) return null;

            var frameData = new byte[length];
            Array.Copy(data, dataStart, frameData, 0, length);

            return new SerialFrame
            {
                Timestamp = DateTime.Now,
                Direction = "Rx",
                RawData = data,
                Data = frameData,
                Cmd = frameData.Length > 0 ? frameData[0] : (byte)0,
                Length = length,
                Crc = (ushort)((data[crcStart + 1] << 8) | data[crcStart])
            };
        }

        /// <summary>
        /// 解码信号并更新Plot
        /// </summary>
        private void DecodeAndUpdateSignals(SerialFrame frame)
        {
            // 添加帧数据调试信息
            var hexData = BitConverter.ToString(frame.Data).Replace("-", " ");
            System.IO.File.AppendAllText(@"C:\temp\debug.log", 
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
                    System.IO.File.AppendAllText(@"C:\temp\debug.log", 
                        $"[MainViewModel] Updated signal '{field.Signal}' at offset {field.Offset}, bit {field.Bit}, value: {decodedValue ?? "null"}, frame.Data.Length: {frame.Data.Length}\n");
                }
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
            foreach (var field in allFields)
            {
                var signalItem = new SignalItem
                {
                    Name = field.Signal,
                    Value = "no active",
                    Unit = field.Unit
                };
                Signals.Add(new SignalItemViewModel(signalItem));
            }
        }

        private void LoadTraceEntries()
        {
            // 删除预设的Trace数据，让Trace页面从空的开始
            // 这样可以更好地观察模拟数据生成的效果
        }

        private void LoadReplayFiles()
        {
            // 获取项目根目录（相对于输出目录向上两级）
            var projectRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", ".."));

            // 仅保留项目内带的测试 trace 文件，方便回放验证
            ReplayFiles.Add(new ReplayFileViewModel(new ReplayFile
            {
                FileName = "trace-20260105-17-07-46.txt",
                StartTime = "2026-01-05 17:07:48",
                EndTime = "2026-01-05 17:10:00",
                SendStatus = "完成",
                FilePath = System.IO.Path.GetFullPath(System.IO.Path.Combine(projectRoot, "Configs", "frames", "trace-20260105-17-07-46.txt"))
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
