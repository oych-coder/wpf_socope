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
    private int _stepMilliseconds = 0;
        private double _progress;
        private string _currentTime = "00:00:00";
        private string _totalTime = "00:00:00";
        private bool _isPlaying;
        private bool _isPaused;
        private bool _isPlaybackMode;
        private int _totalFrames;

        public ObservableCollection<ReplayFileViewModel> ReplayFiles { get; }

        /// <summary>是否处于回放模式</summary>
        public bool IsPlaybackMode
        {
            get => _isPlaybackMode;
            set => SetProperty(ref _isPlaybackMode, value);
        }

        /// <summary>总帧数</summary>
        public int TotalFrames
        {
            get => _totalFrames;
            set => SetProperty(ref _totalFrames, value);
        }

        /// <summary>获取帧名称的委托（用于DBC消息名称）</summary>
        public Func<byte, string>? GetFrameNameCallback { get; set; }

        /// <summary>回放速度倍率</summary>
        public double SpeedMultiplier
        {
            get => _speedMultiplier;
            set => SetProperty(ref _speedMultiplier, value);
        }

        /// <summary>回放步长（毫秒），用于批量推进播放</summary>
        public int StepMilliseconds
        {
            get => _stepMilliseconds;
            set
            {
                if (SetProperty(ref _stepMilliseconds, value))
                {
                    _replayService?.SetStepMilliseconds(_stepMilliseconds);
                }
            }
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
    private ReplayFileViewModel? _currentPlayingFile; // 当前正在播放的文件
    private int _traceEntryCount = 0; // 序号计数器
    private DateTime? _startTime; // 回放开始时间

        public ReplayViewModel(ObservableCollection<ReplayFileViewModel> replayFiles, TraceViewModel traceViewModel, PlotViewModel? plotViewModel, serial_scope_wpf.Services.SignalMappingService mappingService)
        {
            ReplayFiles = replayFiles;
            _traceViewModel = traceViewModel;
            _plotViewModel = plotViewModel;

            // 实例化回放服务（后续可改为 DI 注入）
            _replayService = new serial_scope_wpf.Services.ReplayService();
            _replayService.FrameReady += OnFrameReady;
            _replayService.PlaybackStopped += OnPlaybackStopped;

            // 复用主ViewModel的映射服务，确保回放解码与当前配置一致
            _mappingService = mappingService ?? throw new ArgumentNullException(nameof(mappingService));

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
                Console.WriteLine( $"[ReplayViewModel.PlayCommand] Play button clicked, IsPlaybackMode: {IsPlaybackMode}\n");

                // 重置计数器和状态
                _traceEntryCount = 0;
                _startTime = null;
                _hasSetBaseTime = false;
                Progress = 0;
                CurrentTime = "00:00:00";

                Console.WriteLine( $"[ReplayViewModel.PlayCommand] Reset counters, ReplayFiles.Count: {ReplayFiles.Count}\n");

                // 开始回放前清除时间基准，让它使用文件中的时间戳
                if (_plotViewModel != null)
                {
                    _plotViewModel.AbsoluteTimeBase = null;
                    _plotViewModel.IsUpdating = true; // 确保plot自动滚动被启用
                    Console.WriteLine( $"[ReplayViewModel] Cleared AbsoluteTimeBase and enabled auto-scroll for replay\n");
                }

                // 简单策略：如果没有加载文件，尝试加载第一个回放文件（示范用途）
                if (_replayService != null && ReplayFiles.Count > 0)
                {
                    var file = ReplayFiles[0];
                    Console.WriteLine( $"[ReplayViewModel.PlayCommand] Selected file: {file.FileName}, Status: {file.SendStatus}, Path: {file.FilePath}\n");
                    // 检查发送状态，只有状态为"就绪"或"完成"时才允许回放
                    if (file.SendStatus == "就绪" || file.SendStatus == "完成")
                    {
                        Console.WriteLine( $"[ReplayViewModel.PlayCommand] File status is ready, starting load...\n");

                        try
                        {
                            await _replayService.LoadAsync(file.FilePath);
                            Console.WriteLine( $"[ReplayViewModel.PlayCommand] File loaded successfully\n");

                            // 设置总帧数用于进度计算
                            TotalFrames = _replayService.GetFrameCount();
                            Console.WriteLine( $"[ReplayViewModel.PlayCommand] TotalFrames: {TotalFrames}, SpeedMultiplier: {SpeedMultiplier}\n");

                            _replayService.SetSpeed(SpeedMultiplier);
                            _replayService.SetStepMilliseconds(StepMilliseconds);
                            _replayService.Start();
                            IsPlaying = true; IsPaused = false;

                            // 更新文件状态为播放中
                            _currentPlayingFile = file;
                            file.SendStatus = "播放中";

                            Console.WriteLine( $"[ReplayViewModel.PlayCommand] Playback started successfully\n");
                        }
                        catch (Exception ex)
                        {
                            // 记录错误但不崩溃程序
                            Console.WriteLine( $"[ReplayViewModel.PlayCommand] Failed to start replay: {ex.Message}\n{ex.StackTrace}\n");
                        }
                    }
                    else
                    {
                        Console.WriteLine( $"[ReplayViewModel.PlayCommand] File status '{file.SendStatus}' is not '就绪' or '完成', cannot start replay\n");
                    }
                }
                else
                {
                    Console.WriteLine( $"[ReplayViewModel.PlayCommand] No replay service or no files available. Service: {_replayService != null}, Files: {ReplayFiles.Count}\n");
                }
            });
            PauseCommand = new RelayCommand(_ =>
            {
                _replayService?.Pause();
                IsPaused = true;
                // 更新文件状态为暂停
                if (_currentPlayingFile != null)
                {
                    _currentPlayingFile.SendStatus = "暂停";
                }
            });
            StopCommand = new RelayCommand(_ =>
            {
                _replayService?.Stop();
                IsPlaying = false; IsPaused = false; Progress = 0;
                CurrentTime = "00:00:00";
                _traceEntryCount = 0; // 重置序号计数器
                _startTime = null; // 重置开始时间
                _hasSetBaseTime = false; // 重置基准时间标志
                TotalFrames = 0; // 重置总帧数
                // 更新文件状态为完成
                if (_currentPlayingFile != null)
                {
                    _currentPlayingFile.SendStatus = "完成";
                    _currentPlayingFile = null;
                }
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
            Console.WriteLine( $"[ReplayViewModel.OnFrameReady] Frame received, IsPlaybackMode: {IsPlaybackMode}, CMD: 0x{frame.Cmd:X2}, Data.Length: {frame.Data?.Length ?? 0}\n");

            // 只有在回放模式下才处理回放数据
            if (!IsPlaybackMode)
            {
                Console.WriteLine( $"[ReplayViewModel.OnFrameReady] Ignoring frame because not in playback mode\n");
                return;
            }

            Console.WriteLine( $"[ReplayViewModel.OnFrameReady] Processing frame in playback mode\n");

            // 递增序号计数器
            _traceEntryCount++;

            // 将 SerialFrame 转换为 TraceEntryViewModel 并加入 TraceViewModel
            var dataBytes = frame.Data ?? Array.Empty<byte>();
            var dataString = BitConverter.ToString(dataBytes).Replace("-", " ");
            var traceModel = new Models.TraceEntry
            {
                Index = _traceEntryCount, // 使用递增的序号
                TimeStamp = "0.000", // 初始设置为0，稍后会由TraceViewModel更新为正确的相对时间
                FrameId = $"0x{frame.Cmd:X2}",
                FrameName = GetFrameNameCallback?.Invoke(frame.Cmd) ?? $"CMD_{frame.Cmd:X2}", // 使用DBC消息名称
                Direction = frame.Direction,
                Length = frame.Length.ToString(),
                Data = dataString,
                CheckStatus = "OK",
                RawData = dataBytes
            };

            var vm = new TraceEntryViewModel(traceModel);

            // 将所有 UI 更新（Trace 列表、Plot signals 和 CurrentTime）在 UI 线程执行，避免跨线程问题
            App.Current.Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    // 若 TraceViewModel 尚未初始化，直接跳过避免空引用
                    var traceViewModel = _traceViewModel;
                    if (traceViewModel == null)
                    {
                        return;
                    }

                    // 如果全局暂停，则跳过此帧，不更新UI
                    if (traceViewModel.MainViewModel?.IsPausedAll == true)
                    {
                        return;
                    }

                    // 如果是第一帧，设置基准时间
                    if (!_hasSetBaseTime)
                    {
                        traceViewModel.UpdateBaseTime(frame.Timestamp);
                        _hasSetBaseTime = true;
                        _startTime = frame.Timestamp; // 记录回放开始时间
                    }

                    traceViewModel.AddTraceEntry(vm);

                    // 设置正确的相对时间
                    if (_startTime.HasValue)
                    {
                        double relativeSeconds = (frame.Timestamp - _startTime.Value).TotalSeconds;
                        vm.UpdateRelativeTime(relativeSeconds);
                        // 确保时间显示也被更新（特别是绝对时间格式）
                        vm.UpdateTimeDisplay(traceViewModel.TimeDisplayFormat, _startTime.Value);
                    }

                    // 更新回放进度和时间显示
                    if (_startTime.HasValue)
                    {
                        var currentTime = frame.Timestamp - _startTime.Value;
                        CurrentTime = currentTime.ToString(@"hh\:mm\:ss\.fff");
                        
                        // 计算进度（基于帧数）
                        if (TotalFrames > 0)
                        {
                            Progress = Math.Min((_traceEntryCount / (double)TotalFrames) * 100, 100);
                        }
                    }

                    // 额外：将回放帧的信号值更新到 Plot/Signals
                    // 注意：目前更新所有信号，阶段5完成后将只更新已添加到Plot的信号
                    if (_plotViewModel != null && _plotViewModel.Signals != null)
                    {
                        // 如果还没有设置 AbsoluteTimeBase，则以第一帧时间作为基准
                        if (!_plotViewModel.AbsoluteTimeBase.HasValue)
                        {
                            _plotViewModel.AbsoluteTimeBase = frame.Timestamp;
                            Console.WriteLine( $"[ReplayViewModel] Set AbsoluteTimeBase to {frame.Timestamp}\n");
                        }
                        var baseTime = _plotViewModel.AbsoluteTimeBase ?? frame.Timestamp;
                        double seconds = (frame.Timestamp - baseTime).TotalSeconds;
                        _plotViewModel.CurrentTime = seconds;
                        Console.WriteLine( $"[ReplayViewModel] Frame timestamp: {frame.Timestamp}, baseTime: {baseTime}, seconds: {seconds}\n");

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
                                                Console.WriteLine( $"[ReplayViewModel] Setting signal '{s.Name}' from '{s.Value}' to '{decoded}' at time {seconds:F3}\n");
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
                                            Console.WriteLine( $"[ReplayViewModel] Confirmed signal '{s.Name}' at time {seconds:F3}\n");
                                        }
                                    }
                                }
                            }
                    }
                }
                catch (Exception ex)
                {
                    // 保持稳定性：记录错误但不中断回放
                    Console.WriteLine($"[ReplayViewModel.OnFrameReady] UI update error: {ex}");
                }
            }));
        }

        /// <summary>
        /// 回放停止事件处理
        /// </summary>
        private void OnPlaybackStopped()
        {
            // 在UI线程上更新播放状态
            App.Current.Dispatcher.BeginInvoke(new Action(() =>
            {
                IsPlaying = false;
                IsPaused = false;
                Progress = 100; // 回放完成时进度设为100%
                // 更新文件状态为完成
                if (_currentPlayingFile != null)
                {
                    _currentPlayingFile.SendStatus = "完成";
                    _currentPlayingFile = null;
                }
                Console.WriteLine( $"[ReplayViewModel] Playback stopped, total frames: {_traceEntryCount}\n");
            }));
        }
    }
}
