using serial_scope_wpf.Helpers;
using serial_scope_wpf.Models;
using serial_scope_wpf.Services;
using serial_scope_wpf.ViewModels.Base;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// DBC 发送页面 ViewModel
    /// 管理帧列表、信号列表、发送命令
    /// </summary>
    public sealed class DbcSendViewModel : ObservableObject, IDisposable
    {
        private int _cyclicPeriodMs = 100;
        private bool _isCyclicSending;

        // 每帧独立的周期发送取消令牌（按帧实例索引，支持同ID不同帧并行）
        private readonly Dictionary<DbcSendFrameViewModel, CancellationTokenSource> _cyclicTasks = new();

        // 列表循环发送相关
        private CancellationTokenSource? _listLoopCts;
        private int _loopCount = 1;
        private bool _isListLoopSending;

        // ── 服务 ──
        private readonly ISignalEncoder _signalEncoder;
        private readonly ISerialService _serialService;
        private readonly IDbcSender _dbcSender;
        private readonly ExternalFileManager _externalFileManager;
        private readonly ISendListConfigService _sendListConfigService;
        private readonly ISignalValueProvider? _signalValueProvider;

        // 保存节流
        private CancellationTokenSource? _saveCts;

        // 发送锁，防止并发发送
        private readonly SemaphoreSlim _sendLock = new(1, 1);

        public ObservableCollection<DbcMessageViewModel> DbcMessages { get; } = new();
        public ObservableCollection<DbcSendFrameViewModel> SendFrames { get; } = new();
        public ObservableCollection<DbcSignalItemViewModel> SignalItems { get; } = new();

        /// <summary>周期发送间隔（毫秒）</summary>
        public int CyclicPeriodMs
        {
            get => _cyclicPeriodMs;
            set => SetProperty(ref _cyclicPeriodMs, value);
        }

        /// <summary>是否正在周期发送</summary>
        public bool IsCyclicSending
        {
            get => _isCyclicSending;
            set => SetProperty(ref _isCyclicSending, value);
        }

        /// <summary>循环发送次数（>=1），1表示只发送一次</summary>
        public int LoopCount
        {
            get => _loopCount;
            set => SetProperty(ref _loopCount, value);
        }

        /// <summary>列表循环是否正在发送</summary>
        public bool IsListLoopSending
        {
            get => _isListLoopSending;
            private set => SetProperty(ref _isListLoopSending, value);
        }

        // ── 命令 ──
        public RelayCommand SendOnceCommand { get; }
        public RelayCommand StartCyclicCommand { get; }
        public RelayCommand StopCyclicCommand { get; }
        public RelayCommand ToggleListLoopCommand { get; }
        public RelayCommand AddSendFrameCommand { get; }
        public RelayCommand RemoveSelectedFrameCommand { get; }
        public RelayCommand ClearAllFramesCommand { get; }
        public RelayCommand MoveUpCommand { get; }
        public RelayCommand MoveDownCommand { get; }
        public AsyncRelayCommand SendSingleFrameCommand { get; }

        public DbcSendViewModel(ISerialService serialService, IDbcSender dbcSender, ExternalFileManager externalFileManager, ISendListConfigService sendListConfigService, ISignalValueProvider? signalValueProvider = null)
        {
            _signalEncoder = new SignalEncoder();
            _serialService = serialService ?? throw new ArgumentNullException(nameof(serialService));
            _dbcSender = dbcSender ?? throw new ArgumentNullException(nameof(dbcSender));
            _externalFileManager = externalFileManager ?? throw new ArgumentNullException(nameof(externalFileManager));
            _sendListConfigService = sendListConfigService ?? throw new ArgumentNullException(nameof(sendListConfigService));
            _signalValueProvider = signalValueProvider;

            SendOnceCommand = new RelayCommand(_ => SendOnce());
            StartCyclicCommand = new RelayCommand(_ => StartCyclic());
            StopCyclicCommand = new RelayCommand(_ => StopCyclic());
            ToggleListLoopCommand = new RelayCommand(_ => ToggleListLoop());
            AddSendFrameCommand = new RelayCommand(AddSendFrame);
            RemoveSelectedFrameCommand = new RelayCommand(_ => RemoveSelectedFrame());
            ClearAllFramesCommand = new RelayCommand(_ => ClearAllFrames());
            MoveUpCommand = new RelayCommand(_ => MoveUp());
            MoveDownCommand = new RelayCommand(_ => MoveDown());
            SendSingleFrameCommand = new AsyncRelayCommand(async param => await SendSingleFrameAsync(param as DbcSendFrameViewModel));

            // 监听发送列表变化
            SendFrames.CollectionChanged += OnSendFramesCollectionChanged;

            // 下拉选择模式实时刷新定时器（500ms 间隔，刷新使用下拉模式的信号项）
            _dropdownRefreshTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };
            _dropdownRefreshTimer.Tick += OnDropdownRefreshTimerTick;
            _dropdownRefreshTimer.Start();

            // 加载DBC消息数据
            LoadDbcMessages();

            // 异步加载已保存的发送列表
            _ = Task.Run(async () => await LoadSavedSendFramesAsync());
        }

        /// <summary>合并发送/停止为一个切换命令</summary>
        private void ToggleListLoop()
        {
            if (IsListLoopSending)
            {
                StopListLoop();
                return;
            }

            _ = SendListLoopAsync();
        }

        private async Task LoadSavedSendFramesAsync()
        {
            try
            {
                var configs = await _sendListConfigService.LoadDbcSendFramesAsync().ConfigureAwait(false);
                if (configs.Count == 0)
                {
                    return;
                }

                DebugLog.WriteLine($"DbcSendViewModel: Loading {configs.Count} saved send frames");
                await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    SendFrames.Clear();
                    foreach (var cfg in configs)
                    {
                        var frameVm = CreateSendFrameFromConfig(cfg);
                        SendFrames.Add(frameVm);
                    }
                });
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"DbcSendViewModel.LoadSavedSendFramesAsync failed | {ex}");
            }
        }

        private static DbcSendFrameViewModel CreateSendFrameFromConfig(DbcSendFrameConfig cfg)
        {
            var model = new DbcSendFrame
            {
                IsSelected = cfg.IsSelected,
                MessageName = cfg.MessageName ?? string.Empty,
                IdHex = cfg.IdHex ?? string.Empty,
                PeriodMs = cfg.PeriodMs.ToString(),
                Dlc = cfg.Dlc.ToString(),
                Status = "已加载",
                SentCount = "0"
            };

            if (cfg.Dlc > 0)
            {
                model.SetDlcLength(cfg.Dlc);
            }

            model.Bytes = NormalizeBytes(cfg.Bytes, cfg.Dlc);
            return new DbcSendFrameViewModel(model);
        }

        private static string[] NormalizeBytes(string[]? bytes, int dlc)
        {
            var length = dlc > 0 ? dlc : (bytes?.Length ?? 0);
            if (length <= 0)
            {
                return Array.Empty<string>();
            }

            var result = new string[length];
            for (int i = 0; i < length; i++)
            {
                if (bytes != null && i < bytes.Length && !string.IsNullOrWhiteSpace(bytes[i]))
                {
                    result[i] = bytes[i];
                }
                else
                {
                    result[i] = "00";
                }
            }
            return result;
        }

        private void OnSendFramesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null)
            {
                foreach (DbcSendFrameViewModel frame in e.NewItems)
                {
                    AttachSendFrameHandlers(frame);
                }
            }

            if (e.OldItems != null)
            {
                foreach (DbcSendFrameViewModel frame in e.OldItems)
                {
                    DetachSendFrameHandlers(frame);
                }
            }

            ScheduleSaveSendFrames();
        }

        private void AttachSendFrameHandlers(DbcSendFrameViewModel frame)
        {
            frame.PropertyChanged += OnSendFramePropertyChanged;
            frame.BytesChanged += OnSendFrameBytesChanged;
        }

        private void DetachSendFrameHandlers(DbcSendFrameViewModel frame)
        {
            frame.PropertyChanged -= OnSendFramePropertyChanged;
            frame.BytesChanged -= OnSendFrameBytesChanged;
        }

        private void OnSendFrameBytesChanged(object? sender, EventArgs e)
        {
            ScheduleSaveSendFrames();
        }

        private void OnSendFramePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(e.PropertyName))
            {
                return;
            }

            if (e.PropertyName == nameof(DbcSendFrameViewModel.Status) || e.PropertyName == nameof(DbcSendFrameViewModel.SentCount))
            {
                return;
            }

            if (e.PropertyName.StartsWith("B", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            ScheduleSaveSendFrames();
        }

        private void ScheduleSaveSendFrames()
        {
            _saveCts?.Cancel();
            var cts = new CancellationTokenSource();
            _saveCts = cts;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(300, cts.Token).ConfigureAwait(false);
                    if (!cts.IsCancellationRequested)
                    {
                        await SaveSendFramesAsync().ConfigureAwait(false);
                    }
                }
                catch (TaskCanceledException)
                {
                    // ignore
                }
            });
        }

        private async Task SaveSendFramesAsync()
        {
            try
            {
                var configs = SendFrames.Select(frame =>
                {
                    int dlc = TryParseInt(frame.Dlc);
                    return new DbcSendFrameConfig
                    {
                        IsSelected = frame.IsSelected,
                        MessageName = frame.MessageName ?? string.Empty,
                        IdHex = frame.IdHex ?? string.Empty,
                        PeriodMs = TryParseInt(frame.PeriodMs),
                        Dlc = dlc,
                        Bytes = NormalizeBytes(frame.Bytes, dlc)
                    };
                }).ToList();

                await _sendListConfigService.SaveDbcSendFramesAsync(configs).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"DbcSendViewModel.SaveSendFramesAsync failed | {ex}");
            }
        }

        private static int TryParseInt(string? value)
        {
            return int.TryParse(value, out var result) ? result : 0;
        }

        // 当前订阅的发送帧（用于管理事件订阅）
        private DbcSendFrameViewModel? _subscribedSendFrame;
        // 缓存：按帧实例 -> (按信号名 -> 信号缓存数据)（支持同名帧多实例独立记忆）
        private readonly Dictionary<DbcSendFrameViewModel, Dictionary<string, SignalCacheEntry>> _signalCache = new();
        // 信号事件处理器列表（用于退订 ActualValueChanged lambda）
        private readonly List<(DbcSignalItemViewModel item, EventHandler<string> handler)> _signalEventHandlers = new();

        /// <summary>信号缓存条目（保存切换帧前的编辑状态）</summary>
        private sealed record SignalCacheEntry(string RawHex, string ActualValue, bool UseDropdown, string SelectedSignalSource);

        // 下拉选择模式的实时刷新定时器（500ms 间隔）
        private System.Windows.Threading.DispatcherTimer? _dropdownRefreshTimer;

        /// <summary>
        /// 重新加载DBC消息数据
        /// </summary>
        public void ReloadDbcMessages()
        {
            DebugLog.WriteLine("重新加载DBC消息数据...");
            LoadDbcMessages();
            DebugLog.WriteLine("DBC消息数据重新加载完成");
        }

        /// <summary>
        /// 从加载的DBC文件中加载消息列表
        /// </summary>
        private void LoadDbcMessages()
        {
            try
            {
                DebugLog.WriteLine("开始加载DBC消息数据...");
                var loadedFrames = _externalFileManager.GetLoadedFrames();

                if (loadedFrames == null)
                {
                    DebugLog.WriteLine("ExternalFileManager.GetLoadedFrames() 返回 null");
                    return;
                }

                if (loadedFrames.Count == 0)
                {
                    DebugLog.WriteLine("ExternalFileManager.GetLoadedFrames() 返回空集合");
                    return;
                }

                DebugLog.WriteLine($"找到 {loadedFrames.Count} 个DBC帧，开始转换为消息...");
                DbcMessages.Clear();

                foreach (var frameEntry in loadedFrames)
                {
                    var frameDef = frameEntry.Value;
                    DebugLog.WriteLine($"处理DBC帧: {frameDef.Name}, ID: 0x{frameDef.Id:X}, DLC: {frameDef.Dlc}");

                    var dbcMessage = new DbcMessage
                    {
                        Name = frameDef.Name,
                        IdHex = $"0x{frameDef.Id:X}",
                        Dlc = frameDef.Dlc.ToString()
                    };

                    DbcMessages.Add(new DbcMessageViewModel(dbcMessage));
                    DebugLog.WriteLine($"添加DBC消息: {dbcMessage.Name}");
                }

                DebugLog.WriteLine($"DBC消息加载完成，共加载 {DbcMessages.Count} 个消息");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"加载DBC消息时发生错误 | {ex}");
            }
        }

        /// <summary>
        /// 添加发送帧
        /// </summary>
        private void AddSendFrame(object? parameter)
        {
            if (parameter is DbcMessageViewModel dbcMessage)
            {
                CreateSendFrameFromDbcMessage(dbcMessage);
            }
        }

        /// <summary>
        /// 开始周期发送：每个选中帧按各自 PeriodMs 独立并行循环发送
        /// </summary>
        private void StartCyclic()
        {
            if (IsCyclicSending)
                return;

            // 检查是否有选中的帧
            var selectedFrames = SendFrames.Where(f => f.IsSelected).ToList();
            if (!selectedFrames.Any())
                return;

            IsCyclicSending = true;

            // 发送前先保存当前选中帧的信号状态到缓存
            SaveSignalItemsToCache(_selectedSendFrame);

            foreach (var frame in selectedFrames)
            {
                // 解析帧自身的发送间隔，默认使用全局 CyclicPeriodMs
                int periodMs = int.TryParse(frame.PeriodMs, out int p) && p > 0 ? p : CyclicPeriodMs;

                var cts = new CancellationTokenSource();
                _cyclicTasks[frame] = cts;

                // 为每个帧启动独立的周期发送任务
                _ = RunFrameCyclicAsync(frame, periodMs, cts.Token);
            }
        }

        /// <summary>
        /// 单帧独立周期发送循环：每次发送前实时获取最新信号值
        /// </summary>
        private async Task RunFrameCyclicAsync(DbcSendFrameViewModel frame, int periodMs, CancellationToken token)
        {
            frame.Status = "周期发送中";
            DebugLog.WriteLine($"[CyclicSend] Started: {frame.MessageName}, period={periodMs}ms");

            try
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        // 每次发送前实时获取信号值（支持下拉模式动态更新）
                        var frameDef = ConvertToFrameDefinition(frame);
                        var signalValues = CollectSignalValuesForFrame(frame);

                        // 回写缓存
                        UpdateCacheWithLatestValues(frame, signalValues);

                        // 发送
                        var success = await _dbcSender.SendFrameAsync(frameDef, signalValues);

                        if (success)
                        {
                            // UI 线程更新计数
                            var cnt = int.TryParse(frame.SentCount, out int c) ? c + 1 : 1;
                            frame.SentCount = cnt.ToString();
                        }

                        await Task.Delay(periodMs, token).ConfigureAwait(false);
                    }
                    catch (TaskCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        DebugLog.WriteLine($"[CyclicSend] Error on {frame.MessageName}: {ex.Message}");
                        // 发送失败，稍等后继续
                        try { await Task.Delay(500, token).ConfigureAwait(false); }
                        catch (TaskCanceledException) { break; }
                    }
                }
            }
            finally
            {
                frame.Status = "已停止";
                DebugLog.WriteLine($"[CyclicSend] Stopped: {frame.MessageName}");
            }
        }

        /// <summary>
        /// 停止周期发送：停止所有帧的独立循环任务
        /// </summary>
        private void StopCyclic()
        {
            if (!IsCyclicSending)
                return;

            IsCyclicSending = false;

            // 取消所有帧的周期发送任务
            foreach (var kvp in _cyclicTasks)
            {
                kvp.Value.Cancel();
                kvp.Value.Dispose();
            }
            _cyclicTasks.Clear();
        }

        /// <summary>
        /// 异步发送选中帧（逐帧独立获取信号值）
        /// </summary>
        private async Task SendOnceAsync()
        {
            // 获取所有选中的发送帧
            var selectedFrames = SendFrames.Where(f => f.IsSelected).ToList();

            if (!selectedFrames.Any())
            {
                return;
            }

            // 发送前先保存当前选中帧的信号状态到缓存（确保缓存是最新的）
            SaveSignalItemsToCache(_selectedSendFrame);

            foreach (var frame in selectedFrames)
            {
                try
                {
                    // 转换为FrameDefinition（从 DBC 获取完整信号定义）
                    var frameDef = ConvertToFrameDefinition(frame);

                    // 收集该帧的信号值（从缓存+信号源实时获取）
                    var signalValues = CollectSignalValuesForFrame(frame);

                    // 使用DBC发送器发送
                    var success = await _dbcSender.SendFrameAsync(frameDef, signalValues);

                    // 更新发送计数和状态
                    frame.SentCount = (int.Parse(frame.SentCount) + 1).ToString();
                    frame.Status = success ? "成功" : "失败";
                }
                catch (Exception ex)
                {
                    frame.Status = $"失败: {ex.Message}";
                }
            }
        }

        /// <summary>
        /// 发送单个帧（支持非当前选中帧，从缓存+信号源实时获取值）
        /// </summary>
        private async Task SendSingleFrameAsync(DbcSendFrameViewModel? frame)
        {
            if (frame == null) return;

            try
            {
                // 转换为FrameDefinition（从 DBC 数据库获取完整信号定义）
                var frameDef = ConvertToFrameDefinition(frame);

                // 收集信号值（针对该帧，从缓存+信号源实时获取）
                var signalValues = CollectSignalValuesForFrame(frame);

                // 发送后将实时获取的信号值回写到缓存（保持缓存与实际发送值一致）
                UpdateCacheWithLatestValues(frame, signalValues);

                // 使用DBC发送器发送
                var success = await _dbcSender.SendFrameAsync(frameDef, signalValues);

                // 更新发送计数和状态
                frame.SentCount = (int.Parse(frame.SentCount) + 1).ToString();
                frame.Status = success ? "成功" : "失败";

                // 如果发送的是当前选中帧，同步更新 UI 上的 SignalItems
                if (frame == _selectedSendFrame)
                {
                    foreach (var item in SignalItems)
                    {
                        if (signalValues.TryGetValue(item.Name, out var val))
                        {
                            // 直接更新 model，避免触发 ActualValueChanged 循环
                            var valStr = val.ToString(CultureInfo.InvariantCulture);
                            if (item.ActualValue != valStr)
                            {
                                item.ActualValue = valStr;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                frame.Status = $"失败: {ex.Message}";
            }
        }

        /// <summary>
        /// 将实时获取的信号值回写到帧缓存中（保持缓存与发送值一致）
        /// </summary>
        private void UpdateCacheWithLatestValues(DbcSendFrameViewModel frame, Dictionary<string, double> signalValues)
        {
            if (!_signalCache.TryGetValue(frame, out var frameCache))
                return;

            foreach (var kvp in signalValues)
            {
                if (frameCache.TryGetValue(kvp.Key, out var entry))
                {
                    var newActualValue = kvp.Value.ToString(CultureInfo.InvariantCulture);
                    if (entry.ActualValue != newActualValue)
                    {
                        // 更新缓存中的实际值，保留其他设置（UseDropdown、SelectedSignalSource）
                        frameCache[kvp.Key] = entry with { ActualValue = newActualValue };
                    }
                }
            }
        }

        /// <summary>
        /// 单次发送选中的帧
        /// </summary>
        private async void SendOnce()
        {
            await SendOnceAsync();
        }

        /// <summary>
        /// 将DbcSendFrameViewModel转换为FrameDefinition（当前选中帧，使用SignalItems）
        /// </summary>
        private FrameDefinition ConvertToFrameDefinition(DbcSendFrameViewModel frame)
        {
            // 优先从 DBC 数据库获取完整的信号定义（确保 Length、Endianness 等正确）
            var loadedFrames = _externalFileManager.GetLoadedFrames();
            if (loadedFrames != null && loadedFrames.TryGetValue(frame.MessageName, out var dbcFrameDef))
            {
                return new FrameDefinition
                {
                    Name = frame.MessageName,
                    IdHex = frame.IdHex,
                    Id = Convert.ToUInt32(frame.IdHex, 16),
                    Dlc = int.Parse(frame.Dlc),
                    Comment = dbcFrameDef.Comment,
                    Signals = dbcFrameDef.Signals,  // 使用 DBC 定义的完整信号列表
                    ChecksumType = dbcFrameDef.ChecksumType,
                    IsPeriodic = false,
                    PeriodMs = 0
                };
            }

            // 回退：从当前 SignalItems 构建（仅当 DBC 帧定义不存在时）
            return new FrameDefinition
            {
                Name = frame.MessageName,
                IdHex = frame.IdHex,
                Id = Convert.ToUInt32(frame.IdHex, 16),
                Dlc = int.Parse(frame.Dlc),
                Comment = "",
                Signals = SignalItems.Select(s => new SignalDefinition
                {
                    Name = s.Name,
                    StartBit = int.Parse(s.StartBit),
                    Length = 8,
                    Endianness = 0,
                    Scale = double.Parse(s.Scale),
                    Offset = double.Parse(s.Offset),
                    Min = 0,
                    Max = 255,
                    Unit = s.Unit,
                    Comment = s.ValueDesc,
                    IsSigned = false
                }).ToList(),
                ChecksumType = "None",
                IsPeriodic = false,
                PeriodMs = 0
            };
        }

        /// <summary>
        /// 从SignalItems收集信号值（仅用于当前选中帧）
        /// </summary>
        private Dictionary<string, double> CollectSignalValues()
        {
            var signalValues = new Dictionary<string, double>();

            foreach (var signalItem in SignalItems)
            {
                if (double.TryParse(signalItem.ActualValue, out var value))
                {
                    signalValues[signalItem.Name] = value;
                }
            }

            return signalValues;
        }

        /// <summary>
        /// 从帧缓存中收集信号值（用于非当前选中帧的发送）。
        /// 对于使用下拉选择模式的信号，实时从 ISignalValueProvider 读取最新值。
        /// </summary>
        private Dictionary<string, double> CollectSignalValuesForFrame(DbcSendFrameViewModel frame)
        {
            // 如果是当前选中帧，直接用 SignalItems（因为定时器已经刷新了最新值）
            if (frame == _selectedSendFrame)
            {
                // 先刷新当前帧中使用下拉模式的信号值
                foreach (var item in SignalItems)
                {
                    if (item.UseDropdown)
                    {
                        item.ApplySignalSourceValue();
                    }
                }
                return CollectSignalValues();
            }

            // 非当前选中帧：从缓存 + ISignalValueProvider 获取信号值
            var signalValues = new Dictionary<string, double>();

            if (!_signalCache.TryGetValue(frame, out var frameCache))
                return signalValues;

            foreach (var kvp in frameCache)
            {
                var signalName = kvp.Key;
                var entry = kvp.Value;

                string valueStr;
                if (entry.UseDropdown && !string.IsNullOrEmpty(entry.SelectedSignalSource) && _signalValueProvider != null)
                {
                    // 下拉模式：实时从接收端读取最新值
                    valueStr = _signalValueProvider.GetSignalValue(entry.SelectedSignalSource) ?? entry.ActualValue;
                }
                else
                {
                    // 手动输入模式：使用缓存的值
                    valueStr = entry.ActualValue;
                }

                if (double.TryParse(valueStr, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                {
                    signalValues[signalName] = value;
                }
            }

            return signalValues;
        }

        /// <summary>
        /// 从DBC消息创建发送帧
        /// </summary>
        public void CreateSendFrameFromDbcMessage(DbcMessageViewModel dbcMessage)
        {
            // 创建新的发送帧
            var sendFrame = new DbcSendFrame
            {
                IsSelected = true,
                MessageName = dbcMessage.Name,
                IdHex = dbcMessage.IdHex,
                PeriodMs = "1000",
                Status = "无",
                SentCount = "0",
                Dlc = dbcMessage.Dlc,
                // 初始化所有字节为00（SetDlcLength会确保长度和初始值）
            };

            // 确保字节数组长度与 DBC 中的 DLC 一致，并初始化为 "00"
            if (int.TryParse(dbcMessage.Dlc, out int dlcValue) && dlcValue > 0)
            {
                sendFrame.SetDlcLength(dlcValue);
            }

            // 先创建 ViewModel，并通过 VM setter 强制触发 Bytes 的 PropertyChanged
            var vm = new DbcSendFrameViewModel(sendFrame);
            // 通过 VM 设置 DLC（触发 SetDlcLength）并确保 Bytes setter 被调用以通知 UI
            vm.Dlc = dbcMessage.Dlc;
            vm.Bytes = vm.Bytes;

            SendFrames.Add(vm);
            // 选中新创建的帧
            SelectedSendFrame = vm;
        }

        /// <summary>
        /// 当前选中的DBC消息
        /// </summary>
        private DbcMessageViewModel? _selectedDbcMessage;
        public DbcMessageViewModel? SelectedDbcMessage
        {
            get => _selectedDbcMessage;
            set
            {
                _selectedDbcMessage = value;
                OnPropertyChanged();
            }
        }

        /// <summary>
        /// 当前选中的发送帧
        /// </summary>
        private DbcSendFrameViewModel? _selectedSendFrame;
        public DbcSendFrameViewModel? SelectedSendFrame
        {
            get => _selectedSendFrame;
            set
            {
                if (_selectedSendFrame != value)
                {
                    // 在切换之前，把当前信号列表缓存到以前的帧（如果有）
                    var prev = _selectedSendFrame;
                    _selectedSendFrame = value;
                    OnPropertyChanged();
                    SaveSignalItemsToCache(prev);
                    UpdateSignalItems();
                }
            }
        }

        /// <summary>
        /// 更新信号项列表
        /// </summary>
        private void UpdateSignalItems()
        {
            // 退订旧信号项的 ActualValueChanged 事件，防止内存泄漏
            UnsubscribeSignalEvents();
            SignalItems.Clear();

            if (_selectedSendFrame == null)
                return;

            // 退订上一个帧的事件
            UnsubscribeFromFrameEvents();

            // 从DBC数据库中获取选中帧的信号定义
            var loadedFrames = _externalFileManager.GetLoadedFrames();
            if (loadedFrames == null || !loadedFrames.TryGetValue(_selectedSendFrame.MessageName, out var frameDef))
            {
                // 如果找不到对应的帧定义，添加一个提示
                SignalItems.Add(new DbcSignalItemViewModel(new DbcSignalItem
                {
                    Name = "未找到信号定义",
                    RawHex = "00",
                    ActualValue = "0",
                    ValueDesc = "请检查DBC文件是否正确加载",
                    Unit = "",
                    Scale = "1.0",
                    Offset = "0.0",
                    StartBit = "0"
                }));
                return;
            }

            // 为每个信号创建信号项（并计算当前字节数组对应的原始值与物理值）
            // 先把当前帧的字节解析为 byte[]
            var currentBytes = ConvertHexStringArrayToBytes(_selectedSendFrame.Bytes);

            foreach (var signalDef in frameDef.Signals)
            {
                // 计算默认的 rawHex 与 actualStr（基于当前 bytes）
                var rawUnsigned = ExtractUnsignedValue(currentBytes, signalDef.StartBit, signalDef.Length, signalDef.Endianness == 1);
                int byteCount = (signalDef.Length + 7) / 8;
                var computedRawHex = ConvertRawToHexString(rawUnsigned, byteCount);

                string computedActual;
                if (signalDef.Length == 32 || signalDef.Length == 64 || (Math.Abs(signalDef.Scale - Math.Round(signalDef.Scale)) > 1e-9))
                {
                    computedActual = 0.0.ToString("F2", CultureInfo.InvariantCulture);
                }
                else
                {
                    computedActual = "0";
                }

                // 优先使用缓存值（如果存在）以保留用户编辑或缓存数据
                string rawHex = computedRawHex;
                string actualStr = computedActual;
                bool cachedUseDropdown = false;
                string cachedSignalSource = "";
                if (_selectedSendFrame != null && _signalCache.TryGetValue(_selectedSendFrame, out var frameCache))
                {
                    if (frameCache.TryGetValue(signalDef.Name, out var cached))
                    {
                        rawHex = cached.RawHex ?? computedRawHex;
                        actualStr = cached.ActualValue ?? computedActual;
                        cachedUseDropdown = cached.UseDropdown;
                        cachedSignalSource = cached.SelectedSignalSource ?? "";
                    }
                }

                var item = new DbcSignalItemViewModel(new DbcSignalItem
                {
                    Name = signalDef.Name,
                    RawHex = rawHex,
                    ActualValue = actualStr,
                    ValueDesc = signalDef.Comment,
                    Unit = signalDef.Unit,
                    Scale = signalDef.Scale.ToString(CultureInfo.InvariantCulture),
                    Offset = signalDef.Offset.ToString(CultureInfo.InvariantCulture),
                    StartBit = signalDef.StartBit.ToString()
                });

                // 订阅实际值变化（当用户在信号列表修改实际值时，同步到原始值和消息字节）
                // 将 lambda 存储到列表，以便切换帧时退订，防止内存泄漏
                var capturedItem = item;
                var capturedSigDef = signalDef;
                EventHandler<string> handler = (s, newVal) => OnSignalActualValueChanged(capturedItem, capturedSigDef, newVal);
                item.ActualValueChanged += handler;
                _signalEventHandlers.Add((item, handler));

                // 设置信号值提供者（用于下拉选择模式）
                item.SetSignalValueProvider(_signalValueProvider);

                // 恢复缓存的下拉选择状态（记忆功能）
                if (!string.IsNullOrEmpty(cachedSignalSource))
                    item.SelectedSignalSource = cachedSignalSource;
                if (cachedUseDropdown)
                    item.UseDropdown = true;

                SignalItems.Add(item);
            }

            // 订阅当前帧的字节变化事件（当上面的消息列表修改字节时，同步回信号列表）
            if (_selectedSendFrame != null)
                SubscribeToFrameEvents(_selectedSendFrame);
        }

        /// <summary>
        /// 退订所有信号项的 ActualValueChanged 事件（防止内存泄漏）
        /// </summary>
        private void UnsubscribeSignalEvents()
        {
            foreach (var (item, handler) in _signalEventHandlers)
            {
                item.ActualValueChanged -= handler;
            }
            _signalEventHandlers.Clear();
        }

        /// <summary>
        /// 将传入的信号列表缓存到以帧名为键的缓存中（切换前调用）
        /// </summary>
        private void SaveSignalItemsToCache(DbcSendFrameViewModel? frame)
        {
            if (frame == null) return;
            if (SignalItems == null || SignalItems.Count == 0) return;

            var map = new Dictionary<string, SignalCacheEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var si in SignalItems)
            {
                map[si.Name] = new SignalCacheEntry(
                    si.RawHex ?? "", si.ActualValue ?? "",
                    si.UseDropdown, si.SelectedSignalSource ?? "");
            }

            _signalCache[frame] = map;
        }

        /// <summary>
        /// 订阅发送帧的字节变化事件
        /// </summary>
        private void SubscribeToFrameEvents(DbcSendFrameViewModel frame)
        {
            if (_subscribedSendFrame == frame) return;
            UnsubscribeFromFrameEvents();
            _subscribedSendFrame = frame;
            _subscribedSendFrame.BytesChanged += OnFrameBytesChanged;
        }

        /// <summary>
        /// 退订当前发送帧的事件
        /// </summary>
        private void UnsubscribeFromFrameEvents()
        {
            if (_subscribedSendFrame != null)
            {
                _subscribedSendFrame.BytesChanged -= OnFrameBytesChanged;
                _subscribedSendFrame = null;
            }
        }

        /// <summary>
        /// 当帧的字节改变时，更新信号列表中的原始值和实际值
        /// </summary>
        private void OnFrameBytesChanged(object? sender, EventArgs e)
        {
            if (_selectedSendFrame == null) return;
            var loadedFrames = _externalFileManager.GetLoadedFrames();
            if (loadedFrames == null || !loadedFrames.TryGetValue(_selectedSendFrame.MessageName, out var frameDef)) return;

            var currentBytes = ConvertHexStringArrayToBytes(_selectedSendFrame.Bytes);

            // 遍历信号项并更新
            foreach (var sigDef in frameDef.Signals)
            {
                // 如果该信号在缓存中存在（用户曾保存/编辑），则跳过由字节驱动的覆盖，保留缓存值
                if (_selectedSendFrame != null && _signalCache.TryGetValue(_selectedSendFrame, out var frameCache) && frameCache.ContainsKey(sigDef.Name))
                {
                    continue;
                }

                var item = SignalItems.FirstOrDefault(si => si.Name == sigDef.Name);
                if (item == null) continue;

                var rawUnsigned = ExtractUnsignedValue(currentBytes, sigDef.StartBit, sigDef.Length, sigDef.Endianness == 1);
                long rawSigned = (long)rawUnsigned;
                if (sigDef.IsSigned)
                {
                    var signMask = 1UL << (sigDef.Length - 1);
                    if ((rawUnsigned & signMask) != 0)
                    {
                        var mask = (1UL << sigDef.Length) - 1UL;
                        rawSigned = (long)(rawUnsigned | (~mask));
                    }
                }

                // 计算物理值（始终计算），并根据规则格式化显示：
                // - 对于 32/64 位或 scale 非整数，显示两位小数
                // - 否则显示整数（physical 值四舍五入）
                double physicalValue = rawSigned * sigDef.Scale + sigDef.Offset;
                string actualStr;
                if (sigDef.Length == 32 || sigDef.Length == 64 || (Math.Abs(sigDef.Scale - Math.Round(sigDef.Scale)) > 1e-9))
                {
                    actualStr = physicalValue.ToString("F2", CultureInfo.InvariantCulture);
                }
                else
                {
                    // 显示物理值的整数形式（四舍五入）
                    actualStr = Math.Round(physicalValue).ToString(CultureInfo.InvariantCulture);
                }

                int byteCount = (sigDef.Length + 7) / 8;
                var rawHex = ConvertRawToHexString(rawUnsigned, byteCount);

                // 更新但不触发回写事件
                item.RawHex = rawHex;
                item.ActualValue = actualStr;
            }
        }

        /// <summary>
        /// 当信号的实际值被用户修改时，同步更新原始值(hex)及消息字节
        /// </summary>
        private void OnSignalActualValueChanged(DbcSignalItemViewModel item, SignalDefinition sigDef, string newVal)
        {
            if (_selectedSendFrame == null) return;

            if (!double.TryParse(newVal, NumberStyles.Float, CultureInfo.InvariantCulture, out var physical))
                return;

            // 物理值 -> 原始值（逆运算）: raw = (physical - offset) / scale  ?
            // 注意：在UpdateSignalItems我们使用 physical = raw*scale + offset, 因此 raw = (physical - offset)/scale
            double rawDouble = (physical - sigDef.Offset) / sigDef.Scale;
            // 四舍五入到最近的整数
            long rawSigned = (long)Math.Round(rawDouble);

            // 裁剪到信号位宽
            long min = sigDef.IsSigned ? -(1L << (sigDef.Length - 1)) : 0L;
            long max = sigDef.IsSigned ? ((1L << (sigDef.Length - 1)) - 1L) : ((1L << sigDef.Length) - 1L);
            if (rawSigned < min) rawSigned = min;
            if (rawSigned > max) rawSigned = max;

            // 转为无符号表示以写入位域
            ulong rawUnsigned;
            if (sigDef.IsSigned)
            {
                // 将带符号整数转换为两补的无符号表示
                var mask = (1UL << sigDef.Length) - 1UL;
                rawUnsigned = (ulong)((ulong)rawSigned & mask);
            }
            else
            {
                rawUnsigned = (ulong)rawSigned;
            }

            int byteCount = (sigDef.Length + 7) / 8;
            var rawHex = ConvertRawToHexString(rawUnsigned, byteCount);

            // 更新信号项的RawHex（会触发UI刷新）
            item.RawHex = rawHex;

            // 把rawUnsigned写入当前帧的字节数组
            var currentBytes = ConvertHexStringArrayToBytes(_selectedSendFrame.Bytes);
            SetUnsignedValue(currentBytes, sigDef.StartBit, sigDef.Length, sigDef.Endianness == 1, rawUnsigned);

            // 写回到 SelectedSendFrame (以触发BytesChanged一次性更新)
            var newHexStrings = ConvertBytesToHexStringArray(currentBytes);
            _selectedSendFrame.Bytes = newHexStrings;

            // 将用户编辑或程序计算得到的信号值缓存，避免随后被字节更新覆盖（除非缓存被清除）
            if (_selectedSendFrame != null)
            {
                if (!_signalCache.TryGetValue(_selectedSendFrame, out var frameMap))
                {
                    frameMap = new Dictionary<string, SignalCacheEntry>(StringComparer.OrdinalIgnoreCase);
                    _signalCache[_selectedSendFrame] = frameMap;
                }
                frameMap[item.Name] = new SignalCacheEntry(
                    rawHex ?? "", newVal ?? "",
                    item.UseDropdown, item.SelectedSignalSource ?? "");
            }
        }

        #region 位域读写与工具方法

        private static byte[] ConvertHexStringArrayToBytes(string[] hexArr)
        {
            var bytes = new byte[hexArr.Length];
            for (int i = 0; i < hexArr.Length; i++)
            {
                var s = hexArr[i] ?? "00";
                if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);
                if (!byte.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
                    b = 0x00;
                bytes[i] = b;
            }
            return bytes;
        }

        private static string[] ConvertBytesToHexStringArray(byte[] bytes)
        {
            var arr = new string[bytes.Length];
            for (int i = 0; i < bytes.Length; i++) arr[i] = bytes[i].ToString("X2");
            return arr;
        }

        private static string ConvertRawToHexString(ulong raw, int byteCount)
        {
            // 转为指定字节数的十六进制（大端展示）
            var hex = raw.ToString("X");
            var needed = byteCount * 2;
            if (hex.Length < needed) hex = hex.PadLeft(needed, '0');
            // 保证字节序为常用的高位在前展示
            return hex.ToUpperInvariant();
        }

        /// <summary>
        /// 提取指定位置的无符号值
        /// </summary>
        private static ulong ExtractUnsignedValue(byte[] bytes, int startBit, int length, bool isMotorola)
        {
            if (length == 0) return 0;

            // 计算起始字节和位偏移
            int startByte = startBit / 8;
            int startBitInByte = startBit % 8;

            if (startByte >= bytes.Length) return 0;

            ulong result = 0;
            int bitsExtracted = 0;
            int currentByte = startByte;
            int currentBitInByte = startBitInByte;

            while (bitsExtracted < length && currentByte < bytes.Length)
            {
                int bitsToExtract = Math.Min(8 - currentBitInByte, length - bitsExtracted);

                // 提取当前字节中的位
                byte byteValue = bytes[currentByte];
                if (isMotorola)
                {
                    // Motorola: bit7是最高位
                    int shift = 7 - currentBitInByte;
                    byte extracted = (byte)((byteValue >> shift) & ((1 << bitsToExtract) - 1));
                    result = (result << bitsToExtract) | extracted;
                }
                else
                {
                    // Intel: bit0是最低位
                    byte extracted = (byte)((byteValue >> currentBitInByte) & ((1 << bitsToExtract) - 1));
                    result |= ((ulong)extracted << bitsExtracted);
                }

                bitsExtracted += bitsToExtract;
                currentByte++;
                currentBitInByte = 0;
            }

            return result;
        }

        /// <summary>
        /// 将无符号值写入位域
        /// </summary>
        private static void SetUnsignedValue(byte[] bytes, int startBit, int length, bool isMotorola, ulong rawUnsigned)
        {
            // 计算起始字节和位偏移
            int startByte = startBit / 8;
            int startBitInByte = startBit % 8;

            if (startByte >= bytes.Length) return;

            int bitsSet = 0;
            int currentByte = startByte;
            int currentBitInByte = startBitInByte;

            while (bitsSet < length && currentByte < bytes.Length)
            {
                int bitsToSet = Math.Min(8 - currentBitInByte, length - bitsSet);

                // 创建掩码来清除目标位
                byte mask = (byte)~(((1 << bitsToSet) - 1) << currentBitInByte);
                bytes[currentByte] &= mask;

                // 设置新值
                byte valueToSet = (byte)((rawUnsigned >> bitsSet) & ((1UL << bitsToSet) - 1));
                if (isMotorola)
                {
                    // Motorola: bit7是最高位
                    int shift = 7 - currentBitInByte;
                    bytes[currentByte] |= (byte)(valueToSet << shift);
                }
                else
                {
                    // Intel: bit0是最低位
                    bytes[currentByte] |= (byte)(valueToSet << currentBitInByte);
                }

                bitsSet += bitsToSet;
                currentByte++;
                currentBitInByte = 0;
            }
        }

        #endregion

        /// <summary>
        /// 移除选中的发送帧
        /// </summary>
        private void RemoveSelectedFrame()
        {
            if (SelectedSendFrame != null)
            {
                var removing = SelectedSendFrame;
                SendFrames.Remove(removing);
                // 清除该帧实例的信号缓存
                _signalCache.Remove(removing);
                // 如果删除了最后一项，选择倒数第二项
                if (SendFrames.Count > 0)
                {
                    SelectedSendFrame = SendFrames.Last();
                }
                else
                {
                    SelectedSendFrame = null;
                }
            }
        }

        /// <summary>
        /// 清空所有发送帧
        /// </summary>
        private void ClearAllFrames()
        {
            SendFrames.Clear();
            _signalCache.Clear();
            SelectedSendFrame = null;
            SignalItems.Clear();
        }

        /// <summary>
        /// 上移选中的发送帧
        /// </summary>
        private void MoveUp()
        {
            var selectedFrames = SendFrames.Where(f => f.IsSelected).OrderBy(f => SendFrames.IndexOf(f)).ToList();
            foreach (var frame in selectedFrames)
            {
                int index = SendFrames.IndexOf(frame);
                if (index > 0)
                {
                    SendFrames.Move(index, index - 1);
                }
            }
        }

        /// <summary>
        /// 下移选中的发送帧
        /// </summary>
        private void MoveDown()
        {
            var selectedFrames = SendFrames.Where(f => f.IsSelected).OrderByDescending(f => SendFrames.IndexOf(f)).ToList();
            foreach (var frame in selectedFrames)
            {
                int index = SendFrames.IndexOf(frame);
                if (index < SendFrames.Count - 1)
                {
                    SendFrames.Move(index, index + 1);
                }
            }
        }

        /// <summary>
        /// 循环发送选中帧列表
        /// </summary>
        private async Task SendListLoopAsync()
        {
            DebugLog.WriteLine("DbcSendViewModel.SendListLoopAsync: Starting list loop send");

            // 尝试获取发送锁，避免并发发送
            if (!await _sendLock.WaitAsync(0).ConfigureAwait(false))
            {
                DebugLog.WriteLine("DbcSendViewModel.SendListLoopAsync: Another send operation is in progress");
                return;
            }

            try
            {
                if (LoopCount > 0)
                {
                    // 循环发送
                    _listLoopCts = new CancellationTokenSource();
                    var token = _listLoopCts.Token;
                    IsListLoopSending = true;

                    DebugLog.WriteLine($"DbcSendViewModel.SendListLoopAsync: Starting loop for {LoopCount} iterations");

                    for (int i = 0; i < LoopCount; i++)
                    {
                        if (token.IsCancellationRequested)
                        {
                            DebugLog.WriteLine("DbcSendViewModel.SendListLoopAsync: Loop cancelled");
                            break;
                        }

                        DebugLog.WriteLine($"DbcSendViewModel.SendListLoopAsync: Loop iteration {i + 1}/{LoopCount}");
                        await SendListCoreAsync(token);

                        if (i < LoopCount - 1)
                        {
                            await Task.Delay(50, token).ConfigureAwait(false);
                        }
                    }

                    DebugLog.WriteLine("DbcSendViewModel.SendListLoopAsync: Loop completed");
                }
            }
            finally
            {
                _sendLock.Release();
                if (IsListLoopSending)
                {
                    IsListLoopSending = false;
                }
            }
        }

        /// <summary>
        /// 停止循环发送
        /// </summary>
        private void StopListLoop()
        {
            DebugLog.WriteLine("DbcSendViewModel.StopListLoop: Stopping list loop");
            _listLoopCts?.Cancel();
            if (IsListLoopSending)
            {
                IsListLoopSending = false;
            }
        }

        /// <summary>
        /// 停止所有发送（供模式切换时外部调用）
        /// </summary>
        public void StopAllSending()
        {
            StopCyclic();
            StopListLoop();
        }

        /// <summary>
        /// 发送选中帧列表的核心逻辑
        /// </summary>
        private async Task SendListCoreAsync(CancellationToken token = default)
        {
            var selectedFrames = SendFrames.Where(f => f.IsSelected).ToList();

            if (!selectedFrames.Any())
            {
                return;
            }

            // 发送前先保存当前选中帧的信号状态到缓存（确保缓存是最新的）
            SaveSignalItemsToCache(_selectedSendFrame);

            // 重置选中帧的状态为待发送
            foreach (var frame in selectedFrames)
            {
                if (frame.Status != "发送中")
                {
                    frame.Status = "待发送";
                }
            }

            // 发送所有待发送的帧
            var framesToSend = selectedFrames.Where(f => f.Status == "待发送").ToList();
            DebugLog.WriteLine($"DbcSendViewModel.SendListCoreAsync: Prepared {framesToSend.Count} frames to send");

            if (!framesToSend.Any())
            {
                DebugLog.WriteLine("DbcSendViewModel.SendListCoreAsync: No pending frames to send");
                return;
            }

            foreach (var frame in framesToSend)
            {
                if (token.IsCancellationRequested)
                {
                    DebugLog.WriteLine("DbcSendViewModel.SendListCoreAsync: Send cancelled");
                    break;
                }

                DebugLog.WriteLine($"DbcSendViewModel.SendListCoreAsync: Sending frame {frame.MessageName}");
                await SendSingleFrameAsync(frame);

                // 等待帧间隔
                if (int.TryParse(frame.PeriodMs, out int periodMs) && periodMs > 0)
                {
                    try
                    {
                        await Task.Delay(periodMs, token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        DebugLog.WriteLine("DbcSendViewModel.SendListCoreAsync: Delay cancelled");
                        break;
                    }
                }

                DebugLog.WriteLine($"DbcSendViewModel.SendListCoreAsync: Frame {frame.MessageName} send completed");
            }
        }

        /// <summary>
        /// 下拉选择模式实时刷新：更新所有帧中使用下拉模式的信号值
        /// </summary>
        private void OnDropdownRefreshTimerTick(object? sender, EventArgs e)
        {
            // 1. 更新当前选中帧的 SignalItems（UI 可见的信号列表）
            foreach (var item in SignalItems)
            {
                if (item.UseDropdown)
                {
                    // 刷新下拉选项列表（新信号可能出现）
                    item.RefreshDropdownOptions();
                    // 从选中信号源读取最新值
                    item.ApplySignalSourceValue();
                }
            }

            // 2. 更新非当前选中帧的缓存值（确保所有帧发送时都能获取最新信号值）
            if (_signalValueProvider == null) return;
            foreach (var kvp in _signalCache)
            {
                // 跳过当前选中帧（已通过上面的 SignalItems 更新）
                if (kvp.Key == _selectedSendFrame) continue;

                var frameCache = kvp.Value;
                foreach (var signalName in frameCache.Keys.ToList())
                {
                    var entry = frameCache[signalName];
                    if (entry.UseDropdown && !string.IsNullOrEmpty(entry.SelectedSignalSource))
                    {
                        var latestVal = _signalValueProvider.GetSignalValue(entry.SelectedSignalSource);
                        if (latestVal != null && entry.ActualValue != latestVal)
                        {
                            // 调试日志：记录非当前帧的缓存更新
                            DebugLog.WriteLine($"[DropdownRefresh] cache update: frame={kvp.Key.MessageName}, signal={signalName}, source={entry.SelectedSignalSource}, old={entry.ActualValue}, new={latestVal}");
                            // 更新缓存中的实际值
                            frameCache[signalName] = entry with { ActualValue = latestVal };
                        }
                    }
                }
            }
        }

        public void Dispose()
        {
            // 停止定时器
            if (_dropdownRefreshTimer != null)
            {
                _dropdownRefreshTimer.Stop();
                _dropdownRefreshTimer.Tick -= OnDropdownRefreshTimerTick;
                _dropdownRefreshTimer = null;
            }

            // 停止周期发送任务
            foreach (var kvp in _cyclicTasks)
            {
                kvp.Value.Cancel();
                kvp.Value.Dispose();
            }
            _cyclicTasks.Clear();

            // 停止列表循环发送
            _listLoopCts?.Cancel();
            _listLoopCts?.Dispose();
            _saveCts?.Cancel();
            _saveCts?.Dispose();
            _sendLock?.Dispose();

            // 退订信号事件（防止 lambda 引用导致内存泄漏）
            UnsubscribeSignalEvents();
            // 退订帧字节变化事件
            UnsubscribeFromFrameEvents();
            // 退订 SendFrames 集合变化事件和每个帧的属性事件
            SendFrames.CollectionChanged -= OnSendFramesCollectionChanged;
            foreach (var frame in SendFrames)
            {
                DetachSendFrameHandlers(frame);
            }
        }
    }
}
