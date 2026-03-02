using serial_scope_wpf.Models;
using serial_scope_wpf.ViewModels.Base;
using System.Collections.ObjectModel;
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
    public sealed class TraceViewModel : ObservableObject, IClearable, ITimeDisplayProvider
    {
        private const int MaxTraceEntries = 5_000;
        private const int TraceTrimBatch = 200;
        private const int MaxEntryPoolSize = 5_000;

        private bool _isPaused;
        private TimeFormat _timeDisplayFormat = TimeFormat.Relative;
        private readonly DispatcherTimer _highlightFadeTimer;
        private readonly Dictionary<string, byte[]> _lastFrameData; // 按帧ID存储上次数据
    private readonly Dictionary<string, int[]> _unchangedStreaks; // 按帧ID存储逐字节未变化次数
        private DateTime _baseTime; // 系统时间基准时间
        private readonly Stack<TraceEntryViewModel> _entryPool = new Stack<TraceEntryViewModel>();
        private readonly object _entryPoolLock = new object();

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

        // 原始未过滤条目（用于恢复）
        private List<TraceEntryViewModel> _allEntries = new List<TraceEntryViewModel>();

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

        /// <summary>主ViewModel引用，用于数据源模式切换</summary>
        public MainViewModel? MainViewModel { get; set; }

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

            // 设置时间显示格式
            entry.UpdateTimeDisplay(TimeDisplayFormat, _baseTime);
            // 按帧ID与上一包数据比较，初始化逐字节淡化
            PrepareFrameHighlight(entry);

            // 新增：存储到全量列表
            _allEntries.Add(entry);
            // 判断是否需要过滤
            if (_activeFrameIdSet.Count == 0 || IsFrameIdMatch(entry.FrameId))
                TraceEntries.Add(entry);

            // 超过上限时，批量移除最旧记录，避免内存持续增长
            TrimTraceEntries();

            // 自动滚动：用户未手动滚动时，始终滚动到底部
            if (!UserHasScrolled)
            {
                ScrollToEndAction?.Invoke();
            }
        }

        /// <summary>批量添加Trace条目，减少滚动/裁剪频率</summary>
        public void AddTraceEntries(IReadOnlyList<TraceEntryViewModel> entries)
        {
            if (IsPaused || entries == null || entries.Count == 0) return;

            foreach (var entry in entries)
            {
                entry.UpdateTimeDisplay(TimeDisplayFormat, _baseTime);
                PrepareFrameHighlight(entry);
                _allEntries.Add(entry);
                if (_activeFrameIdSet.Count == 0 || IsFrameIdMatch(entry.FrameId))
                    TraceEntries.Add(entry);
            }

            TrimTraceEntries();

            if (!UserHasScrolled)
            {
                ScrollToEndAction?.Invoke();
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
            // 重新过滤显示
            TraceEntries.Clear();
            foreach (var entry in _allEntries)
            {
                if (_activeFrameIdSet.Count == 0 || IsFrameIdMatch(entry.FrameId))
                    TraceEntries.Add(entry);
            }
        }

        // 判断帧ID是否匹配过滤集合
        private bool IsFrameIdMatch(string frameId)
        {
            var id = frameId.Trim().ToLower();
            var norm = id.StartsWith("0x") ? id.Substring(2) : id;
            return _activeFrameIdSet.Contains(norm);
        }

        private void TrimTraceEntries()
        {
            // 优先限制全量列表，避免内存无限增长
            if (_allEntries.Count > MaxTraceEntries)
            {
                int removeAllCount = _allEntries.Count - MaxTraceEntries;
                for (int i = 0; i < removeAllCount; i++)
                {
                    var removed = _allEntries[0];
                    _allEntries.RemoveAt(0);
                    if (TraceEntries.Contains(removed))
                    {
                        TraceEntries.Remove(removed);
                    }
                    ReturnEntryToPool(removed);
                }
            }

            if (TraceEntries.Count <= MaxTraceEntries) return;

            int removeCount = TraceEntries.Count - MaxTraceEntries;
            if (removeCount < TraceTrimBatch)
            {
                removeCount = TraceTrimBatch;
            }

            if (removeCount > TraceEntries.Count)
            {
                removeCount = TraceEntries.Count;
            }

            for (int i = 0; i < removeCount; i++)
            {
                var removed = TraceEntries[0];
                TraceEntries.RemoveAt(0);
                _allEntries.Remove(removed);
                ReturnEntryToPool(removed);
            }
        }

        /// <summary>清空Trace（同时清空历史数据）</summary>
        private void ClearTrace()
        {
            foreach (var entry in TraceEntries)
            {
                ReturnEntryToPool(entry);
            }
            TraceEntries.Clear();
            _lastFrameData.Clear();
            _unchangedStreaks.Clear();
            _allEntries.Clear();
            _activeFrameIdSet.Clear();
            FilterFrameIds = string.Empty;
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

        /// <summary>滚动到底部（重置智能滚动状态）</summary>
        private void ScrollToEnd()
        {
            ScrollToEndAction?.Invoke();
            // 重置用户滚动状态，恢复自动滚动
            UserHasScrolled = false;
        }

        /// <summary>更新基准时间（用于回放模式）</summary>
        public void UpdateBaseTime(DateTime newBaseTime)
        {
            _baseTime = newBaseTime;
            UpdateAllRelativeTimes(); // 先更新相对时间
            UpdateAllTimeDisplays(); // 再更新显示格式
        }

        /// <summary>更新所有条目的相对时间</summary>
        public void UpdateAllRelativeTimes()
        {
            for (int i = 0; i < TraceEntries.Count; i++)
            {
                var entry = TraceEntries[i];
                // 计算从基准时间开始的相对秒数
                double relativeSeconds = (entry.RawData != null && entry.RawData.Length >= 8)
                    ? BitConverter.ToDouble(entry.RawData, 0) // 如果有存储的时间戳数据
                    : i * 0.1; // 简单估算，否则使用索引乘以0.1秒
                entry.UpdateRelativeTime(relativeSeconds);
            }
        }

        /// <summary>更新所有条目的时间显示</summary>
        public void UpdateAllTimeDisplays()
        {
            foreach (var entry in TraceEntries)
            {
                entry.UpdateTimeDisplay(TimeDisplayFormat, _baseTime);
            }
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
