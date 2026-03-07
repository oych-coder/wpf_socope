using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Ports;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace flush_serial_test
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly object _frameLock = new();
        private readonly List<byte> _frameBuffer = new();
        private long _lastReceiveTicks;
        private SerialPort? _serialPort;
        private CancellationTokenSource? _readCts;

        // --- 虚拟化与文件缓存机制 ---
        private string? _tempFilePath;
        private FileStream? _tempWriteFs;
        private readonly List<long> _lineOffsets = new() { 0 }; // 缓存每行的起始字节位置
        private readonly object _fileLock = new();
        
        private int _totalLines = 0;
        private int _lastNotifiedCount = 0;
        private VirtualLogList? _virtualList;
        
        private bool _uiUpdatePending = false;
        private readonly object _uiUpdateLock = new();
        
        private System.Windows.Threading.DispatcherTimer? _memTimer;

        public MainWindow()
        {
            InitializeComponent();
            Loaded += MainWindow_Loaded;
            Closing += MainWindow_Closing;
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            InitTempFile();
            RefreshPorts();
            
            _memTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _memTimer.Tick += (s, ev) => 
            {
                var proc = System.Diagnostics.Process.GetCurrentProcess();
                proc.Refresh();
                double wsMb = proc.WorkingSet64 / 1024.0 / 1024.0;
                double privMb = proc.PrivateMemorySize64 / 1024.0 / 1024.0;
                // Since this runs on Dispatcher thread, we can update UI directly:
                if (MemoryInfoText != null)
                {
                    MemoryInfoText.Text = $"Mem: {wsMb:F1}MB (Private: {privMb:F1}MB)";
                }
            };
            _memTimer.Start();
        }

        private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            _memTimer?.Stop();
            StopSerial();
            CleanupTempFile();
        }

        private void InitTempFile()
        {
            _tempFilePath = Path.GetTempFileName();
            _tempWriteFs = new FileStream(_tempFilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
            _lineOffsets.Clear();
            _lineOffsets.Add(0);
            _totalLines = 0;
            _lastNotifiedCount = 0;
            
            _virtualList = new VirtualLogList(_tempWriteFs, _lineOffsets, _fileLock, () => 
            {
                var source = LogListView.ItemsSource;
                LogListView.ItemsSource = null;
                LogListView.ItemsSource = source;
            });
            LogListView.ItemsSource = _virtualList;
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

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            RefreshPorts();
        }

        private void RefreshPorts()
        {
            var ports = SerialPort.GetPortNames();
            PortComboBox.ItemsSource = ports;
            if (ports.Length > 0)
            {
                PortComboBox.SelectedIndex = 0;
            }
        }

        private void StartButton_Click(object sender, RoutedEventArgs e)
        {
            if (PortComboBox.SelectedItem is not string portName)
            {
                MessageBox.Show("请选择串口端口。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (!int.TryParse(BaudTextBox.Text, out var baudRate) || baudRate <= 0)
            {
                MessageBox.Show("请输入有效的波特率。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                StartSerial(portName, baudRate);
                StartButton.IsEnabled = false;
                StopButton.IsEnabled = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"打开串口失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                StopSerial();
            }
        }

        private void StopButton_Click(object sender, RoutedEventArgs e)
        {
            StopSerial();
            StartButton.IsEnabled = true;
            StopButton.IsEnabled = false;
        }

        private void StartSerial(string portName, int baudRate)
        {
            StopSerial();

            _serialPort = new SerialPort(portName, baudRate)
            {
                Encoding = Encoding.UTF8,
                NewLine = "\n",
                ReadTimeout = 500
            };
            _serialPort.Open();

            _readCts = new CancellationTokenSource();
            _ = Task.Run(() => ReadLoopAsync(_readCts.Token));
            _ = Task.Run(() => FrameMonitorAsync(_readCts.Token));
        }

        private void StopSerial()
        {
            _readCts?.Cancel();
            _readCts = null;

            if (_serialPort != null)
            {
                try
                {
                    if (_serialPort.IsOpen)
                    {
                        _serialPort.Close();
                    }
                }
                catch
                {
                    // Ignore close errors
                }
                finally
                {
                    _serialPort.Dispose();
                    _serialPort = null;
                }
            }
        }

        private async Task ReadLoopAsync(CancellationToken token)
        {
            if (_serialPort == null)
            {
                return;
            }

            var buffer = new byte[4096];

            try
            {
                while (!token.IsCancellationRequested && _serialPort.IsOpen)
                {
                    var bytesRead = await _serialPort.BaseStream.ReadAsync(buffer, 0, buffer.Length, token);
                    if (bytesRead <= 0)
                    {
                        continue;
                    }

                    lock (_frameLock)
                    {
                        for (var i = 0; i < bytesRead; i++)
                        {
                            _frameBuffer.Add(buffer[i]);
                        }

                        _lastReceiveTicks = DateTime.UtcNow.Ticks;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Expected on stop
            }
            catch (Exception ex)
            {
                var errorText = $"\n[串口错误] {ex.Message}\n";
                lock (_fileLock)
                {
                    if (_tempWriteFs != null)
                    {
                        var bytes = Encoding.UTF8.GetBytes(errorText);
                        _tempWriteFs.Write(bytes, 0, bytes.Length);
                        _tempWriteFs.Flush();
                        _lineOffsets.Add(_tempWriteFs.Position);
                        _totalLines++;
                    }
                }
                RequestUiFlush();
            }
        }

        private async Task FrameMonitorAsync(CancellationToken token)
        {
            var idleThreshold = TimeSpan.FromMilliseconds(5);

            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(1, token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                byte[]? frameBytes = null;
                lock (_frameLock)
                {
                    if (_frameBuffer.Count == 0)
                    {
                        continue;
                    }

                    var lastReceive = new DateTime(_lastReceiveTicks, DateTimeKind.Utc);
                    if (DateTime.UtcNow - lastReceive < idleThreshold)
                    {
                        continue;
                    }

                    frameBytes = _frameBuffer.ToArray();
                    _frameBuffer.Clear();
                }

                if (frameBytes != null && frameBytes.Length > 0)
                {
                    var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss:fff");
                    var hexData = ConvertToHex(frameBytes);
                    
                    lock (_fileLock)
                    {
                        if (_tempWriteFs != null)
                        {
                            // 序号即为即将写入该行的 _totalLines 值（从1开始）
                            var frameText = $"[{_totalLines + 1:D6}] {timestamp}: {hexData}" + Environment.NewLine;
                            
                            _tempWriteFs.Seek(0, SeekOrigin.End); // Ensure writing strictly at end
                            var bytes = Encoding.UTF8.GetBytes(frameText);
                            _tempWriteFs.Write(bytes, 0, bytes.Length);
                            _tempWriteFs.Flush();
                            _lineOffsets.Add(_tempWriteFs.Position);
                            _totalLines++;
                        }
                    }

                    RequestUiFlush();
                }
            }
        }

        private static string ConvertToHex(byte[] data)
        {
            if (data.Length == 0)
            {
                return string.Empty;
            }

            var sb = new StringBuilder(data.Length * 3);
            for (var i = 0; i < data.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(' ');
                }

                sb.Append(data[i].ToString("X2"));
            }

            return sb.ToString();
        }

        private void RequestUiFlush()
        {
            lock (_uiUpdateLock)
            {
                if (_uiUpdatePending) return;
                _uiUpdatePending = true;
            }

            _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Normal, () =>
            {
                lock (_uiUpdateLock)
                {
                    _uiUpdatePending = false;
                }
                
                FlushVirtualList();
            });
        }

        private void FlushVirtualList()
        {
            if (_virtualList == null) return;
            
            int currentTotal;
            lock (_fileLock)
            {
                currentTotal = _totalLines;
            }

            int count = currentTotal - _lastNotifiedCount;
            if (count > 0)
            {
                if (LineInfoText != null)
                {
                    LineInfoText.Text = $"Total Lines: {currentTotal}";
                }

                // Do not manually call UpdateCount here, let the list advance itself one by one to keep WPF state machine happy.
                _virtualList.NotifyItemsAdded(_lastNotifiedCount, count);
                
                _lastNotifiedCount = currentTotal;

                if (AutoScrollCheckBox?.IsChecked == true)
                {
                    if (System.Windows.Media.VisualTreeHelper.GetChildrenCount(LogListView) > 0)
                    {
                        var border = System.Windows.Media.VisualTreeHelper.GetChild(LogListView, 0) as System.Windows.Controls.Decorator;
                        if (border?.Child is System.Windows.Controls.ScrollViewer scrollViewer)
                        {
                            scrollViewer.ScrollToBottom();
                        }
                    }
                }
            }
        }
    }

    public class VirtualLogList : System.Collections.IList, System.Collections.Specialized.INotifyCollectionChanged
    {
        private readonly FileStream _fs;
        private readonly List<long> _offsets;
        private readonly object _fileLock;
        
        private const int PageSize = 1000;
        private const int MaxPages = 20; // 缓存 20,000 行
        
        private readonly Dictionary<int, string[]> _pages = new();
        private readonly LinkedList<int> _lru = new();

        public event System.Collections.Specialized.NotifyCollectionChangedEventHandler? CollectionChanged;

        private Action? _forceRefreshCallback;

        public VirtualLogList(FileStream fs, List<long> offsets, object fileLock, Action? forceRefreshCallback = null)
        {
            _fs = fs;
            _offsets = offsets;
            _fileLock = fileLock;
            _forceRefreshCallback = forceRefreshCallback;
        }

        private int _cachedCount = 0;

        public int Count
        {
            get
            {
                return _cachedCount;
            }
        }

        // 定期或根据外围更新强制对齐数量
        public void UpdateCount()
        {
            // Do nothing manually. Count will advance in InternalNotify to ensure strict synchronization.
        }

        public object? this[int index]
        {
            get
            {
                if (index < 0) return string.Empty;
                // 注意：这里由于WPF在快速滚动或窗口缩放时会在后台异步预测需要哪些项（尤其是在VirtualizingStackPanel开启Recycling时）
                // 这个index是有可能瞬间大于或等于我们声明的Count。必须通过截断避免向缓存层要一个不存在的文件位点而报错。
                int count = Count;
                if (index >= count) return string.Empty;
                
                int pageIndex = index / PageSize;
                int offsetInPage = index % PageSize;
                
                string[]? page;
                lock (_fileLock) // 同时保护文件系统和 LRU
                {
                    // 如果缓存没命中，或者缓存块中该条目为空（即缓存的是过期的未填满块），强制重新加载该页并覆盖缓存！
                    if (!_pages.TryGetValue(pageIndex, out page) || page[offsetInPage] == null)
                    {
                        page = LoadPageLocked(pageIndex);
                        _pages[pageIndex] = page;
                        
                        _lru.Remove(pageIndex);
                        _lru.AddFirst(pageIndex);
                        
                        while (_pages.Count > MaxPages)
                        {
                            var oldest = _lru.Last!.Value;
                            _lru.RemoveLast();
                            _pages.Remove(oldest);
                        }
                    }
                    else
                    {
                        _lru.Remove(pageIndex);
                        _lru.AddFirst(pageIndex);
                    }
                }
                
                return page[offsetInPage] ?? string.Empty;
            }
            set => throw new NotSupportedException();
        }

        private string[] LoadPageLocked(int pageIndex)
        {
            int count = Math.Max(0, _offsets.Count - 1);
            string[] page = new string[PageSize];
            int startIdx = pageIndex * PageSize;
            int endIdx = Math.Min(startIdx + PageSize, count);

            if (startIdx >= count) return page;

            long startOffset = _offsets[startIdx];
            long endOffset = _offsets[endIdx];
            int length = (int)(endOffset - startOffset);
            
            if (length > 0)
            {
                byte[] buffer = new byte[length];
                long currentPos = _fs.Position; // 保存位置
                _fs.Seek(startOffset, SeekOrigin.Begin);
                _fs.ReadExactly(buffer, 0, length);
                _fs.Seek(currentPos, SeekOrigin.Begin); // 恢复位置 (因为写端在用)
                
                for (int i = startIdx; i < endIdx; i++)
                {
                    int lineStart = (int)(_offsets[i] - startOffset);
                    int lineEnd = (int)(_offsets[i+1] - startOffset);
                    int lineLen = lineEnd - lineStart;
                    
                    if (lineLen >= 2 && buffer[lineStart + lineLen - 2] == '\r' && buffer[lineStart + lineLen - 1] == '\n') lineLen -= 2;
                    else if (lineLen >= 1 && buffer[lineStart + lineLen - 1] == '\n') lineLen -= 1;
                    
                    page[i - startIdx] = Encoding.UTF8.GetString(buffer, lineStart, lineLen);
                }
            }
            return page;
        }

        public void NotifyItemsAdded(int startIndex, int count)
        {
            // 注意：不要再用单一抛出的 Reset 去折磨 VirtualizingStackPanel 缩放测算器。
            // 当采用虚拟化复用 (Recycling) 的时候，WPF 的 Generator 要求强一致性。如果只单纯 Add 但是直接抛 Reset
            // 容易在页面被剧烈拉伸且刚好列表触发了增加双重同时进行时，破坏内部的测算状态机从而报 Inconsistent 崩溃。
            
            // 解决方法：利用真正标准的 `Replace` 和 `Add` 来柔和过度，或者更暴力简单：
            // 直接触发 PropertyChanged("Item[]") 和 PropertyChanged("Count")。
            // 因为我们的 VirtualLogList 没实现 INotifyPropertyChanged，所以为了稳住 UI 内部状态我们发出准确增加长度的新老对象列表交接。

            if (Application.Current?.Dispatcher?.CheckAccess() == false)
            {
                Application.Current.Dispatcher.InvokeAsync(() => InternalNotify(startIndex, count), System.Windows.Threading.DispatcherPriority.Normal);
            }
            else
            {
                InternalNotify(startIndex, count);
            }
        }

        private void InternalNotify(int startIndex, int count)
        {
            if (count > 0)
            {
                for (int i = 0; i < count; i++)
                {
                    int index = startIndex + i;
                    _cachedCount = index + 1; // 一步一脚印地告诉WPF，长度增加了1
                    var item = this[index];   // 获取实际渲染的字符串对象
                    
                    CollectionChanged?.Invoke(this, new System.Collections.Specialized.NotifyCollectionChangedEventArgs(
                        System.Collections.Specialized.NotifyCollectionChangedAction.Add, 
                        item, 
                        index));
                }
            }
        }

        // --- IList 接口要求的实现 ---
        public bool IsReadOnly => true;
        public bool IsFixedSize => false;
        public object SyncRoot => _fileLock;
        public bool IsSynchronized => true;
        public int Add(object? value) => -1;
        public void Clear() {}
        public bool Contains(object? value) => false;
        public int IndexOf(object? value) => -1;
        public void Insert(int index, object? value) {}
        public void Remove(object? value) {}
        public void RemoveAt(int index) {}
        public void CopyTo(Array array, int index) {}
        public System.Collections.IEnumerator GetEnumerator() 
        {
            int count = Count;
            for (int i = 0; i < count; i++) yield return this[i];
        }
    }
}