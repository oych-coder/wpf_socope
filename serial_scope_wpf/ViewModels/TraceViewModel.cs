using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows.Threading;
using serial_scope_wpf.ViewModels.Base;
using serial_scope_wpf.Services;
using serial_scope_wpf.Models;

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

    private bool _isAutoScroll = true;
        private bool _isPaused;
        private TimeFormat _timeDisplayFormat = TimeFormat.Relative;
        private readonly DispatcherTimer _highlightFadeTimer;
        private readonly Dictionary<string, byte[]> _lastFrameData; // 按帧ID存储上次数据
        private DateTime _baseTime; // 系统时间基准时间
        private readonly ILogFileService _logFileService;
    private readonly Stack<TraceEntryViewModel> _entryPool = new Stack<TraceEntryViewModel>();
    private readonly object _entryPoolLock = new object();

    // ── 智能滚动状态 ──
    private bool _userHasScrolled = false;  // 用户是否手动滚动过
    private bool _isNearBottom = true;      // 当前是否在底部附近
    private DateTime _lastAutoScrollTime = DateTime.MinValue;
    private int _pendingAutoScrollCount = 0;
    private const int AutoScrollMinIntervalMs = 100;
    private const int AutoScrollMinBatch = 20;

        public ObservableCollection<TraceEntryViewModel> TraceEntries { get; }

        /// <summary>是否自动滚动到最新条目</summary>
        public bool IsAutoScroll
        {
            get => _isAutoScroll;
            set => SetProperty(ref _isAutoScroll, value);
        }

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

        /// <summary>当前是否在底部附近（智能滚动状态）</summary>
        public bool IsNearBottom
        {
            get => _isNearBottom;
            set => SetProperty(ref _isNearBottom, value);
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

        public TraceViewModel(ObservableCollection<TraceEntryViewModel> traceEntries, DateTime baseTime, ILogFileService logFileService)
        {
            TraceEntries = traceEntries;
            _lastFrameData = new Dictionary<string, byte[]>();
            _baseTime = baseTime;
            _logFileService = logFileService ?? throw new ArgumentNullException(nameof(logFileService));

            ClearCommand = new RelayCommand(_ => ClearTrace());
            // 由主控统一控制暂停/恢复（不再保留本地回退）
            TogglePauseCommand = new RelayCommand(_ =>
            {
                MainViewModel!.TogglePauseAllCommand.Execute(null);
            });
            ToggleTimeDisplayModeCommand = new RelayCommand(_ => ToggleTimeDisplayFormat());
            ScrollToEndCommand = new RelayCommand(_ => ScrollToEnd());
            // 高亮褪色定时器（每100ms更新一次）
            _highlightFadeTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(100)
            };
            // 临时关闭高亮褪色计时器，排查Trace刷新停顿问题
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

            // 临时关闭高亮逻辑，降低UI刷新开销

            // 设置时间显示格式
            entry.UpdateTimeDisplay(TimeDisplayFormat, _baseTime);

            TraceEntries.Add(entry);

            // 超过上限时，批量移除最旧记录，避免内存持续增长
            TrimTraceEntries();

            // 智能自动滚动：只有在自动滚动启用且用户没有手动滚动过的情况下才滚动
            if (IsAutoScroll && !UserHasScrolled)
            {
                TryAutoScroll(1);
            }
        }

        /// <summary>批量添加Trace条目，减少滚动/裁剪频率</summary>
        public void AddTraceEntries(IReadOnlyList<TraceEntryViewModel> entries)
        {
            if (IsPaused || entries == null || entries.Count == 0) return;

            foreach (var entry in entries)
            {
                // 临时关闭高亮逻辑，降低UI刷新开销

                entry.UpdateTimeDisplay(TimeDisplayFormat, _baseTime);
                TraceEntries.Add(entry);
            }

            TrimTraceEntries();

            if (IsAutoScroll && !UserHasScrolled)
            {
                TryAutoScroll(entries.Count);
            }
        }

        /// <summary>
        /// 自动滚动节流：按时间间隔或累计条数触发滚动，降低ScrollIntoView频率
        /// </summary>
        private void TryAutoScroll(int addedCount)
        {
            if (ScrollToEndAction == null)
            {
                return;
            }

            _pendingAutoScrollCount += addedCount;
            var now = DateTime.UtcNow;
            var elapsedMs = (now - _lastAutoScrollTime).TotalMilliseconds;

            if (_pendingAutoScrollCount >= AutoScrollMinBatch || elapsedMs >= AutoScrollMinIntervalMs)
            {
                _pendingAutoScrollCount = 0;
                _lastAutoScrollTime = now;
                ScrollToEndAction.Invoke();
            }
        }

        private void TrimTraceEntries()
        {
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
            IsNearBottom = true;
            _pendingAutoScrollCount = 0;
            _lastAutoScrollTime = DateTime.UtcNow;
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
            foreach (var entry in TraceEntries)
            {
                entry.UpdateHighlightOpacity();
            }

            // 如果没有活跃的高亮效果，可以考虑停止定时器以节省资源
            // 但为了简单起见，保持定时器一直运行
        }
    }
}
