using serial_scope_wpf.Helpers;
using serial_scope_wpf.Models;
using serial_scope_wpf.Services;
using serial_scope_wpf.ViewModels.Base;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using System.IO;
using System.Text;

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
        private const int PageSize = 200;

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

        // P3：RingObservableCollection — 替代 ObservableCollection，头部淘汰 O(1)，追加 O(1)
        private readonly RingObservableCollection<TraceEntryViewModel> _ringEntries;

        /// <summary>对外暴露，WPF ItemsControl 可直接绑定（实现了 INotifyCollectionChanged）</summary>
        public RingObservableCollection<TraceEntryViewModel> TraceEntries => _ringEntries;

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

        // ── P0：极简异步写入器（串口线程仅入队，不阻塞）──
        private readonly TraceFrameWriter _frameWriter = new();

        // ── P1：MMF + 高效索引存储（替代旧 TraceChunkStore）──
        private readonly MmfTraceStore _mmfStore = new();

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
        
        // ── 分页命令与状态 ──
        public int CurrentPage => _currentBlockIndex + 1;
        public int TotalPages => _blockCount == 0 ? 1 : _blockCount;
        public bool IsNotLatestPage => !_isStreamingMode && _currentBlockIndex < _blockScrollMaximum;
        public bool IsNotFirstPage => (_isStreamingMode && _blockCount > 1) || (!_isStreamingMode && _currentBlockIndex > 0);

        public RelayCommand GoPreviousPageCommand { get; }
        public RelayCommand GoNextPageCommand { get; }
        public RelayCommand GoLatestPageCommand { get; }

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

        // --- 虚拟化与文件缓存机制 (移植测试工程) ---
        private string? _tempFilePath;
        private FileStream? _tempWriteFs;
        private readonly List<long> _lineOffsets = new() { 0 }; // 缓存每行的起始字节位置
        private readonly object _fileLock = new();
        
        private int _totalLines = 0;
        private int _lastNotifiedCount = 0;
        private VirtualLogList? _virtualList;
        public VirtualLogList? VirtualList => _virtualList;

        private void InitTempFile()
        {
            _tempFilePath = Path.GetTempFileName();
            _tempWriteFs = new FileStream(_tempFilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
            _lineOffsets.Clear();
            _lineOffsets.Add(0);
            _totalLines = 0;
            _lastNotifiedCount = 0;
            
            _virtualList = new VirtualLogList(_tempWriteFs!, _lineOffsets, _fileLock);
            OnPropertyChanged(nameof(VirtualList));
        }

        private void CleanupTempFile()
        {
            lock (_fileLock)
            {
                if (_tempWriteFs != null)
                {
                    _tempWriteFs.Dispose();
                    _tempWriteFs = null;
                }
            }
            if (_tempFilePath != null && File.Exists(_tempFilePath))
            {
                try { File.Delete(_tempFilePath); } catch { }
            }
        }

        public TraceViewModel(DateTime baseTime)
        {
            InitTempFile();

            // P3：初始化环形集合，容量 = PageSize（流模式下最多显示 PageSize 条）
            _ringEntries = new RingObservableCollection<TraceEntryViewModel>(PageSize);
            // P3 修复内存泄漏：Ring 满时被淘汰的 VM 必须归还对象池，否则每条都是新 new
            _ringEntries.ItemEvicted += ReturnEntryToPool;
            _lastFrameData = new Dictionary<string, byte[]>();
            _unchangedStreaks = new Dictionary<string, int[]>();
            _baseTime = baseTime;

            // P1：将 MmfStore 绑定到 Writer（实时串口模式：共享同一份索引）
            _mmfStore.AttachWriter(_frameWriter);

            ClearCommand = new RelayCommand(_ => ClearTrace());
            // 由主控统一控制暂停/恢复（不再保留本地回退）
            TogglePauseCommand = new RelayCommand(_ =>
            {
                MainViewModel!.TogglePauseAllCommand.Execute(null);
            });
            ToggleTimeDisplayModeCommand = new RelayCommand(_ => ToggleTimeDisplayFormat());
            ScrollToEndCommand = new RelayCommand(_ => ScrollToEnd());
            ApplyFilterCommand = new RelayCommand(_ => ApplyFrameIdFilter());
            
            GoPreviousPageCommand = new RelayCommand(_ => GoPreviousPage(), _ => IsNotFirstPage);
            GoNextPageCommand = new RelayCommand(_ => GoNextPage(), _ => IsNotLatestPage);
            GoLatestPageCommand = new RelayCommand(_ => GoLatestPage(), _ => !_isStreamingMode);

            // 高亮褪色定时器（每100ms更新一次）
            _highlightFadeTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(100)
            };
            // 禁用定时褪色：只在新数据到来时更新褪色状态
            // _highlightFadeTimer.Tick += OnHighlightFadeTimerTick;
            // _highlightFadeTimer.Start();

#if DEBUG
            // ── 内存诊断定时器（DEBUG 模式，每5秒输出一次到 VS Output 窗口）──
            var _diagTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _diagTimer.Tick += (_, _) => DumpMemoryDiagnostics();
            _diagTimer.Start();
#endif

            UpdateBlockScrollVisibility();
            RefreshPaging(followLatest: true, resetPending: true);
        }

        /// <summary>
        /// 设置日志文件路径（连接串口时调用）
        /// Writer 切换文件并开始写入；MmfStore 同步打开 MMF 以便历史查阅
        /// </summary>
        public void SetLogFilePath(string filePath)
        {
            // P0：Writer 切换文件（异步，通过队列哨兵发送）
            _frameWriter.SetFilePath(filePath);
            // P1：延迟一小会儿后打开 MMF（等 Writer 实际创建文件）
            // 用 Task.Delay 避免竞争（文件可能尚未被 Writer 创建）
            Task.Delay(200).ContinueWith(_ =>
            {
                _mmfStore.OpenMmfForLiveFile(filePath);
            });
            DebugLog.WriteLine($"[TraceViewModel] 日志文件路径已设置: {filePath}");
        }

        /// <summary>
        /// 打开回放日志文件（异步建索引，UI 实时显示进度）
        /// 完成后可通过 BlockScrollBar 跳转到任意时间段
        /// </summary>
        public async Task OpenReplayLogAsync(
            string filePath,
            Action<double>? progressCallback = null,
            CancellationToken ct = default)
        {
            // 回放模式：MmfStore 自建索引，不再依赖 Writer
            _mmfStore.Clear();
            _isStreamingMode = false;
            UserHasScrolled = false;

            await _mmfStore.OpenFileAsync(filePath, progress =>
            {
                // 每批索引构建完后更新滑条元数据
                long total = _mmfStore.GetTotalCount();
                int blocks = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
                Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    BlockCount = blocks;
                    BlockScrollMaximum = Math.Max(0, blocks - 1);
                    BlockScrollHeight = Math.Max(80, Math.Min(320, blocks * 18));
                    progressCallback?.Invoke(progress);
                });
            }, ct).ConfigureAwait(false);

            // 索引完成后刷新显示最新页
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                RefreshPaging(followLatest: true, resetPending: true);
            });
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

            // P0：仅入队（< 1μs，不阻塞串口线程）；后台写入器负责异步落盘并建索引
            var record = ToTraceRecord(entry);
            _frameWriter.Enqueue(record);

            if (_isStreamingMode && _activeFrameIdSet.Count == 0)
            {
                // 实时流模式：直接追加到 UI 列表，不走 MmfStore 读取
                StreamAppendToUi(entry);
            }
            else
            {
                // 非流模式：回收 ViewModel，等 RefreshPaging 从 MmfStore 加载
                ReturnEntryToPool(entry);
            }

            // 仅更新滑条元数据（轻量，不触发 UI 重建）
            UpdateBlockMetadata();
        }

        /// <summary>批量添加Trace条目，减少滚动/裁剪频率</summary>
        public void AddTraceEntries(IReadOnlyList<TraceEntryViewModel> entries)
        {
            if (IsPaused || entries == null || entries.Count == 0) return;

            int localAdded = 0;
            foreach (var entry in entries)
            {
                ApplySequenceAndTimeDelta(entry);
                entry.UpdateTimeDisplay(TimeDisplayFormat, _baseTime);
                PrepareFrameHighlight(entry);
                
                /* 临时注释掉原有的 MmfTraceStore 写入流，排除干扰
                // P0：逐条入队（非阻塞），后台批量写入
                _frameWriter.Enqueue(ToTraceRecord(entry));
                */
                
                // 将日志行转成字符串并写入临时文件，同时记录偏移量
                // Format: Index\tTimeDelta\tTimeStamp\tFrameId\tDirection\tLength\tData
                lock (_fileLock)
                {
                    if (_tempWriteFs != null)
                    {
                        var frameText = $"{entry.Index}\t{entry.TimeDelta}\t{entry.TimeStamp}\t{entry.FrameId}\t{entry.Direction}\t{entry.Length}\t{entry.Data}\n";
                        _tempWriteFs.Seek(0, SeekOrigin.End);
                        var bytes = Encoding.UTF8.GetBytes(frameText);
                        _tempWriteFs.Write(bytes, 0, bytes.Length);
                        _lineOffsets.Add(_tempWriteFs.Position);
                        _totalLines++;
                        localAdded++;
                    }
                }
            }
            
            lock (_fileLock)
            {
                if (_tempWriteFs != null)
                {
                    _tempWriteFs.Flush();
                }
            }

            // 触发 Virtual List 增加通知
            if (localAdded > 0 && _virtualList != null)
            {
                _virtualList.NotifyItemsAdded(_lastNotifiedCount, localAdded);
                _lastNotifiedCount = _totalLines;
                
                // 自动滚动控制
                if (UserHasScrolled == false && (DateTime.Now - _lastScrollTime).TotalMilliseconds > 66)
                {
                    _lastScrollTime = DateTime.Now;
                    ScrollToEndAction?.Invoke();
                }
            }

            /* 临时注释掉原有 UI 追加逻辑，测试 VirtualLogList 的绝对稳定性
            if (_isStreamingMode && _activeFrameIdSet.Count == 0)
            {
                // 实时流模式：批量追加到 UI 列表
                StreamAppendBatchToUi(entries);
            }
            */

            // 非流模式或测试模式：回收所有 ViewModel，防止池耗尽
            foreach (var entry in entries)
            {
                ReturnEntryToPool(entry);
            }

            UpdateBlockMetadata();
        }

        private DateTime _lastScrollTime = DateTime.MinValue;

        /// <summary>
        /// 实时流模式：直接追加单条 VM 到 TraceEntries 尾部
        /// RingObservableCollection 超容量时自动淘汰头部（O(1)），无需手动 RemoveAt(0)
        /// </summary>
        private void StreamAppendToUi(TraceEntryViewModel entry)
        {
            // P3：Ring 满时自动覆盖最旧元素，不再需要手动 while(Count > PageSize) RemoveAt(0)
            TraceEntries.Add(entry);

            // 自动滚动到底部 - 使用时间限制频率（不超过15 FPS），防止到1000条时因为 Count%10 恒成立导致死锁死卡
            if (!UserHasScrolled && (DateTime.Now - _lastScrollTime).TotalMilliseconds > 66)
            {
                _lastScrollTime = DateTime.Now;
                ScrollToEndAction?.Invoke();
            }
        }

        /// <summary>
        /// 实时流模式：批量追加 VM。
        ///
        /// Fix 9（最终方案）：Ring 未满时正常 Add；Ring 已满时调 RecycleOldest，
        /// 用 AbsorbFrom 把新 entry 的全部状态原地转移到最古 VM，
        /// 然后把 entry 归还 Pool。RecycleOldest 不发任何 CollectionChanged，
        /// AbsorbFrom 内部通过 PropertyChanged 刷新各绑定列，彻底消灭 Reset/Remove+Add 分配。
        ///
        /// Ring 未满批（全部追加）：发一次 Add 通知（WPF 只追加新行）
        /// Ring 已满批（有淘汰）：  零 CollectionChanged，~N 条 PropertyChanged（仅可见行有实际绑定）
        /// </summary>
        private void StreamAppendBatchToUi(IReadOnlyList<TraceEntryViewModel> entries)
        {
            foreach (var entry in entries)
            {
                if (TraceEntries.Count < TraceEntries.Capacity)
                {
                    // Ring 未满：正常追加（Add 内部发 Add 通知）
                    TraceEntries.Add(entry);
                }
                else
                {
                    // Ring 已满：零分配原地复用最古 VM
                    // RecycleOldest 取出逻辑头部 VM，调用 AbsorbFrom 将 entry 数据转入，
                    // head 前移后旧槽成为逻辑末尾（环形天然正确）。
                    // 全程无 CollectionChanged，由 AbsorbFrom 内的 PropertyChanged 刷新 UI。
                    TraceEntries.RecycleOldest(oldVm =>
                    {
                        oldVm.AbsorbFrom(entry);
                    });
                    // entry 的数据已被 oldVm 接管，归还 entry 到 Pool
                    ReturnEntryToPool(entry);
                }
            }

            // 自动滚动到底部 - 增加高频时间限制过滤
            if (!UserHasScrolled && (DateTime.Now - _lastScrollTime).TotalMilliseconds > 66)
            {
                _lastScrollTime = DateTime.Now;
                ScrollToEndAction?.Invoke();
            }
        }

        /// <summary>
        /// 仅更新滑条元数据（块数/最大值/高度），不触发 UI 内容重建
        /// P0：从 Writer 读取已入队帧数（O(1)，无锁）
        /// </summary>
        private void UpdateBlockMetadata()
        {
            long total = _frameWriter.TotalFramesWritten;
            int blocks = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));

            if (blocks != BlockCount)
            {
                BlockCount = blocks;
                BlockScrollMaximum = Math.Max(0, blocks - 1);
                BlockScrollHeight = Math.Max(80, Math.Min(320, blocks * 18));
                
                if (_isStreamingMode)
                {
                    CurrentBlockIndex = Math.Max(0, blocks - 1);
                    PendingBlockIndex = CurrentBlockIndex;
                }
                
                NotifyPaginationChanged();
            }
            else if (_isStreamingMode)
            {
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

        // TrimTraceEntries 已被 MmfTraceStore 的 LRU 页缓存机制替代
        // MmfStore 通过 MMF + 内存索引管理大量历史帧，内存占用可控

        /// <summary>清空Trace（同时清空历史数据和磁盘缓存）</summary>
        private void ClearTrace()
        {
            /* 临时注释旧版清空逻辑
            // TraceEntries.Clear() 内部会自动触发 ItemEvicted 回收所有元素
            TraceEntries.Clear();
            _lastFrameData.Clear();
            _unchangedStreaks.Clear();
            // P0：清空 Writer 队列和索引；P1：清空 MMF Store 缓存
            _frameWriter.Clear();
            _mmfStore.Clear();
            */
            
            _lastFrameData.Clear();
            _unchangedStreaks.Clear();
            
            CleanupTempFile();
            InitTempFile();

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
        /// Fix 5：_lastFrameData 直接保存 RawData 引用，不再 Clone（RawData 来自串口帧，不会被修改）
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
                    streaks[i] = 0;
                else
                    streaks[i] = Math.Min(3, streaks[i] + 1);
            }

            entry.UpdateHighlightWithStreaks(lastData, streaks);
            // Fix 5：直接引用，不再 Clone（byte[] 来自串口帧，生命周期由 TraceEntry 持有）
            _lastFrameData[entry.FrameId] = entry.RawData;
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

        // ── 分页导航操作 ──
        private void GoPreviousPage()
        {
            if (_isStreamingMode)
            {
                _isStreamingMode = false;
                CurrentBlockIndex = Math.Max(0, BlockCount - 2); // 倒数第二页
            }
            else if (CurrentBlockIndex > 0)
            {
                CurrentBlockIndex--;
            }
            PendingBlockIndex = CurrentBlockIndex;
            RefreshPaging(followLatest: false);
            ScrollToTopAction?.Invoke();
        }

        private void GoNextPage()
        {
            if (_isStreamingMode || CurrentBlockIndex >= BlockScrollMaximum) return;
            
            CurrentBlockIndex++;
            PendingBlockIndex = CurrentBlockIndex;
            
            if (CurrentBlockIndex >= BlockScrollMaximum)
            {
                GoLatestPage();
                return;
            }
            
            RefreshPaging(followLatest: false);
            ScrollToTopAction?.Invoke();
        }

        private void GoLatestPage()
        {
            _isStreamingMode = true;
            CurrentBlockIndex = BlockScrollMaximum;
            PendingBlockIndex = CurrentBlockIndex;
            RefreshPaging(followLatest: true, resetPending: true);
            ScrollToEndAction?.Invoke();
            UserHasScrolled = false;
        }

        private void NotifyPaginationChanged()
        {
            OnPropertyChanged(nameof(CurrentPage));
            OnPropertyChanged(nameof(TotalPages));
            OnPropertyChanged(nameof(IsNotLatestPage));
            OnPropertyChanged(nameof(IsNotFirstPage));
            GoPreviousPageCommand?.RaiseCanExecuteChanged();
            GoNextPageCommand?.RaiseCanExecuteChanged();
            GoLatestPageCommand?.RaiseCanExecuteChanged();
        }

        private void RefreshPaging(bool followLatest, bool resetPending = false)
        {
            if (!EnsureUi(() => RefreshPaging(followLatest, resetPending)))
            {
                return;
            }

            // P1：从 MmfStore 获取过滤后的总数（索引扫描，支持 hash 快速预过滤）
            long filteredTotal = _mmfStore.GetFilteredCount(
                _activeFrameIdSet.Count > 0 ? _activeFrameIdSet : null);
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

            NotifyPaginationChanged(); // 同步更新UI属性

            int pageStart = CurrentBlockIndex * PageSize;

            // P1：从 MmfStore 读取当前页的 TraceRecord（MMF 按需加载物理页）
            List<TraceRecord> pageRecords;
            if (_activeFrameIdSet.Count > 0)
            {
                pageRecords = _mmfStore.GetFilteredRange(_activeFrameIdSet, pageStart, PageSize);
            }
            else
            {
                pageRecords = _mmfStore.GetRange(pageStart, PageSize);
            }

            // TraceEntries.Clear() 内部会自动触发 ItemEvicted 回收所有元素
            TraceEntries.Clear();

            // P3：从 TraceRecord 批量创建 ViewModel，一次 AddRange = 一次 Reset 通知
            var newVms = new List<TraceEntryViewModel>(pageRecords.Count);
            foreach (var record in pageRecords)
            {
                newVms.Add(CreateViewModelFromRecord(record));
            }

            // 临时使用系统原生的调度器延迟执行 AddRange 操作，避免触发WPF的集合更新冲突
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                if (newVms.Count > 0)
                {
                    TraceEntries.AddRange(newVms);
                    RecalculateVisibleTimeDelta();
                }
  
                if (followLatest && !UserHasScrolled)
                {
                    ScrollToEndAction?.Invoke();
                }
            }, DispatcherPriority.Normal);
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

                // 连接时恢复流模式，断开时保持当前数据可见，不再强行刷新为空
                if (_mainViewModel?.IsConnected == true)
                {
                    _isStreamingMode = true;
                    UserHasScrolled = false;
                }
                else if (e.PropertyName == nameof(MainViewModel.DataSourceMode))
                {
                    // 只有在数据源模式切换时（如串口切回放）才需要重置刷新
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
        /// Fix 2：RawData 直接引用，不再 ToArray() 克隆（写入器不修改数组，安全）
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
                RawData = vm.RawData,           // Fix 2：直接引用，消除 byte[] 二次克隆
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

        /// <summary>释放资源（Writer 刷写剩余帧，MmfStore 关闭 MMF）</summary>
        public void Dispose()
        {
            // 取消 ItemEvicted 订阅，防止 Ring 持有 TraceViewModel 强引用
            _ringEntries.ItemEvicted -= ReturnEntryToPool;
            _highlightFadeTimer.Stop();
            _frameWriter.Dispose();
            _mmfStore.Dispose();
            CleanupTempFile();
        }

#if DEBUG
        /// <summary>
        /// 内存诊断快照（每5秒在 DEBUG 模式下输出到 VS Output 窗口）
        /// 观察指标：
        ///   GC Heap    — 托管堆总大小，持续增长说明有对象未被回收
        ///   Gen0/1/2   — GC 各代收集次数，Gen2 频繁增长说明长生命周期对象过多
        ///   UI rows    — TraceEntries 当前条数（应 ≤ PageSize=1000）
        ///   WriterQ    — TraceFrameWriter 队列积压（应接近 0，>1000 说明写盘跟不上）
        ///   WriterIdx  — 已建索引条数（=已写磁盘帧数）
        ///   MmfPages   — MmfStore LRU 页缓存数（应 ≤ 50）
        ///   Pool       — TraceEntryViewModel 对象池大小（应 ≤ MaxEntryPoolSize=5000）
        ///   DataDict   — lastFrameData 字典条目数（= 不同帧ID数，正常应很小）
        /// 内存优化 Fix 已全部生效：
        ///   Fix 1: TraceRecord → struct（消除每帧 280B 堆分配）
        ///   Fix 2: ToTraceRecord 不再 ToArray() 克隆 byte[]
        ///   Fix 3: FlushTraceQueue 复用 _flushBatch，不再每 50ms new List
        ///   Fix 4: TraceEntry → struct（消除每帧 new 堆对象）
        /// 预期效果：GC 平稳，Gen0 大幅下降，Pool 活跃复用（>100）
        /// </summary>
        private void DumpMemoryDiagnostics()
        {
            long gcHeapMb = GC.GetTotalMemory(forceFullCollection: false) / 1024 / 1024;
            int gen0 = GC.CollectionCount(0);
            int gen1 = GC.CollectionCount(1);
            int gen2 = GC.CollectionCount(2);
            int uiRows = _ringEntries.Count;
            int writerQ = _frameWriter.QueueDepth;
            int writerIdx = _frameWriter.IndexCount;
            int mmfPages = _mmfStore.PageCacheCount;
            int pool;
            lock (_entryPoolLock) { pool = _entryPool.Count; }
            int dataDict = _lastFrameData.Count;

            System.Diagnostics.Debug.WriteLine(
                $"[MemDiag] {DateTime.Now:HH:mm:ss} | " +
                $"GC={gcHeapMb}MB | " +
                $"Gen0={gen0} Gen1={gen1} Gen2={gen2} | " +
                $"UI rows={uiRows}/{PageSize} | " +
                $"WriterQ={writerQ} WriterIdx={writerIdx} | " +
                $"MmfPages={mmfPages}/50 | " +
                $"Pool={pool}/{MaxEntryPoolSize} | " +
                $"DataDict={dataDict}");
        }
#endif

        /// <summary>高亮褪色定时器回调</summary>
        private void OnHighlightFadeTimerTick(object? sender, EventArgs e)
        {
            // 已禁用定时褪色，仅保留占位

            // 如果没有活跃的高亮效果，可以考虑停止定时器以节省资源
            // 但为了简单起见，保持定时器一直运行
        }
    }
}
