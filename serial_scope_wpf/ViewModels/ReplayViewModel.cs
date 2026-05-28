using Microsoft.Win32;
using serial_scope_wpf.Helpers;
using serial_scope_wpf.Services;
using serial_scope_wpf.ViewModels.Base;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Threading;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// 回放控制 ViewModel
    /// 支持文件列表管理、速度倍率、进度、播放/暂停/停止
    /// </summary>
    public sealed class ReplayViewModel : ObservableObject, IDisposable
    {
        private long _uiPendingCount;
        private long _uiLatencySumMs;
        private long _uiLatencySamples;
        private long _uiWorkSumMs;
        private long _uiWorkSamples;
        private long _uiWorkMaxMs;
        private const int UiWorkWarnMs = 50;
        private const int UiLatencyWarnMs = 200;
        private readonly ConcurrentQueue<serial_scope_wpf.Services.SerialFrame> _pendingFrames = new();
        private int _drainScheduled;
        private long _lastDrainScheduleTicks;
        private int _uiFrameCounter;
        private int _lastUiFrameStride = 1;
        private volatile bool _isStopping;
        private volatile bool _forceStopRequested;
        private readonly DispatcherTimer _uiDrainTimer;
        private int _uiDrainBudgetMs = 8;
        private TimeSpan _uiDrainInterval = TimeSpan.FromMilliseconds(16);
        private bool _fixedUiFpsEnabled = true;
        private int _fixedUiFps = 60;
        private TimeSpan _fixedUiFrameInterval = TimeSpan.FromMilliseconds(16);
        // 回放不丢帧模式：提高批处理上限，关闭采样与丢弃
        private int _maxUiFramesPerBatch = 2000;
        // 缓存批处理列表，避免每次 DrainPendingFrames 都 new List（20K × 8B = 160KB → LOH 碎片）
        private List<serial_scope_wpf.Services.SerialFrame>? _reusableBatchList;
        private const int UiStrideThreshold1 = int.MaxValue;
        private const int UiStrideThreshold2 = int.MaxValue;
        private const int UiStrideThreshold3 = int.MaxValue;
        private const int UiDropThreshold = int.MaxValue;
        private const int UiDropKeep = 0;
        private readonly bool _forceNoDrop = true;
        private double _speedMultiplier = 1.0;
        private int _stepMilliseconds = 0;
        private ReplaySpeedOption? _selectedSpeedOption;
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

        private void OnReplayFilesCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (e.OldItems != null)
            {
                foreach (var item in e.OldItems)
                {
                    if (item is ReplayFileViewModel oldRv)
                    {
                        oldRv.PropertyChanged -= OnReplayFilePropertyChanged;
                    }
                }
            }

            if (e.NewItems != null)
            {
                foreach (var item in e.NewItems)
                {
                    if (item is ReplayFileViewModel newRv)
                    {
                        newRv.PropertyChanged += OnReplayFilePropertyChanged;
                    }
                }
            }

            UpdatePlayCommandCanExecute();
        }

        private void OnReplayFilePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (sender is not ReplayFileViewModel rv) return;

            if (e.PropertyName == nameof(ReplayFileViewModel.IsSelected))
            {
                // 如果某一项被选中，则取消其他项的选中状态（确保单选）
                if (rv.IsSelected)
                {
                    foreach (var other in ReplayFiles)
                    {
                        if (!ReferenceEquals(other, rv) && other.IsSelected)
                        {
                            other.IsSelected = false;
                        }
                    }
                }
            }

            // 刷新播放按钮可用性
            UpdatePlayCommandCanExecute();
        }

        private void UpdatePlayCommandCanExecute()
        {
            try
            {
                TogglePlayStopCommand?.RaiseCanExecuteChanged();
            }
            catch
            {
                // ignore if command not yet initialized
            }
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
            private set => SetProperty(ref _speedMultiplier, value);
        }

        /// <summary>回放速度档位列表（倍率 + 步长）</summary>
        public ObservableCollection<ReplaySpeedOption> SpeedOptions { get; }

        /// <summary>当前选中的回放速度档位</summary>
        public ReplaySpeedOption? SelectedSpeedOption
        {
            get => _selectedSpeedOption;
            set
            {
                if (SetProperty(ref _selectedSpeedOption, value))
                {
                    ApplySpeedOption(_selectedSpeedOption);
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
            set
            {
                if (SetProperty(ref _isPlaying, value))
                {
                    UpdatePlayCommandCanExecute();
                }
            }
        }

        /// <summary>是否启用固定 UI 帧率渲染</summary>
        public bool FixedUiFpsEnabled
        {
            get => _fixedUiFpsEnabled;
            set
            {
                if (SetProperty(ref _fixedUiFpsEnabled, value))
                {
                    ApplyFixedUiFpsSettings();
                }
            }
        }

        /// <summary>固定 UI 帧率（FPS）</summary>
        public int FixedUiFps
        {
            get => _fixedUiFps;
            set
            {
                if (SetProperty(ref _fixedUiFps, value))
                {
                    ApplyFixedUiFpsSettings();
                }
            }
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
        public RelayCommand TogglePlayStopCommand { get; }
        public RelayCommand PauseCommand { get; }

        private readonly serial_scope_wpf.Services.IReplayService _replayService;
        private readonly TraceViewModel _traceViewModel;
        private readonly PlotViewModel? _plotViewModel;
        private readonly serial_scope_wpf.Services.SignalMappingService _mappingService;
        private Dictionary<string, SignalItemViewModel>? _cachedSignalLookup; // 缓存信号字典，避免每批重建
        private bool _hasSetBaseTime = false; // 是否已经设置过基准时间
        private ReplayFileViewModel? _currentPlayingFile; // 当前正在播放的文件
        private int _traceEntryCount = 0; // 序号计数器
        private DateTime? _startTime; // 回放开始时间
        private DateTime? _fileStartTimestamp; // 文件内第一帧时间戳（用于时间进度计算）
        private TimeSpan _fileTotalDuration = TimeSpan.Zero; // 文件总时长

        public ReplayViewModel(ObservableCollection<ReplayFileViewModel> replayFiles, TraceViewModel traceViewModel, PlotViewModel? plotViewModel, serial_scope_wpf.Services.SignalMappingService mappingService)
        {
            ReplayFiles = replayFiles;
            // 监听文件列表及条目改动，以便在勾选变化时更新播放按钮状态
            ReplayFiles.CollectionChanged += OnReplayFilesCollectionChanged;
            foreach (var rf in ReplayFiles)
            {
                rf.PropertyChanged += OnReplayFilePropertyChanged;
            }
            _traceViewModel = traceViewModel;
            _plotViewModel = plotViewModel;

            // 实例化回放服务（后续可改为 DI 注入）
            _replayService = new serial_scope_wpf.Services.ReplayService();
            _replayService.FrameReady += OnFrameReady;
            _replayService.PlaybackStopped += OnPlaybackStopped;

            // 注册背压回调：让 ReplayService 感知下游队列深度，防止内存无限增长
            if (_replayService is serial_scope_wpf.Services.ReplayService concreteService)
            {
                concreteService.GetPendingCount = () => Interlocked.Read(ref _uiPendingCount);
            }

            // 回放不丢帧模式：关闭固定帧率限制，允许更高刷新吞吐
            FixedUiFpsEnabled = false;
            FixedUiFps = 60;

            // 速度档位：统一通过构建函数创建，避免不同路径出现不一致
            SpeedOptions = BuildDefaultSpeedOptions();
            // 注意：不在这里设置 SelectedSpeedOption，由 ApplyReplaySettings 统一处理默认速度档位

            // 加载回放配置（包含批量回放默认参数和默认速度档位选择）
            ApplyReplaySettings();

            // 复用主ViewModel的映射服务，确保回放解码与当前配置一致
            _mappingService = mappingService ?? throw new ArgumentNullException(nameof(mappingService));

            _uiDrainTimer = new DispatcherTimer(System.Windows.Threading.DispatcherPriority.Render)
            {
                Interval = _uiDrainInterval
            };
            _uiDrainTimer.Tick += (_, _) => DrainPendingFrames();

            ApplyFixedUiFpsSettings();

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
                        // 快速读取首尾时间戳（仅读文件头尾几行，毫秒级完成）
                        string start = string.Empty;
                        string end = string.Empty;
                        try
                        {
                            var parser = new serial_scope_wpf.Services.SerialLogParser();
                            var (firstTs, lastTs) = parser.GetFirstLastTimestamp(file);
                            if (firstTs.HasValue)
                            {
                                start = firstTs.Value.ToString("yyyy-MM-dd HH:mm:ss");
                                end = (lastTs ?? firstTs.Value).ToString("yyyy-MM-dd HH:mm:ss");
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
            TogglePlayStopCommand = new RelayCommand(async _ =>
            {
                if (IsPlaying)
                {
                    StopPlayback();
                    return;
                }

                await StartPlaybackAsync();
            }, _ => IsPlaying || ReplayFiles.Any(f => f.IsSelected));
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
        }

        private async System.Threading.Tasks.Task StartPlaybackAsync()
        {
            DebugLog.WriteLine($"[ReplayViewModel.PlayCommand] Play button clicked, IsPlaybackMode: {IsPlaybackMode}\n");

            // 重置计数器和状态
            ClearPendingFrames();
            _traceEntryCount = 0;
            _startTime = null;
            _hasSetBaseTime = false;
            Progress = 0;
            CurrentTime = "00:00:00";

            // 清空 Trace 和 Plot，确保回放从初始状态输出
            _traceViewModel.Clear();
            _plotViewModel?.Clear();

            DebugLog.WriteLine($"[ReplayViewModel.PlayCommand] Reset counters, ReplayFiles.Count: {ReplayFiles.Count}\n");

            // 开始回放前清除时间基准，让它使用文件中的时间戳
            if (_plotViewModel != null)
            {
                _plotViewModel.AbsoluteTimeBase = null;
                _plotViewModel.IsUpdating = true; // 确保plot自动滚动被启用
                DebugLog.WriteLine($"[ReplayViewModel] Cleared AbsoluteTimeBase and enabled auto-scroll for replay\n");
            }

            // 简单策略：如果没有加载文件，尝试加载第一个回放文件（示范用途）
            if (_replayService != null && ReplayFiles.Count > 0)
            {
                // 优先使用用户勾选的文件（IsSelected），如果没有勾选则使用第一个文件
                var file = ReplayFiles.FirstOrDefault(f => f.IsSelected) ?? ReplayFiles[0];
                DebugLog.WriteLine($"[ReplayViewModel.PlayCommand] Selected file: {file.FileName}, Status: {file.SendStatus}, Path: {file.FilePath}\n");
                // 检查发送状态，只有状态为"就绪"或"完成"时才允许回放
                if (file.SendStatus == "就绪" || file.SendStatus == "完成")
                {
                    DebugLog.WriteLine($"[ReplayViewModel.PlayCommand] File status is ready, starting load...\n");

                    try
                    {
                        await _replayService.LoadAsync(file.FilePath);
                        DebugLog.WriteLine($"[ReplayViewModel.PlayCommand] File loaded successfully\n");
                        // 设置总帧数用于进度计算
                        TotalFrames = _replayService.GetFrameCount();

                        // 将回放文件路径告知 TraceViewModel（P1 MmfStore 建立回放索引）
                        await _traceViewModel.OpenReplayLogAsync(file.FilePath, null, System.Threading.CancellationToken.None);
                        DebugLog.WriteLine($"[ReplayViewModel.PlayCommand] TraceViewModel replay log opened: {file.FilePath}\n");

                        // 快速读取首尾时间戳（仅读取文件头尾几行，毫秒级完成）
                        try
                        {
                            var parser2 = new serial_scope_wpf.Services.SerialLogParser();
                            var (firstTs, lastTs) = parser2.GetFirstLastTimestamp(file.FilePath);
                            if (firstTs.HasValue && lastTs.HasValue)
                            {
                                _fileStartTimestamp = firstTs.Value;
                                _fileTotalDuration = lastTs.Value - firstTs.Value;
                                TotalTime = _fileTotalDuration.ToString(@"hh\:mm\:ss\.fff");
                            }
                            else
                            {
                                _fileStartTimestamp = null;
                                _fileTotalDuration = TimeSpan.Zero;
                            }

                            // 检测日志类型（单串口/双串口），自动切换 Trace 方向列标题
                            var logType = parser2.DetectLogType(file.FilePath);
                            _traceViewModel.DirectionColumnHeader = logType == Services.SerialLogParser.LogType.DualMonitor ? "通道" : "方向";
                            DebugLog.WriteLine($"[ReplayViewModel] Detected log type: {logType}");
                        }
                        catch (Exception ex)
                        {
                            DebugLog.WriteLine($"[ReplayViewModel] Failed to read timestamps: {ex.Message}");
                            _fileStartTimestamp = null;
                            _fileTotalDuration = TimeSpan.Zero;
                        }
                        DebugLog.WriteLine($"[ReplayViewModel.PlayCommand] TotalFrames: {TotalFrames}, SpeedMultiplier: {SpeedMultiplier}\n");

                        _replayService.SetSpeed(SpeedMultiplier);
                        _replayService.SetStepMilliseconds(_stepMilliseconds);
                        _replayService.Start();
                        IsPlaying = true; IsPaused = false;

                        // 更新文件状态为播放中
                        _currentPlayingFile = file;
                        file.SendStatus = "播放中";

                        DebugLog.WriteLine($"[ReplayViewModel.PlayCommand] Playback started successfully\n");
                    }
                    catch (Exception ex)
                    {
                        // 记录错误但不崩溃程序
                        DebugLog.WriteLine($"[ReplayViewModel.PlayCommand] Failed to start replay: {ex.Message}\n{ex.StackTrace}\n");
                    }
                }
                else
                {
                    DebugLog.WriteLine($"[ReplayViewModel.PlayCommand] File status '{file.SendStatus}' is not '就绪' or '完成', cannot start replay\n");
                }
            }
            else
            {
                DebugLog.WriteLine($"[ReplayViewModel.PlayCommand] No replay service or no files available. Service: {_replayService != null}, Files: {ReplayFiles.Count}\n");
            }
        }

        private void StopPlayback()
        {
            // 第一步：立即设置停止标志，阻止所有后续帧处理
            _forceStopRequested = true;
            _isStopping = true;

            // 第二步：立即停止 UI 定时器，释放 UI 线程调度压力
            _uiDrainTimer.Stop();

            // 第三步：停止后端回放引擎（取消 PlaybackLoop 后台线程）
            _replayService?.Stop();

            // 第四步：清空待处理帧队列，释放内存
            ClearPendingFrames();
            _drainScheduled = 0;

            // 第五步：重置所有状态
            IsPlaying = false; IsPaused = false; Progress = 0;
            CurrentTime = "00:00:00";
            _traceEntryCount = 0;
            _startTime = null;
            _hasSetBaseTime = false;
            _cachedSignalLookup = null;
            TotalFrames = 0;
            _uiFrameCounter = 0;
            _lastUiFrameStride = 1;
            _forceStopRequested = false;
            // 更新文件状态为完成
            if (_currentPlayingFile != null)
            {
                _currentPlayingFile.SendStatus = "完成";
                _currentPlayingFile = null;
            }
            // 恢复 Trace 方向列标题为当前模式对应的值
            _traceViewModel.DirectionColumnHeader =
                _traceViewModel.MainViewModel?.DirectionColumnHeader ?? "方向";
            _isStopping = false;

            // 第六步：延迟触发 GC 回收高速回放期间产生的大量临时对象
            // 使用 BeginInvoke 在 UI 空闲时执行，避免阻塞停止操作
            App.Current.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                GC.Collect(2, GCCollectionMode.Optimized, blocking: false);
            }));
        }

        private void ApplySpeedOption(ReplaySpeedOption? option)
        {
            if (option == null)
            {
                return;
            }

            // 合并设置速度倍率与回放步长
            SpeedMultiplier = option.SpeedMultiplier;
            _stepMilliseconds = option.StepMilliseconds;
            if (_replayService != null)
            {
                // 避免在 UI 线程执行同步日志写入导致下拉卡顿
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    _replayService.SetSpeed(option.SpeedMultiplier);
                    _replayService.SetStepMilliseconds(option.StepMilliseconds);
                });
            }
        }

        private void ApplyFixedUiFpsSettings()
        {
            // 固定帧率参数修正
            if (_fixedUiFps < 30)
            {
                _fixedUiFps = 30;
            }
            else if (_fixedUiFps > 120)
            {
                _fixedUiFps = 120;
            }

            _fixedUiFrameInterval = TimeSpan.FromMilliseconds(1000.0 / _fixedUiFps);

            // 刷新调速 + 回放同步（以 60fps 为 1x 基准)
            // 仅在启用固定UI帧率时，将 UI 帧率映射为回放速度；
            // 当回放处于“不丢帧模式”或用户已通过配置/档位设置速度（如批量800x）时，
            // 不应被此方法覆盖。
            if (FixedUiFpsEnabled)
            {
                double newSpeed = Math.Round(_fixedUiFps / 60.0, 2);
                if (newSpeed <= 0)
                {
                    newSpeed = 1.0;
                }

                SpeedMultiplier = newSpeed;
                _replayService?.SetSpeed(newSpeed);
            }

            if (_uiDrainTimer == null)
            {
                return;
            }

            if (FixedUiFpsEnabled)
            {
                _uiDrainInterval = _fixedUiFrameInterval;
                _uiDrainTimer.Interval = _uiDrainInterval;
                if (IsPlaying && !_uiDrainTimer.IsEnabled)
                {
                    _uiDrainTimer.Start();
                }
            }
        }

        /// <summary>回放速度档位模型</summary>
        public sealed class ReplaySpeedOption
        {
            public ReplaySpeedOption(string displayText, double speedMultiplier, int stepMilliseconds)
            {
                DisplayText = displayText;
                SpeedMultiplier = speedMultiplier;
                StepMilliseconds = stepMilliseconds;
            }

            /// <summary>下拉显示文本</summary>
            public string DisplayText { get; set; }

            /// <summary>速度倍率</summary>
            public double SpeedMultiplier { get; set; }

            /// <summary>步长（毫秒）</summary>
            public int StepMilliseconds { get; set; }
        }

        private void OnFrameReady(serial_scope_wpf.Services.SerialFrame frame)
        {
            if (_isStopping || !IsPlaying)
            {
                return;
            }

            // 只有在回放模式下才处理回放数据
            if (!IsPlaybackMode)
            {
                return;
            }

            // 高速回放时跳过 TraceEntryViewModel 创建（由 DrainPendingFrames 批量处理）
            // 直接入队 SerialFrame，减少热路径对象分配
            _pendingFrames.Enqueue(frame);
            Interlocked.Increment(ref _uiPendingCount);
            ScheduleUiDrain();
        }

        private void ScheduleUiDrain()
        {
            if (_isStopping || !IsPlaying)
            {
                return;
            }

            long pendingCount = Interlocked.Read(ref _uiPendingCount);
            if (FixedUiFpsEnabled)
            {
                _lastDrainScheduleTicks = DateTime.UtcNow.Ticks;
                if (!_uiDrainTimer.IsEnabled)
                {
                    _uiDrainTimer.Start();
                }
                return;
            }
            if (SpeedMultiplier <= 1.5 && pendingCount <= 10)
            {
                _lastDrainScheduleTicks = DateTime.UtcNow.Ticks;
                if (_uiDrainTimer.IsEnabled)
                {
                    _uiDrainTimer.Stop();
                }
                _uiDrainTimer.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(DrainPendingFrames));
                return;
            }

            if (SpeedMultiplier <= 4 && pendingCount <= 50)
            {
                _lastDrainScheduleTicks = DateTime.UtcNow.Ticks;
                _uiDrainTimer.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(DrainPendingFrames));
                return;
            }

            if (!_uiDrainTimer.IsEnabled)
            {
                _lastDrainScheduleTicks = DateTime.UtcNow.Ticks;
                _uiDrainTimer.Start();
            }
        }

        private void DrainPendingFrames()
        {
            if (Interlocked.CompareExchange(ref _drainScheduled, 1, 0) != 0)
            {
                return;
            }

            if (_forceStopRequested)
            {
                ClearPendingFrames();
                _drainScheduled = 0;
                _uiDrainTimer.Stop();
                return;
            }

            if (_isStopping || !IsPlaying)
            {
                ClearPendingFrames();
                _drainScheduled = 0;
                if (_uiDrainTimer.IsEnabled)
                {
                    _uiDrainTimer.Stop();
                }
                return;
            }

            int processed = 0;
            long startTicks = DateTime.UtcNow.Ticks;
            double latencyMs = (startTicks - _lastDrainScheduleTicks) / (double)TimeSpan.TicksPerMillisecond;
            var workWatch = Stopwatch.StartNew();
            long pendingCount = Interlocked.Read(ref _uiPendingCount);
            UpdateUiDrainParameters(pendingCount);
            int stride = _forceNoDrop ? 1 : GetUiFrameStride(pendingCount);

            if (!_forceNoDrop && pendingCount > UiDropThreshold)
            {
                long dropTarget = pendingCount - UiDropKeep;
                long dropped = 0;
                while (dropped < dropTarget && _pendingFrames.TryDequeue(out _))
                {
                    dropped++;
                }

                if (dropped > 0)
                {
                    Interlocked.Add(ref _uiPendingCount, -dropped);
                }
            }

            try
            {
                // 复用批处理列表，避免每次 DrainPendingFrames 分配 LOH 大数组
                if (_reusableBatchList == null || _reusableBatchList.Capacity < _maxUiFramesPerBatch)
                {
                    _reusableBatchList = new List<serial_scope_wpf.Services.SerialFrame>(_maxUiFramesPerBatch);
                }
                else
                {
                    _reusableBatchList.Clear();
                }
                var batchFrames = _reusableBatchList;
                while (processed < _maxUiFramesPerBatch && _pendingFrames.TryDequeue(out var frame))
                {
                    // 高速回放停止时立即中断消费，释放 UI 线程
                    if (_forceStopRequested || _isStopping)
                    {
                        ClearPendingFrames();
                        break;
                    }

                    _uiFrameCounter++;
                    bool shouldProcess = stride <= 1 || (_uiFrameCounter % stride == 0);
                    if (shouldProcess)
                    {
                        batchFrames.Add(frame);
                    }
                    processed++;
                    Interlocked.Decrement(ref _uiPendingCount);

                    if (workWatch.ElapsedMilliseconds >= _uiDrainBudgetMs)
                    {
                        break;
                    }
                }

                if (batchFrames.Count > 0)
                {
                    ProcessFramesOnUi(batchFrames, stride > 1);
                }
            }
            finally
            {
                workWatch.Stop();
                _drainScheduled = 0;

                if (processed > 0)
                {
                    long workMs = (long)Math.Round(workWatch.Elapsed.TotalMilliseconds);
                    double perFrameWork = workMs / Math.Max(1.0, processed);
                    Interlocked.Add(ref _uiLatencySumMs, (long)Math.Round(latencyMs * processed));
                    Interlocked.Add(ref _uiLatencySamples, processed);
                    Interlocked.Add(ref _uiWorkSumMs, (long)Math.Round(perFrameWork * processed));
                    Interlocked.Add(ref _uiWorkSamples, processed);
                    UpdateMaxUiWork((long)Math.Round(perFrameWork));

                    if (stride != _lastUiFrameStride)
                    {
                        _lastUiFrameStride = stride;
                    }
                }
            }

            if (!_pendingFrames.IsEmpty && !_isStopping && !_forceStopRequested && IsPlaying)
            {
                ScheduleUiDrain();
            }
            else if (_uiDrainTimer.IsEnabled)
            {
                _uiDrainTimer.Stop();
            }

            _drainScheduled = 0;
        }

        private void UpdateUiDrainParameters(long pendingCount)
        {
            TimeSpan newInterval;
            int newBudget;
            bool disableSampling = SpeedMultiplier <= 4;

            if (_forceNoDrop)
            {
                newInterval = TimeSpan.FromMilliseconds(4);
                newBudget = 20;
                _uiDrainBudgetMs = newBudget;
                _lastUiFrameStride = 1;
                if (newInterval != _uiDrainInterval)
                {
                    _uiDrainInterval = newInterval;
                    _uiDrainTimer.Interval = _uiDrainInterval;
                }
                return;
            }

            if (FixedUiFpsEnabled)
            {
                // 固定帧率模式下仅调整预算，不改变节拍
                if (pendingCount >= 400)
                {
                    newBudget = 14;
                }
                else if (pendingCount >= 200)
                {
                    newBudget = 12;
                }
                else
                {
                    newBudget = 10;
                }

                _uiDrainBudgetMs = newBudget;
                if (_uiDrainInterval != _fixedUiFrameInterval)
                {
                    _uiDrainInterval = _fixedUiFrameInterval;
                    _uiDrainTimer.Interval = _uiDrainInterval;
                }
                return;
            }

            if (pendingCount >= 800)
            {
                newInterval = TimeSpan.FromMilliseconds(8);
                newBudget = 14;
            }
            else if (pendingCount >= 400)
            {
                newInterval = TimeSpan.FromMilliseconds(12);
                newBudget = 12;
            }
            else if (pendingCount >= 200)
            {
                newInterval = TimeSpan.FromMilliseconds(16);
                newBudget = 10;
            }
            else
            {
                if (SpeedMultiplier <= 1.5)
                {
                    newInterval = TimeSpan.FromMilliseconds(8);
                    newBudget = 12;
                }
                else
                {
                    newInterval = SpeedMultiplier <= 4 ? TimeSpan.FromMilliseconds(16) : TimeSpan.FromMilliseconds(33);
                    newBudget = SpeedMultiplier <= 4 ? 10 : 8;
                }
            }

            _uiDrainBudgetMs = newBudget;

            if (disableSampling)
            {
                _lastUiFrameStride = 1;
            }

            if (newInterval != _uiDrainInterval)
            {
                _uiDrainInterval = newInterval;
                _uiDrainTimer.Interval = _uiDrainInterval;
            }
        }

        private void ClearPendingFrames()
        {
            long dropped = 0;
            while (_pendingFrames.TryDequeue(out _))
            {
                dropped++;
            }

            if (dropped > 0)
            {
                Interlocked.Add(ref _uiPendingCount, -dropped);
            }
        }

        private void ProcessFramesOnUi(List<serial_scope_wpf.Services.SerialFrame> frames, bool isSampled)
        {
            try
            {
                // 停止请求时立即返回，不再处理剩余帧
                if (_forceStopRequested || _isStopping) return;

                var traceViewModel = _traceViewModel;
                if (traceViewModel == null || frames == null || frames.Count == 0)
                {
                    return;
                }

                if (traceViewModel.MainViewModel?.IsPausedAll == true)
                {
                    return;
                }

                if (!_hasSetBaseTime)
                {
                    traceViewModel.UpdateBaseTime(frames[0].Timestamp);
                    _hasSetBaseTime = true;
                    _startTime = frames[0].Timestamp;
                }

                // 零分配路径：直接从 SerialFrame 写入临时文件，跳过 TraceEntry + TraceEntryViewModel 分配
                // 500K 帧可减少约 200-300MB GC 压力
                int written = traceViewModel.AddFramesDirect(
                    frames,
                    _startTime!.Value,
                    () => _forceStopRequested || _isStopping);
                _traceEntryCount += written;

                // 停止时跳过进度和 Plot 更新
                if (_forceStopRequested || _isStopping) return;

                var lastFrame = frames[^1];

                if (_startTime.HasValue)
                {
                    var currentTime = lastFrame.Timestamp - _startTime.Value;
                    CurrentTime = currentTime.ToString(@"hh\:mm\:ss\.fff");
                    // 使用时间比例计算进度（首尾时间戳差值），避免全量预解析的开销
                    if (_fileStartTimestamp.HasValue && _fileTotalDuration.TotalMilliseconds > 0)
                    {
                        var absoluteElapsed = lastFrame.Timestamp - _fileStartTimestamp.Value;
                        double pct = (absoluteElapsed.TotalMilliseconds / _fileTotalDuration.TotalMilliseconds) * 100.0;
                        pct = Math.Max(0, Math.Min(100, pct));

                        // 如果已经接近或达到文件总时长，则强制进度为100%
                        if (currentTime.TotalMilliseconds >= _fileTotalDuration.TotalMilliseconds - 1)
                        {
                            pct = 100.0;
                        }

                        if (IsPlaying)
                        {
                            Progress = pct;
                        }
                    }
                    else
                    {
                        // 回退到基于帧计数的进度（最保守）
                        if (TotalFrames > 0 && IsPlaying)
                        {
                            Progress = Math.Min((_traceEntryCount / (double)TotalFrames) * 100, 100);
                        }
                    }
                }

                if (_plotViewModel != null && _plotViewModel.Signals != null)
                {
                    if (!_plotViewModel.AbsoluteTimeBase.HasValue)
                    {
                        _plotViewModel.AbsoluteTimeBase = frames[0].Timestamp;
                    }

                    var baseTime = _plotViewModel.AbsoluteTimeBase ?? frames[0].Timestamp;
                    // 缓存信号字典，回放期间信号列表不变，避免每批重建
                    _cachedSignalLookup ??= BuildSignalLookup(_plotViewModel.Signals);

                    foreach (var frame in frames)
                    {
                        UpdatePlotForFrame(frame, baseTime, _cachedSignalLookup, isSampled);
                    }
                }

            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"[ReplayViewModel.ProcessFramesOnUi] UI update error: {ex}");
            }
        }

        /// <summary>
        /// 构建信号名称到ViewModel的快速索引，减少逐帧遍历开销
        /// </summary>
        private Dictionary<string, SignalItemViewModel> BuildSignalLookup(ObservableCollection<SignalItemViewModel> signals)
        {
            var lookup = new Dictionary<string, SignalItemViewModel>(StringComparer.Ordinal);
            foreach (var signal in signals)
            {
                if (string.IsNullOrWhiteSpace(signal.Name))
                {
                    continue;
                }

                if (!lookup.ContainsKey(signal.Name))
                {
                    lookup[signal.Name] = signal;
                }
            }

            return lookup;
        }

        /// <summary>
        /// 高性能 byte[] → "XX XX XX" hex 字符串，避免 BitConverter.ToString + Replace 双次分配
        /// </summary>
        private static string FormatHexData(byte[] data)
        {
            if (data == null || data.Length == 0) return string.Empty;
            return string.Create(data.Length * 3 - 1, data, (chars, bytes) =>
            {
                const string HexChars = "0123456789ABCDEF";
                int pos = 0;
                for (int i = 0; i < bytes.Length; i++)
                {
                    if (i > 0) chars[pos++] = ' ';
                    chars[pos++] = HexChars[bytes[i] >> 4];
                    chars[pos++] = HexChars[bytes[i] & 0xF];
                }
            });
        }

        /// <summary>
        /// 回放逐帧更新Plot：先推进CurrentTime，再按帧解码信号写入
        /// </summary>
        private void UpdatePlotForFrame(serial_scope_wpf.Services.SerialFrame frame,
            DateTime baseTime,
            Dictionary<string, SignalItemViewModel> signalLookup,
            bool isSampled)
        {
            if (_plotViewModel == null)
            {
                return;
            }

            double seconds = (frame.Timestamp - baseTime).TotalSeconds;
            _plotViewModel.CurrentTime = seconds;

            // AT 模式帧：按命令名称查找映射，按参数索引解码
            if (frame.IsAtFrame)
            {
                if (string.IsNullOrEmpty(frame.CmdName) || frame.AtParams == null) return;

                var fields = _mappingService.GetFieldsForCmdName(frame.CmdName);
                foreach (var f in fields)
                {
                    var decoded = serial_scope_wpf.Services.SignalMappingService.DecodeAtField(frame.AtParams, f);
                    if (decoded == null) continue;

                    if (signalLookup.TryGetValue(f.Signal, out var signalVm))
                    {
                        signalVm.Value = decoded;
                        if (!string.IsNullOrEmpty(f.Unit))
                        {
                            signalVm.Unit = f.Unit;
                        }
                        if (!isSampled)
                        {
                            signalVm.ConfirmValue();
                        }
                    }
                }
                return;
            }

            // Hex 模式帧：按命令码查找映射，按字节偏移解码（原有逻辑）
            if (frame.Data == null)
            {
                return;
            }

            var hexFields = _mappingService.GetFieldsForCmd(frame.Cmd);
            foreach (var f in hexFields)
            {
                var decoded = serial_scope_wpf.Services.SignalMappingService.DecodeField(frame.Data, f);
                if (decoded == null)
                {
                    continue;
                }

                if (signalLookup.TryGetValue(f.Signal, out var signalVm))
                {
                    signalVm.Value = decoded;
                    if (!string.IsNullOrEmpty(f.Unit))
                    {
                        signalVm.Unit = f.Unit;
                    }

                    if (!isSampled)
                    {
                        signalVm.ConfirmValue();
                    }
                }
            }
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
                // 恢复 Trace 方向列标题为当前模式对应的值
                _traceViewModel.DirectionColumnHeader =
                    _traceViewModel.MainViewModel?.DirectionColumnHeader ?? "方向";
                DebugLog.WriteLine($"[ReplayViewModel] Playback stopped, total frames: {_traceEntryCount}\n");
            }));
        }


        private int GetUiFrameStride(long pendingCount)
        {
            if (SpeedMultiplier <= 4)
            {
                return 1;
            }

            if (pendingCount >= UiStrideThreshold3)
            {
                return 10;
            }

            if (pendingCount >= UiStrideThreshold2)
            {
                return 5;
            }

            if (pendingCount >= UiStrideThreshold1)
            {
                return 2;
            }

            return 1;
        }

        private void UpdateMaxUiWork(long workMs)
        {
            long initialValue;
            do
            {
                initialValue = Interlocked.Read(ref _uiWorkMaxMs);
                if (workMs <= initialValue)
                {
                    return;
                }
            } while (Interlocked.CompareExchange(ref _uiWorkMaxMs, workMs, initialValue) != initialValue);
        }

        private void ApplyReplaySettings()
        {
            try
            {
                var baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
                var settings = Infrastructure.Config.SettingsLoader.Load(baseDirectory);
                int thresholdMs = settings.Replay.GapFastForwardThresholdMs;
                if (thresholdMs < 0)
                {
                    thresholdMs = 0;
                }
                _replayService.SetGapFastForwardThresholdMs(thresholdMs);

                // 批量回放参数（默认尽快回放完成）
                int batchSize = settings.Replay.DefaultUiBatchSize;
                if (batchSize < 1000)
                {
                    batchSize = 1000;
                }
                _maxUiFramesPerBatch = batchSize;

                int budgetMs = settings.Replay.DefaultUiDrainBudgetMs;
                if (budgetMs < 4) budgetMs = 4;
                if (budgetMs > 60) budgetMs = 60;
                _uiDrainBudgetMs = budgetMs;

                int intervalMs = settings.Replay.DefaultUiDrainIntervalMs;
                if (intervalMs < 1) intervalMs = 1;
                if (intervalMs > 100) intervalMs = 100;
                _uiDrainInterval = TimeSpan.FromMilliseconds(intervalMs);
                if (_uiDrainTimer != null)
                {
                    _uiDrainTimer.Interval = _uiDrainInterval;
                }

                // 默认速度倍率（优先读取 DefaultSpeed，例如 "200x"）
                double speedMultiplier = settings.Replay.DefaultSpeedMultiplier;
                if (!TryParseSpeed(settings.Replay.DefaultSpeed, out var parsedSpeed))
                {
                    parsedSpeed = speedMultiplier;
                }
                if (parsedSpeed <= 0)
                {
                    parsedSpeed = 1.0;
                }

                int stepMs = settings.Replay.DefaultStepMilliseconds;
                if (stepMs < 0)
                {
                    stepMs = 0;
                }

                // 第一层保护：配置生效前，统一重建速度档位来源（避免旧路径覆盖导致丢档）
                EnsureSpeedOptionsInitialized();

                // 第二层保护：确保默认档位存在，并选中默认批量档
                if (SpeedOptions != null)
                {
                    var option = SpeedOptions.FirstOrDefault(o => Math.Abs(o.SpeedMultiplier - parsedSpeed) < 0.01 && o.StepMilliseconds == stepMs);
                    if (option == null)
                    {
                        string label = parsedSpeed >= 50 ? $"批量 {parsedSpeed:0.#}x" : $"{parsedSpeed:0.#}x";
                        option = new ReplaySpeedOption(label, parsedSpeed, stepMs);
                        SpeedOptions.Add(option);
                        DebugLog.WriteLine($"[ReplaySpeed] Default speed option missing, auto-added: {label}, step={stepMs}ms");
                    }

                    // 按倍率排序，保证下拉项稳定
                    SortSpeedOptionsByMultiplier();

                    SelectedSpeedOption = option;
                }

                _replayService.SetSpeed(parsedSpeed);
                _replayService.SetStepMilliseconds(stepMs);
            }
            catch
            {
                // 配置加载失败时，确保有默认选中项（1x）
                if (SpeedOptions != null && SelectedSpeedOption == null)
                {
                    SelectedSpeedOption = SpeedOptions.Count > 1 ? SpeedOptions[1] : SpeedOptions.FirstOrDefault();
                }
            }
        }

        /// <summary>
        /// 统一构建默认速度档位列表（单文件/批量共用）
        /// </summary>
        private static ObservableCollection<ReplaySpeedOption> BuildDefaultSpeedOptions()
        {
            return new ObservableCollection<ReplaySpeedOption>
            {
                new ReplaySpeedOption("0.5x", 0.5, 0),
                new ReplaySpeedOption("1x", 1, 0),
                new ReplaySpeedOption("2x", 2, 0),
                new ReplaySpeedOption("4x", 4, 0),
                new ReplaySpeedOption("8x", 8, 100),
                new ReplaySpeedOption("16x", 16, 200),
                new ReplaySpeedOption("批量 32x", 32, 200),
                new ReplaySpeedOption("批量 64x", 64, 200),
                new ReplaySpeedOption("批量 100x", 100, 200),
                new ReplaySpeedOption("批量 200x", 200, 200),
                new ReplaySpeedOption("批量 400x", 400, 200),
                new ReplaySpeedOption("批量 800x", 800, 200),
                new ReplaySpeedOption("批量 1600x", 1600, 200)
            };
        }

        /// <summary>
        /// 确保速度档位初始化为统一来源（防止运行时被清空/替换后丢失）
        /// </summary>
        private void EnsureSpeedOptionsInitialized()
        {
            if (SpeedOptions.Count > 0)
            {
                return;
            }

            foreach (var option in BuildDefaultSpeedOptions())
            {
                SpeedOptions.Add(option);
            }

            DebugLog.WriteLine("[ReplaySpeed] Speed options were empty, rebuilt from defaults.");
        }

        /// <summary>
        /// 按速度倍率排序速度档位，确保UI显示顺序一致
        /// </summary>
        private void SortSpeedOptionsByMultiplier()
        {
            if (SpeedOptions.Count <= 1)
            {
                return;
            }

            var selected = SelectedSpeedOption;
            var ordered = SpeedOptions.OrderBy(o => o.SpeedMultiplier).ThenBy(o => o.StepMilliseconds).ToList();

            if (!SpeedOptions.SequenceEqual(ordered))
            {
                SpeedOptions.Clear();
                foreach (var item in ordered)
                {
                    SpeedOptions.Add(item);
                }
            }

            if (selected != null)
            {
                SelectedSpeedOption = SpeedOptions.FirstOrDefault(o =>
                    Math.Abs(o.SpeedMultiplier - selected.SpeedMultiplier) < 0.01 &&
                    o.StepMilliseconds == selected.StepMilliseconds) ?? selected;
            }
        }

        /// <summary>
        /// 解析回放速度字符串，例如 "200x" / "16" / "16x "
        /// </summary>
        private bool TryParseSpeed(string? speedText, out double speed)
        {
            speed = 0;
            if (string.IsNullOrWhiteSpace(speedText))
            {
                return false;
            }

            var trimmed = speedText.Trim().ToLowerInvariant();
            if (trimmed.EndsWith("x"))
            {
                trimmed = trimmed.Substring(0, trimmed.Length - 1);
            }

            return double.TryParse(trimmed, out speed);
        }

        public void Dispose()
        {
            _uiDrainTimer?.Stop();
        }
    }
}
