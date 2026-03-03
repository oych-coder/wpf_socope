using serial_scope_wpf.Models;
using serial_scope_wpf.Services;
using serial_scope_wpf.ViewModels.Base;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>时间显示格式枚举</summary>
    public enum TimeFormat
    {
        Relative,   // 相对时间：秒.毫秒，如73.142
        System,     // 系统时间：时分秒毫秒，如16:17:31.568 (保留但不使用)
        Absolute    // 绝对时间：年月日时分秒毫秒，如2024-01-01 16:17:31.568
    }

    /// <summary>
    /// Trace 页面 ViewModel
    /// 管理帧列表显示，提供清空/暂停/自动滚动命令占位
    /// 新增高亮变化效果支持
    /// 新增日志保存功能
    /// </summary>
    public sealed class TraceViewModel : ObservableObject, IClearable, ITimeDisplayProvider, IDisposable
    {
        private const int MaxEntryPoolSize = 5_000;
        private const int PageSize = 1000;

        private bool _isPaused;
        private TimeFormat _timeDisplayFormat = TimeFormat.Relative;
        private readonly DispatcherTimer _highlightFadeTimer;
        private readonly Dictionary<string, byte[]> _lastFrameData; // 按帧ID存储上次数据
        private readonly Dictionary<string, int[]> _unchangedStreaks; // 按帧ID存储逐字节未变化次数
        private DateTime _baseTime; // 系统时间基准时间
        private readonly Stack<TraceEntryViewModel> _entryPool = new Stack<TraceEntryViewModel>();
        private readonly object _entryPoolLock = new object();
        private int _sequenceIndex;
        private double? _lastTimeSeconds;

        private int _currentBlockIndex;
        private double _pendingBlockIndex;
        private int _blockCount;
        private int _blockScrollMaximum;
        private double _blockScrollHeight = 120;
        private bool _isBlockScrollVisible;

        // ── 实时流模式标志 ──
        // true = 正在接收数据，新条目直接追加到 TraceEntries 尾部（增量更新，零延迟）
        // false = 浏览历史/过滤模式，从 ChunkStore 加载整页（全量替换）
        private bool _isStreamingMode = true;

        // ── 智能滚动状态 ──
        private bool _userHasScrolled = false;  // 用户是否手动滚动过

        public ObservableCollection<TraceEntryViewModel> TraceEntries { get; }

        // 新增：过滤帧ID相关属性和命令
        private string _filterFrameIds = string.Empty;
        public string FilterFrameIds
        {
            get => _filterFrameIds;
            set => SetProperty(ref _filterFrameIds, value);
        }

        public RelayCommand ApplyFilterCommand { get; }

        // 存储当前过滤ID集合
        private HashSet<string> _activeFrameIdSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 分块虚拟化存储（替代 _allEntries，支持千万级记录）
        private readonly TraceChunkStore _chunkStore = new();

        /// <summary>是否暂停更新</summary>
        public bool IsPaused
        {
            get => _isPaused;
            set => SetProperty(ref _isPaused, value);
        }

        /// <summary>时间显示格式</summary>
        public TimeFormat TimeDisplayFormat
        {
            get => _timeDisplayFormat;
            set
            {
                if (SetProperty(ref _timeDisplayFormat, value))
                {
                    // 当时间显示格式改变时，更新所有现有条目的显示时间
                    UpdateAllTimeDisplays();
                }
            }
        }

        /// <summary>用户是否手动滚动过（智能滚动状态）</summary>
        public bool UserHasScrolled
        {
            get => _userHasScrolled;
            set => SetProperty(ref _userHasScrolled, value);
        }

        // ── 命令 ──
        public RelayCommand ClearCommand { get; }
        public RelayCommand TogglePauseCommand { get; }
        public RelayCommand ToggleTimeDisplayModeCommand { get; }
        public RelayCommand ScrollToEndCommand { get; }

        // ── 控件操作委托（由 TraceView.xaml.cs 注入，实现 MVVM 与控件方法的桥接） ──
        /// <summary>滚动到最新条目的委托</summary>
        public Action? ScrollToEndAction { get; set; }
    /// <summary>滚动到顶部的委托</summary>
    public Action? ScrollToTopAction { get; set; }

        /// <summary>主ViewModel引用，用于数据源模式切换</summary>
        private MainViewModel? _mainViewModel;
        public MainViewModel? MainViewModel
        {
            get => _mainViewModel;
            set
            {
                if (_mainViewModel == value) return;
                if (_mainViewModel != null)
                {
                    _mainViewModel.PropertyChanged -= OnMainViewModelPropertyChanged;
                    if (_mainViewModel.SendReplayViewModel?.ReplayViewModel != null)
                    {
                        _mainViewModel.SendReplayViewModel.ReplayViewModel.PropertyChanged -= OnReplayViewModelPropertyChanged;
                    }
                }

                _mainViewModel = value;
                if (_mainViewModel != null)
                {
                    _mainViewModel.PropertyChanged += OnMainViewModelPropertyChanged;
                    if (_mainViewModel.SendReplayViewModel?.ReplayViewModel != null)
                    {
                        _mainViewModel.SendReplayViewModel.ReplayViewModel.PropertyChanged += OnReplayViewModelPropertyChanged;
                    }
                }

                UpdateBlockScrollVisibility();
            }
        }

        /// <summary>左侧分块滑条是否显示</summary>
        public bool IsBlockScrollVisible
        {
            get => _isBlockScrollVisible;
            private set => SetProperty(ref _isBlockScrollVisible, value);
        }

        /// <summary>滑条块数</summary>
        public int BlockCount
        {
            get => _blockCount;
            private set => SetProperty(ref _blockCount, value);
        }

        /// <summary>滑条最大值</summary>
        public int BlockScrollMaximum
        {
            get => _blockScrollMaximum;
            private set => SetProperty(ref _blockScrollMaximum, value);
        }

        /// <summary>滑条高度</summary>
        public double BlockScrollHeight
        {
            get => _blockScrollHeight;
            private set => SetProperty(ref _blockScrollHeight, value);
        }

        /// <summary>当前块索引（生效值）</summary>
        public int CurrentBlockIndex
        {
            get => _currentBlockIndex;
            private set => SetProperty(ref _currentBlockIndex, value);
        }

        /// <summary>拖拽中的块索引（仅在松手后生效）</summary>
        public double PendingBlockIndex
        {
            get => _pendingBlockIndex;
            set => SetProperty(ref _pendingBlockIndex, value);
        }

        public TraceViewModel(ObservableCollection<TraceEntryViewModel> traceEntries, DateTime baseTime)
        {
            TraceEntries = traceEntries;
            _lastFrameData = new Dictionary<string, byte[]>();
            _unchangedStreaks = new Dictionary<string, int[]>();
            _baseTime = baseTime;

            ClearCommand = new RelayCommand(_ => ClearTrace());
            // 由主控统一控制暂停/恢复（不再保留本地回退）
            TogglePauseCommand = new RelayCommand(_ =>
            {
                MainViewModel!.TogglePauseAllCommand.Execute(null);
            });
            ToggleTimeDisplayModeCommand = new RelayCommand(_ => ToggleTimeDisplayFormat());
            ScrollToEndCommand = new RelayCommand(_ => ScrollToEnd());
            ApplyFilterCommand = new RelayCommand(_ => ApplyFrameIdFilter());
            // 高亮褪色定时器（每100ms更新一次）
            _highlightFadeTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(100)
            };
            // 禁用定时褪色：只在新数据到来时更新褪色状态
            // _highlightFadeTimer.Tick += OnHighlightFadeTimerTick;
            // _highlightFadeTimer.Start();

            UpdateBlockScrollVisibility();
            RefreshPaging(followLatest: true, resetPending: true);
        }

        /// <summary>
        /// 创建或复用TraceEntryViewModel（对象池）
        /// </summary>
        public TraceEntryViewModel CreateTraceEntryViewModel(TraceEntry model)
        {
            lock (_entryPoolLock)
            {
                if (_entryPool.Count > 0)
                {
                    var vm = _entryPool.Pop();
                    vm.Reset(model);
                    return vm;
                }
            }

            return new TraceEntryViewModel(model);
        }

        private void ReturnEntryToPool(TraceEntryViewModel entry)
        {
            lock (_entryPoolLock)
            {
                if (_entryPool.Count < MaxEntryPoolSize)
                {
                    _entryPool.Push(entry);
                }
            }
        }

        // IClearable implementation
        public void Clear() => ClearTrace();
        public bool CanClear => TraceEntries.Count > 0;

        // ITimeDisplayProvider implementation
        public bool CanToggleTimeDisplay => true;
        // TimeDisplayFormat property already exists and ToggleTimeDisplayFormat() implemented above

        /// <summary>添加新的Trace条目（带高亮效果）</summary>
        public void AddTraceEntry(TraceEntryViewModel entry)
        {
            if (IsPaused) return;

            ApplySequenceAndTimeDelta(entry);
            entry.UpdateTimeDisplay(TimeDisplayFormat, _baseTime);
            PrepareFrameHighlight(entry);

            // 存入分块存储（后台持久化）
            var record = ToTraceRecord(entry);
            _chunkStore.Append(record);

            if (_isStreamingMode && _activeFrameIdSet.Count == 0)
            {
                // 实时流模式：直接追加到 UI 列表，不走 ChunkStore 读取
                StreamAppendToUi(entry);
            }
            else
            {
                // 非流模式：回收 ViewModel，等 RefreshPaging 从 ChunkStore 加载
                ReturnEntryToPool(entry);
            }

            // 仅更新滑条元数据（轻量，不触发 UI 重建）
            UpdateBlockMetadata();
        }

        /// <summary>批量添加Trace条目，减少滚动/裁剪频率</summary>
        public void AddTraceEntries(IReadOnlyList<TraceEntryViewModel> entries)
        {
            if (IsPaused || entries == null || entries.Count == 0) return;

            var records = new List<TraceRecord>(entries.Count);
            foreach (var entry in entries)
            {
                ApplySequenceAndTimeDelta(entry);
                entry.UpdateTimeDisplay(TimeDisplayFormat, _baseTime);
                PrepareFrameHighlight(entry);
                records.Add(ToTraceRecord(entry));
            }

            _chunkStore.AppendRange(records);

            if (_isStreamingMode && _activeFrameIdSet.Count == 0)
            {
                // 实时流模式：批量追加到 UI 列表
                StreamAppendBatchToUi(entries);
            }
            else
            {
                // 非流模式：回收所有 ViewModel
                foreach (var entry in entries)
                {
                    ReturnEntryToPool(entry);
                }
            }

            UpdateBlockMetadata();
        }

        /// <summary>
        /// 实时流模式：直接追加单条 VM 到 TraceEntries 尾部
        /// 超过 PageSize 时移除头部，维持滑动窗口
        /// </summary>
        private void StreamAppendToUi(TraceEntryViewModel entry)
        {
            TraceEntries.Add(entry);

            // 超过 PageSize 时，移除最旧的条目（FIFO 滑动窗口）
            while (TraceEntries.Count > PageSize)
            {
                var removed = TraceEntries[0];
                TraceEntries.RemoveAt(0);
                ReturnEntryToPool(removed);
            }

            // 自动滚动到底部
            if (!UserHasScrolled)
            {
                ScrollToEndAction?.Invoke();
            }
        }

        /// <summary>
        /// 实时流模式：批量追加 VM，先裁剪头部再追加，减少 CollectionChanged 次数
        /// </summary>
        private void StreamAppendBatchToUi(IReadOnlyList<TraceEntryViewModel> entries)
        {
            int incoming = entries.Count;

            if (incoming >= PageSize)
            {
                // 新数据超过一页：回收全部旧的，只保留新数据的最后 PageSize 条
                foreach (var old in TraceEntries)
                {
                    ReturnEntryToPool(old);
                }
                TraceEntries.Clear();

                int skip = incoming - PageSize;
                for (int i = 0; i < incoming; i++)
                {
                    if (i < skip)
                    {
                        ReturnEntryToPool(entries[i]);
                    }
                    else
                    {
                        TraceEntries.Add(entries[i]);
                    }
                }
            }
            else
            {
                // 先移除头部腾出空间，再批量追加
                int overflow = TraceEntries.Count + incoming - PageSize;
                for (int i = 0; i < overflow; i++)
                {
                    if (TraceEntries.Count == 0) break;
                    var removed = TraceEntries[0];
                    TraceEntries.RemoveAt(0);
                    ReturnEntryToPool(removed);
                }

                // 追加所有新条目
                foreach (var entry in entries)
                {
                    TraceEntries.Add(entry);
                }
            }

            // 自动滚动到底部
            if (!UserHasScrolled)
            {
                ScrollToEndAction?.Invoke();
            }
        }

        /// <summary>
        /// 仅更新滑条元数据（块数/最大值/高度），不触发 UI 内容重建
        /// </summary>
        private void UpdateBlockMetadata()
        {
            long total = _chunkStore.TotalCount;
            int blocks = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));

            if (blocks != BlockCount)
            {
                BlockCount = blocks;
                BlockScrollMaximum = Math.Max(0, blocks - 1);
                BlockScrollHeight = Math.Max(80, Math.Min(320, blocks * 18));
            }

            if (_isStreamingMode)
            {
                // 流模式下，块索引始终跟随最新
                CurrentBlockIndex = Math.Max(0, blocks - 1);
                PendingBlockIndex = CurrentBlockIndex;
            }
        }
        // 新增：应用过滤逻辑
        private void ApplyFrameIdFilter()
        {
            // 解析输入的ID，支持逗号分隔，0x前缀或十进制
            var ids = FilterFrameIds.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(id => id.Trim().ToLower())
                .Where(id => !string.IsNullOrEmpty(id))
                .ToList();
            _activeFrameIdSet.Clear();
            foreach (var id in ids)
            {
                // 统一格式：去除0x前缀，转小写
                var norm = id.StartsWith("0x") ? id.Substring(2) : id;
                _activeFrameIdSet.Add(norm);
            }

            // 有过滤条件时退出流模式（需要从 ChunkStore 过滤），无过滤时恢复流模式
            _isStreamingMode = _activeFrameIdSet.Count == 0;
            RefreshPaging(followLatest: _isStreamingMode, resetPending: true);
        }

        // 判断帧ID是否匹配过滤集合
        private bool IsFrameIdMatch(string frameId)
        {
            var id = frameId.Trim().ToLower();
            var norm = id.StartsWith("0x") ? id.Substring(2) : id;
            return _activeFrameIdSet.Contains(norm);
        }

        // TrimTraceEntries 已被 TraceChunkStore 的 LRU 缓存机制替代
        // ChunkStore 自动将旧块溢出到磁盘，内存占用可控

        /// <summary>清空Trace（同时清空历史数据和磁盘缓存）</summary>
        private void ClearTrace()
        {
            foreach (var entry in TraceEntries)
            {
                ReturnEntryToPool(entry);
            }
            TraceEntries.Clear();
            _lastFrameData.Clear();
            _unchangedStreaks.Clear();
            _chunkStore.Clear();
            _activeFrameIdSet.Clear();
            FilterFrameIds = string.Empty;
            _sequenceIndex = 0;
            _lastTimeSeconds = null;
            CurrentBlockIndex = 0;
            PendingBlockIndex = 0;
            _isStreamingMode = true;
            UserHasScrolled = false;
            UpdateBlockMetadata();
        }

        /// <summary>
        /// 按帧ID对比上一包数据，初始化逐字节淡化
        /// </summary>
        private void PrepareFrameHighlight(TraceEntryViewModel entry)
        {
            if (entry.RawData == null || entry.RawData.Length == 0) return;

            _lastFrameData.TryGetValue(entry.FrameId, out var lastData);
            // 维护逐字节未变化计数（只在新帧到来时更新）
            if (!_unchangedStreaks.TryGetValue(entry.FrameId, out var streaks)
                || streaks.Length != entry.RawData.Length)
            {
                streaks = new int[entry.RawData.Length];
                _unchangedStreaks[entry.FrameId] = streaks;
            }

            for (int i = 0; i < entry.RawData.Length; i++)
            {
                bool changed = lastData == null || lastData.Length != entry.RawData.Length || lastData[i] != entry.RawData[i];
                if (changed)
                {
                    streaks[i] = 0;
                }
                else
                {
                    streaks[i] = Math.Min(3, streaks[i] + 1);
                }
            }

            entry.UpdateHighlightWithStreaks(lastData, streaks);
            _lastFrameData[entry.FrameId] = (byte[])entry.RawData.Clone();
        }

        /// <summary>设置序号与时间差（相对时间差）</summary>
        private void ApplySequenceAndTimeDelta(TraceEntryViewModel entry)
        {
            int index = _sequenceIndex++;
            double deltaSeconds = 0.0;
            if (double.TryParse(entry.RawTimeStamp, out var currentSeconds))
            {
                deltaSeconds = _lastTimeSeconds.HasValue
                    ? Math.Abs(currentSeconds - _lastTimeSeconds.Value)
                    : 0.0;
                _lastTimeSeconds = currentSeconds;
            }
            entry.UpdateSequenceInfo(index, deltaSeconds.ToString("F3"));
        }

        /// <summary>拖拽松开时提交块索引</summary>
        public void CommitPendingBlockIndex()
        {
            int target = (int)Math.Round(PendingBlockIndex);
            if (target < 0) target = 0;
            if (target > BlockScrollMaximum) target = BlockScrollMaximum;
            if (target == CurrentBlockIndex) return;

            // 用户手动选择了块 → 退出流模式，从 ChunkStore 加载整页
            _isStreamingMode = false;
            CurrentBlockIndex = target;
            PendingBlockIndex = CurrentBlockIndex;
            RefreshPaging(followLatest: false);
            ScrollToTopAction?.Invoke();
            UserHasScrolled = true;
        }

        private void RefreshPaging(bool followLatest, bool resetPending = false)
        {
            if (!EnsureUi(() => RefreshPaging(followLatest, resetPending)))
            {
                return;
            }

            // 从 ChunkStore 获取过滤后的总数
            long filteredTotal = _chunkStore.GetFilteredCount(
                _activeFrameIdSet.Count > 0 ? _activeFrameIdSet : null!);
            int total = (int)Math.Min(filteredTotal, int.MaxValue);

            int blocks = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
            BlockCount = blocks;
            BlockScrollMaximum = Math.Max(0, blocks - 1);
            BlockScrollHeight = Math.Max(80, Math.Min(320, blocks * 18));

            if (followLatest)
            {
                CurrentBlockIndex = Math.Max(0, blocks - 1);
                PendingBlockIndex = CurrentBlockIndex;
            }

            if (CurrentBlockIndex > blocks - 1)
            {
                CurrentBlockIndex = Math.Max(0, blocks - 1);
            }

            if (resetPending)
            {
                PendingBlockIndex = CurrentBlockIndex;
            }

            int pageStart = CurrentBlockIndex * PageSize;

            // 从 ChunkStore 读取当前页的 TraceRecord
            List<TraceRecord> pageRecords;
            if (_activeFrameIdSet.Count > 0)
            {
                pageRecords = _chunkStore.GetFilteredRange(_activeFrameIdSet, pageStart, PageSize);
            }
            else
            {
                pageRecords = _chunkStore.GetRange(pageStart, PageSize);
            }

            // 回收旧的 ViewModel
            foreach (var old in TraceEntries)
            {
                ReturnEntryToPool(old);
            }
            TraceEntries.Clear();

            // 从 TraceRecord 创建 ViewModel 用于显示
            foreach (var record in pageRecords)
            {
                var vm = CreateViewModelFromRecord(record);
                TraceEntries.Add(vm);
            }

            RecalculateVisibleTimeDelta();

            if (followLatest && !UserHasScrolled)
            {
                ScrollToEndAction?.Invoke();
            }
        }

        private void RecalculateVisibleTimeDelta()
        {
            double? prevSeconds = null;
            foreach (var entry in TraceEntries)
            {
                double delta = 0.0;
                if (double.TryParse(entry.RawTimeStamp, out var currentSeconds))
                {
                    delta = prevSeconds.HasValue
                        ? Math.Abs(currentSeconds - prevSeconds.Value)
                        : 0.0;
                    prevSeconds = currentSeconds;
                }
                entry.UpdateSequenceInfo(entry.Index, delta.ToString("F3"));
            }
        }

        private void UpdateBlockScrollVisibility()
        {
            if (!EnsureUi(UpdateBlockScrollVisibility))
            {
                return;
            }

            bool visible = false;
            if (_mainViewModel != null)
            {
                if (_mainViewModel.DataSourceMode == DataSourceMode.Playback)
                {
                    bool playing = _mainViewModel.SendReplayViewModel?.ReplayViewModel?.IsPlaying ?? false;
                    visible = !playing;
                }
                else
                {
                    visible = !_mainViewModel.IsConnected;
                }
            }

            IsBlockScrollVisible = visible;
        }

        private bool EnsureUi(Action action)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
            {
                return true;
            }

            dispatcher.BeginInvoke(action, DispatcherPriority.Background);
            return false;
        }

        private void OnMainViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.IsConnected)
                || e.PropertyName == nameof(MainViewModel.DataSourceMode))
            {
                UpdateBlockScrollVisibility();

                // 连接时恢复流模式，断开时保持当前模式
                if (_mainViewModel?.IsConnected == true)
                {
                    _isStreamingMode = true;
                    UserHasScrolled = false;
                }
                else
                {
                    // 断开时刷新一次以确保滑条正确
                    RefreshPaging(followLatest: false, resetPending: true);
                }
            }
        }

        private void OnReplayViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "IsPlaying")
            {
                UpdateBlockScrollVisibility();

                bool isPlaying = _mainViewModel?.SendReplayViewModel?.ReplayViewModel?.IsPlaying ?? false;
                if (isPlaying)
                {
                    _isStreamingMode = true;
                    UserHasScrolled = false;
                }
                else
                {
                    RefreshPaging(followLatest: false, resetPending: true);
                }
            }
        }

        /// <summary>切换时间显示格式</summary>
        public void ToggleTimeDisplayFormat()
        {
            TimeDisplayFormat = TimeDisplayFormat switch
            {
                TimeFormat.Relative => TimeFormat.Absolute,
                TimeFormat.Absolute => TimeFormat.Relative,
                _ => TimeFormat.Relative
            };
        }

        /// <summary>滚动到底部（重置智能滚动状态，恢复流模式）</summary>
        private void ScrollToEnd()
        {
            // 恢复流模式：回到最新数据追踪
            _isStreamingMode = true;
            UserHasScrolled = false;

            // 刷新一次以加载最新页
            RefreshPaging(followLatest: true, resetPending: true);

            ScrollToEndAction?.Invoke();
        }

        /// <summary>更新基准时间（用于回放模式）</summary>
        public void UpdateBaseTime(DateTime newBaseTime)
        {
            _baseTime = newBaseTime;
            // 分块虚拟化后，只更新当前显示页的时间格式
            UpdateVisibleTimeDisplays();
        }

        /// <summary>更新所有条目的相对时间（分块虚拟化后已不适用，保留兼容接口）</summary>
        public void UpdateAllRelativeTimes()
        {
            // 分块虚拟化后，TraceRecord 中的 TimeStamp 在写入时已确定
            // 只需刷新当前页显示即可
        }

        /// <summary>更新所有条目的时间显示（分块虚拟化后只刷新当前页）</summary>
        public void UpdateAllTimeDisplays()
        {
            UpdateVisibleTimeDisplays();
        }

        /// <summary>更新当前可见页的时间显示格式</summary>
        private void UpdateVisibleTimeDisplays()
        {
            foreach (var entry in TraceEntries)
            {
                entry.UpdateTimeDisplay(TimeDisplayFormat, _baseTime);
            }
        }

        /// <summary>
        /// 将 TraceEntryViewModel 转换为轻量 TraceRecord（用于持久化存储）
        /// </summary>
        private static TraceRecord ToTraceRecord(TraceEntryViewModel vm)
        {
            double timeSeconds = 0.0;
            if (double.TryParse(vm.RawTimeStamp, out var ts))
            {
                timeSeconds = ts;
            }

            return new TraceRecord
            {
                Index = vm.Index,
                TimeSeconds = timeSeconds,
                TimeStamp = vm.RawTimeStamp,
                FrameId = vm.FrameId,
                Direction = vm.Direction,
                Length = vm.Length,
                Data = vm.Data,
                RawData = vm.RawData?.ToArray(),
            };
        }

        /// <summary>
        /// 从 TraceRecord 创建 TraceEntryViewModel（用于 UI 显示）
        /// 使用对象池减少 GC 压力
        /// </summary>
        private TraceEntryViewModel CreateViewModelFromRecord(TraceRecord record)
        {
            var model = new TraceEntry
            {
                Index = record.Index,
                TimeStamp = record.TimeStamp,
                FrameId = record.FrameId,
                Direction = record.Direction,
                Length = record.Length,
                Data = record.Data,
                RawData = record.RawData,
            };

            var vm = CreateTraceEntryViewModel(model);
            vm.UpdateSequenceInfo(record.Index, "0.000");
            vm.UpdateTimeDisplay(TimeDisplayFormat, _baseTime);

            // 恢复高亮效果（从 lastFrameData 重建）
            if (record.RawData != null && record.RawData.Length > 0)
            {
                _lastFrameData.TryGetValue(record.FrameId, out var lastData);
                if (!_unchangedStreaks.TryGetValue(record.FrameId, out var streaks)
                    || streaks.Length != record.RawData.Length)
                {
                    // 对于从磁盘加载的历史数据，默认最低亮度
                    streaks = new int[record.RawData.Length];
                    for (int i = 0; i < streaks.Length; i++) streaks[i] = 3;
                }
                vm.UpdateHighlightWithStreaks(lastData, streaks);
            }

            return vm;
        }

        /// <summary>释放 ChunkStore 资源（清理临时文件）</summary>
        public void Dispose()
        {
            _chunkStore.Dispose();
        }

        /// <summary>高亮褪色定时器回调</summary>
        private void OnHighlightFadeTimerTick(object? sender, EventArgs e)
        {
            // 已禁用定时褪色，仅保留占位

            // 如果没有活跃的高亮效果，可以考虑停止定时器以节省资源
            // 但为了简单起见，保持定时器一直运行
        }
    }
}
