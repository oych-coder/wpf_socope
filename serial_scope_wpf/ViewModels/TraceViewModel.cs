using serial_scope_wpf.Helpers;
using serial_scope_wpf.Models;
using serial_scope_wpf.Services;
using serial_scope_wpf.ViewModels.Base;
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
        private bool _isPaused;
        private TimeFormat _timeDisplayFormat = TimeFormat.Relative;
        
        private DateTime _baseTime; // 系统时间基准时间
        private int _sequenceIndex;
        private double? _lastTimeSeconds;

        // ── 智能滚动状态 ──
        private bool _userHasScrolled = false;  // 用户是否手动滚动过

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

        /// <summary>Trace 方向列标题（单串口="方向"，双串口="通道"）</summary>
        private string _directionColumnHeader = "方向";
        public string DirectionColumnHeader
        {
            get => _directionColumnHeader;
            set => SetProperty(ref _directionColumnHeader, value);
        }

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
            }
        }

        // --- 虚拟化与文件缓存机制 ---
        private string? _tempFilePath;
        private FileStream? _tempWriteFs;
        private StreamWriter? _cachedWriter; // 缓存 StreamWriter，避免每批重复分配 65KB 内部缓冲区
        private byte[]? _scanBuffer; // 缓存行偏移扫描缓冲区，避免每批重复分配
        private const int ScanBufferSize = 65536;
        // 预分配容量，避免 List<long> 反复扩容导致 LOH 碎片
        // 500K × 8B = 4MB 的 long[] 超过 85KB LOH 阈值，扩容时旧数组无法紧凑回收
        private const int LineOffsetsInitialCapacity = 600_000;
        private readonly List<long> _lineOffsets = new(LineOffsetsInitialCapacity) { 0 }; // 缓存每行的起始字节位置
        private readonly object _fileLock = new();
        
        private int _totalLines = 0;
        private int _lastNotifiedCount = 0;
        private VirtualLogList? _virtualList;
        public VirtualLogList? VirtualList => _virtualList;

        private void InitTempFile()
        {
            _tempFilePath = Path.GetTempFileName();
            _tempWriteFs = new FileStream(_tempFilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
            _cachedWriter = new StreamWriter(_tempWriteFs, Encoding.UTF8, bufferSize: 65536, leaveOpen: true);
            _lineOffsets.Clear();
            _lineOffsets.Add(0);
            _totalLines = 0;
            _lastNotifiedCount = 0;
            
            _virtualList = new VirtualLogList(_tempWriteFs!, _lineOffsets, _fileLock);
            // 初始化时间格式
            _virtualList.SetTimeFormat(_timeDisplayFormat, _baseTime);
            OnPropertyChanged(nameof(VirtualList));
        }

        private void CleanupTempFile()
        {
            lock (_fileLock)
            {
                if (_cachedWriter != null)
                {
                    try { _cachedWriter.Flush(); } catch { }
                    _cachedWriter.Dispose();
                    _cachedWriter = null;
                }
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

#if DEBUG
            // ── 内存诊断定时器（DEBUG 模式，每5秒输出一次到 VS Output 窗口）──
            var _diagTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _diagTimer.Tick += (_, _) => DumpMemoryDiagnostics();
            _diagTimer.Start();
#endif
        }

        /// <summary>
        /// 打开回放日志文件（保留接口，供 ReplayViewModel 调用）
        /// </summary>
        public async Task OpenReplayLogAsync(
            string filePath,
            Action<double>? progressCallback = null,
            CancellationToken ct = default)
        {
            UserHasScrolled = false;
            progressCallback?.Invoke(1.0);
            await Task.CompletedTask;
        }

        /// <summary>
        /// 创建 TraceEntryViewModel（简单 new，不再使用对象池）
        /// </summary>
        public TraceEntryViewModel CreateTraceEntryViewModel(TraceEntry model)
        {
            return new TraceEntryViewModel(model);
        }

        // IClearable implementation
        public void Clear() => ClearTrace();
        public bool CanClear => _totalLines > 0;

        // ITimeDisplayProvider implementation
        public bool CanToggleTimeDisplay => true;
        // TimeDisplayFormat property already exists and ToggleTimeDisplayFormat() implemented above

        // ── 共享 hex 字符查找表，避免每帧重复创建 ──
        private static readonly char[] HexCharsUpper = "0123456789ABCDEF".ToCharArray();

        /// <summary>
        /// 高性能批量写入：直接从 SerialFrame 写入临时文件，跳过 TraceEntry / TraceEntryViewModel 分配。
        /// 500K 帧时可减少约 200-300MB 的 GC 压力（每帧避免 1 个 TraceEntry + 1 个 TraceEntryViewModel + 6-8 个 string）。
        /// </summary>
        /// <param name="frames">原始帧列表</param>
        /// <param name="startTime">回放起始时间（用于计算相对时间秒数）</param>
        /// <param name="stopRequested">停止请求检查函数，返回 true 时中断写入</param>
        /// <returns>实际写入的帧数</returns>
        public int AddFramesDirect(IReadOnlyList<serial_scope_wpf.Services.SerialFrame> frames,
                                   DateTime startTime,
                                   Func<bool>? stopRequested = null)
        {
            if (IsPaused || frames == null || frames.Count == 0) return 0;

            int localAdded = 0;

            lock (_fileLock)
            {
                if (_tempWriteFs == null || _cachedWriter == null) return 0;

                _tempWriteFs.Seek(0, SeekOrigin.End);
                long posBeforeWrite = _tempWriteFs.Position;

                // 使用缓存的 StreamWriter，避免每批重复分配 65KB 内部缓冲区
                var writer = _cachedWriter;

                foreach (var frame in frames)
                {
                    if (stopRequested?.Invoke() == true) break;

                    // 计算序号和时间差
                    int index = _sequenceIndex++;
                    double relativeSeconds = (frame.Timestamp - startTime).TotalSeconds;
                    double deltaSeconds = 0.0;
                    if (_lastTimeSeconds.HasValue)
                    {
                        deltaSeconds = Math.Abs(relativeSeconds - _lastTimeSeconds.Value);
                    }
                    _lastTimeSeconds = relativeSeconds;

                    // 列 0: Index
                    writer.Write(index);
                    writer.Write('\t');

                    // 列 1: TimeDelta
                    writer.Write(deltaSeconds.ToString("F3"));
                    writer.Write('\t');

                    // 列 2: TimeStamp（显示用，按当前格式）
                    if (TimeDisplayFormat == TimeFormat.Absolute)
                    {
                        DateTime absTime = startTime.AddSeconds(relativeSeconds);
                        writer.Write(absTime.ToString("yyyy-MM-dd HH:mm:ss.fff"));
                    }
                    else
                    {
                        writer.Write(relativeSeconds.ToString("F3"));
                    }
                    writer.Write('\t');

                    // 列 3: FrameId（AT 模式显示命令名，Hex 模式显示命令码十六进制）
                    if (frame.IsAtFrame)
                    {
                        writer.Write("AT:");
                        writer.Write(frame.CmdName ?? "?");
                    }
                    else
                    {
                        writer.Write("0x");
                        writer.Write(HexCharsUpper[frame.Cmd >> 4]);
                        writer.Write(HexCharsUpper[frame.Cmd & 0xF]);
                    }
                    writer.Write('\t');

                    // 列 4: Direction
                    writer.Write(frame.Direction);
                    writer.Write('\t');

                    // 列 5: Length（AT 模式显示参数个数，Hex 模式显示字节长度）
                    if (frame.IsAtFrame)
                    {
                        writer.Write(frame.AtParams?.Length ?? 0);
                    }
                    else
                    {
                        writer.Write(frame.Length);
                    }
                    writer.Write('\t');

                    // 列 6: Data
                    // AT 模式：直接写入原始文本行
                    // Hex 模式：逐字节写入十六进制（零 string 分配）
                    if (frame.IsAtFrame)
                    {
                        writer.Write(frame.AtRawLine ?? "");
                    }
                    else
                    {
                        var data = frame.Data ?? Array.Empty<byte>();
                        if (data.Length > 0)
                        {
                            for (int i = 0; i < data.Length; i++)
                            {
                                if (i > 0) writer.Write(' ');
                                writer.Write(HexCharsUpper[data[i] >> 4]);
                                writer.Write(HexCharsUpper[data[i] & 0xF]);
                            }
                        }
                    }
                    writer.Write('\t');

                    // 列 7: RawTimeStamp（相对秒数，固定格式，用于时间格式切换）
                    writer.Write(relativeSeconds.ToString("F3"));
                    writer.Write('\n');
                }
                writer.Flush();

                // 扫描写入的字节区间，计算行偏移（使用缓存的扫描缓冲区）
                long posAfterWrite = _tempWriteFs.Position;
                long bytesWritten = posAfterWrite - posBeforeWrite;
                if (bytesWritten > 0)
                {
                    _tempWriteFs.Seek(posBeforeWrite, SeekOrigin.Begin);
                    _scanBuffer ??= new byte[ScanBufferSize];
                    long scanned = 0;
                    while (scanned < bytesWritten)
                    {
                        int toRead = (int)Math.Min(ScanBufferSize, bytesWritten - scanned);
                        int read = _tempWriteFs.Read(_scanBuffer, 0, toRead);
                        if (read <= 0) break;
                        for (int i = 0; i < read; i++)
                        {
                            if (_scanBuffer[i] == (byte)'\n')
                            {
                                _lineOffsets.Add(posBeforeWrite + scanned + i + 1);
                                _totalLines++;
                                localAdded++;
                            }
                        }
                        scanned += read;
                    }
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

            return localAdded;
        }

        /// <summary>批量添加Trace条目，写入临时文件并通知 VirtualLogList</summary>
        public void AddTraceEntries(IReadOnlyList<TraceEntryViewModel> entries)
        {
            if (IsPaused || entries == null || entries.Count == 0) return;

            int localAdded = 0;

            // 先在 lock 外做不依赖共享状态的计算
            foreach (var entry in entries)
            {
                ApplySequenceAndTimeDelta(entry);
                entry.UpdateTimeDisplay(TimeDisplayFormat, _baseTime);
            }

            // 批量写入：使用缓存的 StreamWriter，避免每批重复分配 65KB 缓冲区
            lock (_fileLock)
            {
                if (_tempWriteFs != null && _cachedWriter != null)
                {
                    _tempWriteFs.Seek(0, SeekOrigin.End);
                    long posBeforeWrite = _tempWriteFs.Position;

                    var writer = _cachedWriter;
                    foreach (var entry in entries)
                    {
                        writer.Write(entry.Index); writer.Write('\t');
                        writer.Write(entry.TimeDelta); writer.Write('\t');
                        writer.Write(entry.TimeStamp); writer.Write('\t');
                        writer.Write(entry.FrameId); writer.Write('\t');
                        writer.Write(entry.Direction); writer.Write('\t');
                        writer.Write(entry.Length); writer.Write('\t');
                        writer.Write(entry.Data); writer.Write('\t');
                        writer.Write(entry.RawTimeStamp); writer.Write('\n');
                    }
                    writer.Flush();

                    // 扫描写入的字节区间，计算行偏移（使用缓存的扫描缓冲区）
                    long posAfterWrite = _tempWriteFs.Position;
                    long bytesWritten = posAfterWrite - posBeforeWrite;
                    if (bytesWritten > 0)
                    {
                        _tempWriteFs.Seek(posBeforeWrite, SeekOrigin.Begin);
                        _scanBuffer ??= new byte[ScanBufferSize];
                        long scanned = 0;
                        while (scanned < bytesWritten)
                        {
                            int toRead = (int)Math.Min(ScanBufferSize, bytesWritten - scanned);
                            int read = _tempWriteFs.Read(_scanBuffer, 0, toRead);
                            if (read <= 0) break;
                            for (int i = 0; i < read; i++)
                            {
                                if (_scanBuffer[i] == (byte)'\n')
                                {
                                    _lineOffsets.Add(posBeforeWrite + scanned + i + 1);
                                    _totalLines++;
                                    localAdded++;
                                }
                            }
                            scanned += read;
                        }
                    }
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
        }

        private DateTime _lastScrollTime = DateTime.MinValue;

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

            // 将过滤条件传递给 VirtualLogList，实际执行过滤
            if (_virtualList != null)
            {
                if (_activeFrameIdSet.Count > 0)
                {
                    // 传递副本，避免外部修改影响
                    _virtualList.SetFilter(new HashSet<string>(_activeFrameIdSet, StringComparer.OrdinalIgnoreCase));
                }
                else
                {
                    // 清除过滤，显示全部
                    _virtualList.SetFilter(null);
                }
            }
        }

        // 判断帧ID是否匹配过滤集合
        private bool IsFrameIdMatch(string frameId)
        {
            var id = frameId.Trim().ToLower();
            var norm = id.StartsWith("0x") ? id.Substring(2) : id;
            return _activeFrameIdSet.Contains(norm);
        }

        /// <summary>清空Trace（清空临时文件缓存）</summary>
        private void ClearTrace()
        {
            CleanupTempFile();

            // 不调用 TrimExcess：保留 _lineOffsets 预分配容量（600K × 8B = 4.8MB），
            // 避免每次回放重新扩容产生 LOH 碎片
            // InitTempFile 内部会 Clear + Add(0)

            InitTempFile();

            _activeFrameIdSet.Clear();
            FilterFrameIds = string.Empty;
            _sequenceIndex = 0;
            _lastTimeSeconds = null;
            UserHasScrolled = false;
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

        private void OnMainViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.IsConnected)
                || e.PropertyName == nameof(MainViewModel.DataSourceMode))
            {
                // 连接时重置滚动状态
                if (_mainViewModel?.IsConnected == true)
                {
                    UserHasScrolled = false;
                }
                // 同步方向列标题：双串口监听时显示"通道"，否则显示"方向"
                DirectionColumnHeader = _mainViewModel?.DirectionColumnHeader ?? "方向";
            }
        }

        private void OnReplayViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "IsPlaying")
            {
                bool isPlaying = _mainViewModel?.SendReplayViewModel?.ReplayViewModel?.IsPlaying ?? false;
                if (isPlaying)
                {
                    UserHasScrolled = false;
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

        /// <summary>滚动到底部（重置智能滚动状态）</summary>
        private void ScrollToEnd()
        {
            UserHasScrolled = false;
            ScrollToEndAction?.Invoke();
        }

        /// <summary>更新基准时间（用于回放模式）</summary>
        public void UpdateBaseTime(DateTime newBaseTime)
        {
            _baseTime = newBaseTime;
            // 同步更新 VirtualLogList 的基准时间（当显示绝对时间时需要）
            _virtualList?.SetTimeFormat(_timeDisplayFormat, _baseTime);
        }

        /// <summary>更新所有条目的相对时间（分块虚拟化后已不适用，保留兼容接口）</summary>
        public void UpdateAllRelativeTimes()
        {
            // 分块虚拟化后，TimeStamp 在写入临时文件时已确定
            // 只需刷新当前页显示即可
        }

        /// <summary>更新所有条目的时间显示（分块虚拟化后只刷新当前页）</summary>
        public void UpdateAllTimeDisplays()
        {
            UpdateVisibleTimeDisplays();
        }

        /// <summary>更新当前可见条目的时间显示格式（通过 VirtualLogList 清缓存 + Reset 实现）</summary>
        private void UpdateVisibleTimeDisplays()
        {
            // 通知 VirtualLogList 时间格式已变化，清空页缓存并触发 UI 刷新
            // LoadPage 时会根据新的 TimeFormat 和 BaseTime 重新格式化第8列原始时间
            _virtualList?.SetTimeFormat(_timeDisplayFormat, _baseTime);
        }

        /// <summary>释放资源</summary>
        public void Dispose()
        {
            CleanupTempFile();
        }

#if DEBUG
        /// <summary>
        /// 内存诊断快照（每5秒在 DEBUG 模式下输出到 VS Output 窗口）
        /// 观察指标：
        ///   GC Heap    — 托管堆总大小，持续增长说明有对象未被回收
        ///   Gen0/1/2   — GC 各代收集次数，Gen2 频繁增长说明长生命周期对象过多
        ///   TotalLines — 临时文件已写入的总行数
        /// </summary>
        private void DumpMemoryDiagnostics()
        {
            long gcHeapMb = GC.GetTotalMemory(forceFullCollection: false) / 1024 / 1024;
            int gen0 = GC.CollectionCount(0);
            int gen1 = GC.CollectionCount(1);
            int gen2 = GC.CollectionCount(2);

            System.Diagnostics.Debug.WriteLine(
                $"[MemDiag] {DateTime.Now:HH:mm:ss} | " +
                $"GC={gcHeapMb}MB | " +
                $"Gen0={gen0} Gen1={gen1} Gen2={gen2} | " +
                $"TotalLines={_totalLines}");
        }
#endif
    }
}
