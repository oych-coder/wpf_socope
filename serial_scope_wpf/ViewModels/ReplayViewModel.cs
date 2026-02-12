using System;
using System.Collections.ObjectModel;
using System.IO;
using Microsoft.Win32;
using serial_scope_wpf.ViewModels.Base;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// 回放控制 ViewModel
    /// 支持文件列表管理、速度倍率、进度、播放/暂停/停止
    /// </summary>
    public sealed class ReplayViewModel : ObservableObject
    {
        private double _speedMultiplier = 1.0;
        private double _progress;
        private string _currentTime = "00:00:00";
        private string _totalTime = "00:00:00";
        private bool _isPlaying;
        private bool _isPaused;

        public ObservableCollection<ReplayFileViewModel> ReplayFiles { get; }

        /// <summary>回放速度倍率</summary>
        public double SpeedMultiplier
        {
            get => _speedMultiplier;
            set => SetProperty(ref _speedMultiplier, value);
        }

        /// <summary>进度条 0~100</summary>
        public double Progress
        {
            get => _progress;
            set => SetProperty(ref _progress, value);
        }

        /// <summary>当前回放时间</summary>
        public string CurrentTime
        {
            get => _currentTime;
            set => SetProperty(ref _currentTime, value);
        }

        /// <summary>总时长</summary>
        public string TotalTime
        {
            get => _totalTime;
            set => SetProperty(ref _totalTime, value);
        }

        /// <summary>是否正在播放</summary>
        public bool IsPlaying
        {
            get => _isPlaying;
            set => SetProperty(ref _isPlaying, value);
        }

        /// <summary>是否暂停</summary>
        public bool IsPaused
        {
            get => _isPaused;
            set => SetProperty(ref _isPaused, value);
        }

        // ── 命令 ──
        public RelayCommand AddFileCommand { get; }
        public RelayCommand RemoveSelectedCommand { get; }
        public RelayCommand MoveUpCommand { get; }
        public RelayCommand MoveDownCommand { get; }
        public RelayCommand ClearAllCommand { get; }
        public RelayCommand PlayCommand { get; }
        public RelayCommand PauseCommand { get; }
        public RelayCommand StopCommand { get; }
        public RelayCommand SetSpeedCommand { get; }

    private readonly serial_scope_wpf.Services.IReplayService _replayService;
    private readonly TraceViewModel _traceViewModel;
    private readonly PlotViewModel? _plotViewModel;
    private readonly serial_scope_wpf.Services.SignalMappingService _mappingService;
    private bool _hasSetBaseTime = false; // 是否已经设置过基准时间
    private int _traceEntryCount = 0; // 序号计数器
    private DateTime? _startTime; // 回放开始时间

        public ReplayViewModel(ObservableCollection<ReplayFileViewModel> replayFiles, TraceViewModel traceViewModel, PlotViewModel? plotViewModel = null)
        {
            ReplayFiles = replayFiles;
            _traceViewModel = traceViewModel;
            _plotViewModel = plotViewModel;

            // 实例化回放服务（后续可改为 DI 注入）
            _replayService = new serial_scope_wpf.Services.ReplayService();
            _replayService.FrameReady += OnFrameReady;

            // 加载 signal mapping 配置
            _mappingService = new serial_scope_wpf.Services.SignalMappingService();

            AddFileCommand = new RelayCommand(_ =>
            {
                var dlg = new OpenFileDialog()
                {
                    Multiselect = true,
                    Filter = "Trace files|*.txt;*.log;*.slog|All files|*.*"
                };

                bool? result = dlg.ShowDialog();
                if (result == true)
                {
                    foreach (var file in dlg.FileNames)
                    {
                        // 解析回放文件以提取起止时间（使用本项目的 SerialLogParser）
                        string start = string.Empty;
                        string end = string.Empty;
                        try
                        {
                            var parser = new serial_scope_wpf.Services.SerialLogParser();
                            var frames = parser.ParseLogFile(file);
                            if (frames != null && frames.Count > 0)
                            {
                                var min = frames[0].Timestamp;
                                var max = frames[0].Timestamp;
                                foreach (var f in frames)
                                {
                                    if (f.Timestamp < min) min = f.Timestamp;
                                    if (f.Timestamp > max) max = f.Timestamp;
                                }
                                start = min.ToString("yyyy-MM-dd HH:mm:ss");
                                end = max.ToString("yyyy-MM-dd HH:mm:ss");
                            }
                        }
                        catch
                        {
                            // 忽略解析错误，保持添加功能可用
                        }

                        var model = new Models.ReplayFile
                        {
                            FileName = Path.GetFileName(file),
                            FilePath = file,
                            StartTime = start,
                            EndTime = end,
                            SendStatus = string.IsNullOrEmpty(start) ? "无" : "就绪"
                        };
                        ReplayFiles.Add(new ReplayFileViewModel(model));
                    }
                }
            });

            RemoveSelectedCommand = new RelayCommand(_ =>
            {
                for (int i = ReplayFiles.Count - 1; i >= 0; i--)
                {
                    if (ReplayFiles[i].IsSelected)
                        ReplayFiles.RemoveAt(i);
                }
            });
            MoveUpCommand = new RelayCommand(_ => { /* 阶段5f实现 */ });
            MoveDownCommand = new RelayCommand(_ => { /* 阶段5f实现 */ });
            ClearAllCommand = new RelayCommand(_ => ReplayFiles.Clear());
            PlayCommand = new RelayCommand(async _ =>
            {
                // 重置计数器和状态
                _traceEntryCount = 0;
                _startTime = null;
                _hasSetBaseTime = false;
                Progress = 0;
                CurrentTime = "00:00:00";

                // 开始回放前清除时间基准，让它使用文件中的时间戳
                if (_plotViewModel != null)
                {
                    _plotViewModel.AbsoluteTimeBase = null;
                    _plotViewModel.IsUpdating = true; // 确保plot自动滚动被启用
                    System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[ReplayViewModel] Cleared AbsoluteTimeBase and enabled auto-scroll for replay\n");
                }

                // 简单策略：如果没有加载文件，尝试加载第一个回放文件（示范用途）
                if (_replayService != null && ReplayFiles.Count > 0)
                {
                    var file = ReplayFiles[0];
                    // 检查发送状态，只有状态为"完成"或空字符串时才允许回放
                    if (string.IsNullOrEmpty(file.SendStatus) || file.SendStatus == "完成")
                    {
                        try
                        {
                            await _replayService.LoadAsync(file.FilePath);
                            _replayService.SetSpeed(SpeedMultiplier);
                            _replayService.Start();
                            IsPlaying = true; IsPaused = false;
                        }
                        catch (Exception ex)
                        {
                            // 记录错误但不崩溃程序
                            System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[ReplayViewModel] Failed to start replay: {ex.Message}\n");
                        }
                    }
                    else
                    {
                        // 发送状态不是"完成"，不启动回放
                        System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[ReplayViewModel] Cannot start replay: SendStatus is '{file.SendStatus}'\n");
                    }
                }
            });
            PauseCommand = new RelayCommand(_ =>
            {
                _replayService?.Pause();
                IsPaused = true;
            });
            StopCommand = new RelayCommand(_ =>
            {
                _replayService?.Stop();
                IsPlaying = false; IsPaused = false; Progress = 0;
                CurrentTime = "00:00:00";
                _traceEntryCount = 0; // 重置序号计数器
                _startTime = null; // 重置开始时间
                _hasSetBaseTime = false; // 重置基准时间标志
            });
            SetSpeedCommand = new RelayCommand(p =>
            {
                if (p is string s && double.TryParse(s, out var speed))
                {
                    SpeedMultiplier = speed;
                    _replayService?.SetSpeed(speed);
                }
            });
        }

        private void OnFrameReady(serial_scope_wpf.Services.SerialFrame frame)
        {
            // 递增序号计数器
            _traceEntryCount++;

            // 将 SerialFrame 转换为 TraceEntryViewModel 并加入 TraceViewModel
            var dataString = BitConverter.ToString(frame.Data).Replace("-", " ");
            var traceModel = new Models.TraceEntry
            {
                Index = _traceEntryCount, // 使用递增的序号
                TimeStamp = "0.000", // 初始设置为0，稍后会由TraceViewModel更新为正确的相对时间
                Channel = "0",
                FrameId = $"0x{frame.Cmd:X2}",
                FrameName = $"Cmd_0x{frame.Cmd:X2}",
                Direction = frame.Direction,
                Length = frame.Length.ToString(),
                Data = dataString,
                CheckStatus = "OK",
                RawData = frame.Data
            };

            var vm = new TraceEntryViewModel(traceModel);

            // 将所有 UI 更新（Trace 列表、Plot signals 和 CurrentTime）在 UI 线程执行，避免跨线程问题
            App.Current.Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    // 如果是第一帧，设置基准时间
                    if (!_hasSetBaseTime)
                    {
                        _traceViewModel.UpdateBaseTime(frame.Timestamp);
                        _hasSetBaseTime = true;
                        _startTime = frame.Timestamp; // 记录回放开始时间
                    }

                    _traceViewModel.AddTraceEntry(vm);

                    // 设置正确的相对时间
                    if (_startTime.HasValue)
                    {
                        double relativeSeconds = (frame.Timestamp - _startTime.Value).TotalSeconds;
                        vm.UpdateRelativeTime(relativeSeconds);
                        // 确保时间显示也被更新（特别是绝对时间格式）
                        vm.UpdateTimeDisplay(_traceViewModel.TimeDisplayFormat, _startTime.Value);
                    }

                    // 更新回放进度和时间显示
                    if (_startTime.HasValue)
                    {
                        var currentTime = frame.Timestamp - _startTime.Value;
                        CurrentTime = currentTime.ToString(@"hh\:mm\:ss\.fff");
                        
                        // 计算进度（基于帧数的简单估算）
                        Progress = Math.Min((_traceEntryCount / 1000.0) * 100, 100);
                    }

                    // 额外：将回放帧的信号值更新到 Plot/Signals（只处理用户关心的两个信号）
                    if (_plotViewModel != null && _plotViewModel.Signals != null)
                    {
                        // 如果还没有设置 AbsoluteTimeBase，则以第一帧时间作为基准
                        if (!_plotViewModel.AbsoluteTimeBase.HasValue)
                        {
                            _plotViewModel.AbsoluteTimeBase = frame.Timestamp;
                            System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[ReplayViewModel] Set AbsoluteTimeBase to {frame.Timestamp}\n");
                        }
                        var baseTime = _plotViewModel.AbsoluteTimeBase ?? frame.Timestamp;
                        double seconds = (frame.Timestamp - baseTime).TotalSeconds;
                        _plotViewModel.CurrentTime = seconds;
                        System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[ReplayViewModel] Frame timestamp: {frame.Timestamp}, baseTime: {baseTime}, seconds: {seconds}\n");

                            // 使用配置化的映射解析任意命令的字段
                            if (frame.Data != null)
                            {
                                var fields = _mappingService.GetFieldsForCmd(frame.Cmd);
                                foreach (var f in fields)
                                {
                                    var decoded = serial_scope_wpf.Services.SignalMappingService.DecodeField(frame.Data, f);
                                    
                                    if (decoded != null)
                                    {
                                        foreach (var s in _plotViewModel.Signals)
                                        {
                                            if (s.Name == f.Signal)
                                            {
                                                System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[ReplayViewModel] Setting signal '{s.Name}' from '{s.Value}' to '{decoded}' at time {seconds:F3}\n");
                                                s.Value = decoded;
                                                if (!string.IsNullOrEmpty(f.Unit)) s.Unit = f.Unit;
                                            }
                                        }
                                    }
                                }
                                
                                // 在同一数据帧下，为所有映射的信号强制确认值，确保在同一时间戳上都有数据点
                                // 即使信号值没有变化，也要添加数据点表示信号被确认接收
                                foreach (var f in fields)
                                {
                                    foreach (var s in _plotViewModel.Signals)
                                    {
                                        if (s.Name == f.Signal)
                                        {
                                            s.ConfirmValue();
                                            System.IO.File.AppendAllText(@"C:\temp\debug.log", $"[ReplayViewModel] Confirmed signal '{s.Name}' at time {seconds:F3}\n");
                                        }
                                    }
                                }
                            }
                    }
                }
                catch
                {
                    // 保持稳定性：记录或忽略错误（这里选择忽略以免回放中断）
                }
            }));
        }
    }
}
