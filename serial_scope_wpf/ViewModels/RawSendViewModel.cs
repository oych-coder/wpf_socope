using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using System.Windows;
using serial_scope_wpf.Models;
using serial_scope_wpf.ViewModels.Base;
using serial_scope_wpf.Services;
using serial_scope_wpf.Infrastructure.Logging;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// 普通发送页面 ViewModel
    /// 支持高级发送功能：列表发送、批量发送、发送控制等
    /// </summary>
    public sealed class RawSendViewModel : ObservableObject
    {
        /// <summary>最大显示长度</summary>
        private const int MaxDisplayLength = 10000;

        private readonly ISerialService _serialService;
        private readonly DispatcherTimer _sendTimer;

        // 数据发送配置
        private SendType _sendType = SendType.HEX;
        private int _sendCount = 1;
        private string _dataContent = "00 11 22 33 44 55 66 77";
        private int _sendInterval = 0;

        // 发送控制
        private bool _isParallelMode;
        private bool _stopOnFailure;
        private int _sendSpeed = 1;
        private bool _isSending;
        private int _nextItemIndex = 1;

        /// <summary>发送列表</summary>
        public ObservableCollection<SendItem> SendItems { get; } = new();

        /// <summary>发送类型选项</summary>
        public SendType[] SendTypes { get; } = (SendType[])Enum.GetValues(typeof(SendType));

        /// <summary>发送类型</summary>
        public SendType SendType
        {
            get => _sendType;
            set
            {
                if (SetProperty(ref _sendType, value))
                {
                    OnPropertyChanged(nameof(DataLength));
                }
            }
        }

        /// <summary>数据长度（自动计算）</summary>
        public int DataLength
        {
            get
            {
                if (string.IsNullOrWhiteSpace(DataContent))
                    return 0;

                if (SendType == SendType.ASCII)
                {
                    return DataContent.Length;
                }
                else // SendType.HEX
                {
                    var hexString = Regex.Replace(DataContent, @"\s+", "");
                    return hexString.Length / 2; // 每两个十六进制字符对应一个字节
                }
            }
        }

        /// <summary>发送次数</summary>
        public int SendCount
        {
            get => _sendCount;
            set => SetProperty(ref _sendCount, value);
        }

        /// <summary>数据内容</summary>
        public string DataContent
        {
            get => _dataContent;
            set
            {
                if (SetProperty(ref _dataContent, value))
                {
                    OnPropertyChanged(nameof(DataLength));
                }
            }
        }

        /// <summary>发送间隔(ms)</summary>
        public int SendInterval
        {
            get => _sendInterval;
            set => SetProperty(ref _sendInterval, value);
        }

        /// <summary>是否并行发送模式</summary>
        public bool IsParallelMode
        {
            get => _isParallelMode;
            set => SetProperty(ref _isParallelMode, value);
        }

        /// <summary>失败时停止</summary>
        public bool StopOnFailure
        {
            get => _stopOnFailure;
            set => SetProperty(ref _stopOnFailure, value);
        }

        /// <summary>发送速度</summary>
        public int SendSpeed
        {
            get => _sendSpeed;
            set => SetProperty(ref _sendSpeed, value);
        }

        /// <summary>是否正在发送</summary>
        public bool IsSending
        {
            get => _isSending;
            set => SetProperty(ref _isSending, value);
        }

        // 显示控制
        private bool _isDisplayAsciiMode = true;
        private string _displayData = string.Empty;

        /// <summary>显示模式是否为ASCII</summary>
        public bool IsDisplayAsciiMode
        {
            get => _isDisplayAsciiMode;
            set
            {
                if (SetProperty(ref _isDisplayAsciiMode, value))
                {
                    UpdateDisplayData();
                }
            }
        }

        /// <summary>显示的数据内容</summary>
        public string DisplayData
        {
            get => _displayData;
            set => SetProperty(ref _displayData, value);
        }

        // ── 命令 ──
        public RelayCommand AddToListCommand { get; }
        public AsyncRelayCommand SendImmediatelyCommand { get; }
        public AsyncRelayCommand SendListCommand { get; }
        public RelayCommand StopSendCommand { get; }
        public RelayCommand SelectAllCommand { get; }
        public RelayCommand SelectInverseCommand { get; }
        public RelayCommand MoveUpCommand { get; }
        public RelayCommand MoveDownCommand { get; }
        public RelayCommand DeleteSelectedCommand { get; }
        public RelayCommand ClearListCommand { get; }
        public RelayCommand ImportCommand { get; }
        public RelayCommand ExportCommand { get; }
        public RelayCommand ClearDisplayCommand { get; }

        public RawSendViewModel(ISerialService serialService)
        {
            _serialService = serialService ?? throw new ArgumentNullException(nameof(serialService));

            _sendTimer = new DispatcherTimer();
            _sendTimer.Tick += OnSendTimerTick;

            AddToListCommand = new RelayCommand(_ => AddToList());
            SendImmediatelyCommand = new AsyncRelayCommand(async _ => await SendImmediatelyAsync());
            SendListCommand = new AsyncRelayCommand(async _ => await SendListAsync());
            StopSendCommand = new RelayCommand(_ => StopSending());
            SelectAllCommand = new RelayCommand(_ => SelectAll());
            SelectInverseCommand = new RelayCommand(_ => SelectInverse());
            MoveUpCommand = new RelayCommand(_ => MoveUp());
            MoveDownCommand = new RelayCommand(_ => MoveDown());
            DeleteSelectedCommand = new RelayCommand(_ => DeleteSelected());
            ClearListCommand = new RelayCommand(_ => SendItems.Clear());
            ImportCommand = new RelayCommand(_ => ImportItems());
            ExportCommand = new RelayCommand(_ => ExportItems());
            ClearDisplayCommand = new RelayCommand(_ => ClearDisplay());
        }

        /// <summary>添加到发送列表</summary>
        private void AddToList()
        {
            if (string.IsNullOrWhiteSpace(DataContent))
                return;

            var item = new SendItem
            {
                Index = _nextItemIndex++,
                Data = DataContent.Trim(),
                Type = SendType,
                Length = DataLength,
                Count = SendCount,
                Interval = SendInterval,
                Status = SendStatus.Pending
            };

            SendItems.Add(item);
        }

        /// <summary>立即发送</summary>
        private async Task SendImmediatelyAsync()
        {
            if (string.IsNullOrWhiteSpace(DataContent))
            {
                AppLogger.Warn("RawSendViewModel.SendImmediatelyAsync: DataContent is empty");
                return;
            }

            AppLogger.Info($"RawSendViewModel.SendImmediatelyAsync: Starting send. Type: {SendType}, Count: {SendCount}, Interval: {SendInterval}ms");

            IsSending = true;
            try
            {
                var data = ParseData(DataContent, SendType);
                if (data == null)
                {
                    AppLogger.Error("RawSendViewModel.SendImmediatelyAsync: Failed to parse data");
                    return;
                }

                AppLogger.Info($"RawSendViewModel.SendImmediatelyAsync: Parsed data ({data.Length} bytes): {BitConverter.ToString(data)}");

                for (int i = 0; i < SendCount; i++)
                {
                    if (!IsSending) break; // 允许中途停止

                    AppLogger.Info($"RawSendViewModel.SendImmediatelyAsync: Sending packet {i + 1}/{SendCount}");
                    bool success = await _serialService.SendDataAsync(data);
                    if (!success)
                    {
                        AppLogger.Error($"RawSendViewModel.SendImmediatelyAsync: Failed to send packet {i + 1}");
                        if (StopOnFailure)
                            break;
                    }
                    else
                    {
                        AppLogger.Info($"RawSendViewModel.SendImmediatelyAsync: Successfully sent packet {i + 1}");
                    }

                    if (i < SendCount - 1 && SendInterval > 0)
                    {
                        AppLogger.Info($"RawSendViewModel.SendImmediatelyAsync: Waiting {SendInterval}ms before next packet");
                        await Task.Delay(SendInterval);
                    }
                }

                AppLogger.Info("RawSendViewModel.SendImmediatelyAsync: Send operation completed");
            }
            finally
            {
                IsSending = false;
            }
        }

        /// <summary>列表发送</summary>
        private async Task SendListAsync()
        {
            Console.WriteLine("SendListAsync: 开始执行");
            AppLogger.Info($"RawSendViewModel.SendListAsync: Starting list send. IsParallelMode: {IsParallelMode}, StopOnFailure: {StopOnFailure}");

            var itemsToSend = SendItems.Where(item => item.Status == SendStatus.Pending).ToList();
            Console.WriteLine($"SendListAsync: 找到 {itemsToSend.Count} 个待发送项目");
            AppLogger.Info($"RawSendViewModel.SendListAsync: Found {itemsToSend.Count} pending items to send");

            if (!itemsToSend.Any())
            {
                Console.WriteLine("SendListAsync: 没有待发送项目，直接返回");
                AppLogger.Info("RawSendViewModel.SendListAsync: No pending items to send");
                return;
            }

            IsSending = true;
            Console.WriteLine("SendListAsync: 设置 IsSending = true");
            AppLogger.Info("RawSendViewModel.SendListAsync: Set IsSending to true");

            try
            {
                if (IsParallelMode)
                {
                    Console.WriteLine("SendListAsync: 开始并行发送");
                    AppLogger.Info("RawSendViewModel.SendListAsync: Starting parallel send");

                    // 并行发送：所有指令同时开始，各指令按自己的间隔重复发送
                    // 但底层发送需要保持最小10ms间隔
                    const int MIN_SEND_INTERVAL = 10; // 最小发送间隔(ms)

                    var parallelTasks = itemsToSend.Select(async item =>
                    {
                        AppLogger.Info($"RawSendViewModel.SendListAsync: Starting parallel send for item {item.Index}");

                        var data = ParseData(item.Data, item.Type);
                        if (data == null)
                        {
                            item.Status = SendStatus.Failed;
                            return;
                        }

                        bool allSuccess = true;
                        var lastSendTime = DateTime.MinValue;

                        for (int i = 0; i < item.Count; i++)
                        {
                            if (!IsSending)
                            {
                                AppLogger.Info($"RawSendViewModel.SendListAsync: Parallel send stopped for item {item.Index}");
                                break;
                            }

                            // 确保最小发送间隔
                            var timeSinceLastSend = DateTime.Now - lastSendTime;
                            if (timeSinceLastSend.TotalMilliseconds < MIN_SEND_INTERVAL)
                            {
                                var waitTime = MIN_SEND_INTERVAL - (int)timeSinceLastSend.TotalMilliseconds;
                                await Task.Delay(waitTime);
                            }

                            AppLogger.Info($"RawSendViewModel.SendListAsync: Sending parallel packet {i + 1}/{item.Count} for item {item.Index}");
                            bool success = await _serialService.SendDataAsync(data);
                            lastSendTime = DateTime.Now;

                            if (!success)
                            {
                                allSuccess = false;
                                AppLogger.Warn($"RawSendViewModel.SendListAsync: Parallel send failed for item {item.Index}, packet {i + 1}");
                                if (StopOnFailure)
                                {
                                    AppLogger.Info($"RawSendViewModel.SendListAsync: Stopping parallel send on failure for item {item.Index}");
                                    break;
                                }
                            }

                            // 等待指令自己的间隔（如果是多次发送）
                            if (i < item.Count - 1 && item.Interval > 0)
                            {
                                AppLogger.Info($"RawSendViewModel.SendListAsync: Waiting {item.Interval}ms before next packet for item {item.Index}");
                                await Task.Delay(item.Interval);
                            }
                        }

                        item.Status = allSuccess ? SendStatus.Success : SendStatus.Failed;
                        AppLogger.Info($"RawSendViewModel.SendListAsync: Parallel send completed for item {item.Index}, status: {item.Status}");
                    }).ToArray();

                    await Task.WhenAll(parallelTasks);
                    Console.WriteLine("SendListAsync: 并行发送完成");
                    AppLogger.Info("RawSendViewModel.SendListAsync: Parallel send completed");
                }
                else
                {
                    Console.WriteLine("SendListAsync: 开始顺序发送");
                    AppLogger.Info("RawSendViewModel.SendListAsync: Starting sequential send");
                    // 顺序发送
                    foreach (var item in itemsToSend)
                    {
                        Console.WriteLine($"SendListAsync: 检查 IsSending = {IsSending}");
                        if (!IsSending)
                        {
                            Console.WriteLine("SendListAsync: 发送被用户停止");
                            AppLogger.Info("RawSendViewModel.SendListAsync: Sending stopped by user");
                            break;
                        }
                        Console.WriteLine($"SendListAsync: 发送项目 {item.Index}");
                        AppLogger.Info($"RawSendViewModel.SendListAsync: Sending item {item.Index}");
                        await SendItemAsync(item);
                        Console.WriteLine($"SendListAsync: 项目 {item.Index} 发送完成");
                        AppLogger.Info($"RawSendViewModel.SendListAsync: Item {item.Index} send completed");
                    }
                    Console.WriteLine("SendListAsync: 顺序发送完成");
                    AppLogger.Info("RawSendViewModel.SendListAsync: Sequential send completed");
                }
            }
            finally
            {
                IsSending = false;
                Console.WriteLine("SendListAsync: 设置 IsSending = false");
                AppLogger.Info("RawSendViewModel.SendListAsync: Set IsSending to false");
            }
        }

        /// <summary>停止发送</summary>
        private void StopSending()
        {
            IsSending = false;
            _sendTimer.Stop();
        }

        /// <summary>全选</summary>
        private void SelectAll()
        {
            foreach (var item in SendItems)
            {
                item.IsSelected = true;
            }
        }

        /// <summary>反选</summary>
        private void SelectInverse()
        {
            foreach (var item in SendItems)
            {
                item.IsSelected = !item.IsSelected;
            }
        }

        /// <summary>上移</summary>
        private void MoveUp()
        {
            var selectedItems = SendItems.Where(item => item.IsSelected).OrderBy(item => SendItems.IndexOf(item)).ToList();
            foreach (var item in selectedItems)
            {
                int index = SendItems.IndexOf(item);
                if (index > 0)
                {
                    SendItems.Move(index, index - 1);
                }
            }
        }

        /// <summary>下移</summary>
        private void MoveDown()
        {
            var selectedItems = SendItems.Where(item => item.IsSelected).OrderByDescending(item => SendItems.IndexOf(item)).ToList();
            foreach (var item in selectedItems)
            {
                int index = SendItems.IndexOf(item);
                if (index < SendItems.Count - 1)
                {
                    SendItems.Move(index, index + 1);
                }
            }
        }

        /// <summary>删除选中项</summary>
        private void DeleteSelected()
        {
            var selectedItems = SendItems.Where(item => item.IsSelected).ToList();
            foreach (var item in selectedItems)
            {
                SendItems.Remove(item);
            }

            // 删除后重新编号
            RenumberItems();
        }

        /// <summary>重新编号项目</summary>
        private void RenumberItems()
        {
            for (int i = 0; i < SendItems.Count; i++)
            {
                SendItems[i].Index = i + 1;
            }
            _nextItemIndex = SendItems.Count + 1;
        }

        /// <summary>导入项目</summary>
        private void ImportItems()
        {
            // TODO: 实现导入功能
        }

        /// <summary>导出项目</summary>
        private void ExportItems()
        {
            // TODO: 实现导出功能
        }

        /// <summary>发送单个项目</summary>
        private async Task SendItemAsync(SendItem item)
        {
            AppLogger.Info($"RawSendViewModel.SendItemAsync: STARTING send for item {item.Index}, data: {item.Data}, count: {item.Count}, interval: {item.Interval}");

            item.Status = SendStatus.Sending;
            AppLogger.Info($"RawSendViewModel.SendItemAsync: Set status to Sending for item {item.Index}");

            try
            {
                var data = ParseData(item.Data, item.Type);
                if (data != null)
                {
                    AppLogger.Info($"RawSendViewModel.SendItemAsync: Parsed data for item {item.Index}: {BitConverter.ToString(data)}");

                    bool allSuccess = true;

                    for (int i = 0; i < item.Count; i++)
                    {
                        if (!IsSending)
                        {
                            AppLogger.Info($"RawSendViewModel.SendItemAsync: Sending stopped for item {item.Index}");
                            break;
                        }

                        AppLogger.Info($"RawSendViewModel.SendItemAsync: Sending packet {i + 1}/{item.Count} for item {item.Index}");
                        bool success = await _serialService.SendDataAsync(data);
                        AppLogger.Info($"RawSendViewModel.SendItemAsync: Send result for item {item.Index}, packet {i + 1}: {success}");

                        if (!success)
                        {
                            allSuccess = false;
                            AppLogger.Warn($"RawSendViewModel.SendItemAsync: Send failed for item {item.Index}, packet {i + 1}");
                            if (StopOnFailure)
                            {
                                AppLogger.Info($"RawSendViewModel.SendItemAsync: Stopping on failure for item {item.Index}");
                                break;
                            }
                        }

                        if (i < item.Count - 1 && item.Interval > 0)
                        {
                            AppLogger.Info($"RawSendViewModel.SendItemAsync: Waiting {item.Interval}ms before next packet for item {item.Index}");
                            await Task.Delay(item.Interval);
                        }
                    }

                    item.Status = allSuccess ? SendStatus.Success : SendStatus.Failed;
                    AppLogger.Info($"RawSendViewModel.SendItemAsync: COMPLETED send for item {item.Index}, status: {item.Status}, allSuccess: {allSuccess}");
                }
                else
                {
                    AppLogger.Error($"RawSendViewModel.SendItemAsync: Failed to parse data for item {item.Index}");
                    item.Status = SendStatus.Failed;
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error($"RawSendViewModel.SendItemAsync: Exception occurred for item {item.Index}", ex);
                item.Status = SendStatus.Failed;
            }
        }

        /// <summary>测试用的公开发送方法</summary>
        public async Task TestSendListAsync()
        {
            await SendListAsync();
        }
        private byte[]? ParseData(string data, SendType type)
        {
            AppLogger.Info($"RawSendViewModel.ParseData: Parsing data '{data}' as {type}");

            if (type == SendType.ASCII)
            {
                var result = System.Text.Encoding.ASCII.GetBytes(data);
                AppLogger.Info($"RawSendViewModel.ParseData: ASCII parsed to {result.Length} bytes: {BitConverter.ToString(result)}");
                return result;
            }
            else
            {
                var result = ParseHexString(data);
                if (result != null)
                {
                    AppLogger.Info($"RawSendViewModel.ParseData: HEX parsed to {result.Length} bytes: {BitConverter.ToString(result)}");
                }
                else
                {
                    AppLogger.Error($"RawSendViewModel.ParseData: Failed to parse HEX data '{data}'");
                }
                return result;
            }
        }

        /// <summary>定时器事件</summary>
        private void OnSendTimerTick(object? sender, EventArgs e)
        {
            // TODO: 实现定时发送逻辑
        }

        /// <summary>清空显示</summary>
        private void ClearDisplay()
        {
            DisplayData = string.Empty;
        }

        /// <summary>更新显示数据</summary>
        private void UpdateDisplayData()
        {
            // TODO: 根据当前显示模式重新格式化已有的数据
            // 这里可以实现显示模式的切换逻辑
        }

        /// <summary>添加接收数据到显示</summary>
        public void AddReceivedData(byte[] data)
        {
            // 确保在UI线程上执行
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                AppLogger.Info($"RawSendViewModel.AddReceivedData: Received {data.Length} bytes: {BitConverter.ToString(data)}");

                string formattedData;
                if (IsDisplayAsciiMode)
                {
                    formattedData = System.Text.Encoding.ASCII.GetString(data);
                    // 过滤不可见字符
                    formattedData = new string(formattedData.Where(c => c >= 32 || c == 10 || c == 13).ToArray());
                    AppLogger.Info($"RawSendViewModel.AddReceivedData: ASCII formatted: '{formattedData}'");
                }
                else
                {
                    formattedData = BitConverter.ToString(data).Replace("-", " ");
                    AppLogger.Info($"RawSendViewModel.AddReceivedData: HEX formatted: {formattedData}");
                }

                // 添加时间戳和方向标识
                string timestamp = DateTime.Now.ToString("[HH:mm:ss.fff] ");
                string direction = "[Rx] ";
                string newData = timestamp + direction + formattedData + Environment.NewLine;

                // 限制显示长度
                DisplayData += newData;
                if (DisplayData.Length > MaxDisplayLength)
                {
                    int startIndex = DisplayData.Length - MaxDisplayLength;
                    int newlineIndex = DisplayData.IndexOf('\n', startIndex);
                    if (newlineIndex > 0)
                    {
                        DisplayData = DisplayData.Substring(newlineIndex + 1);
                    }
                }

                AppLogger.Info($"RawSendViewModel.AddReceivedData: DisplayData updated, current length: {DisplayData.Length}");
            });
        }

        /// <summary>添加发送数据到显示</summary>
        public void AddSentData(byte[] data)
        {
            // 确保在UI线程上执行
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                AppLogger.Info($"RawSendViewModel.AddSentData: Sent {data.Length} bytes: {BitConverter.ToString(data)}");

                string formattedData;
                if (IsDisplayAsciiMode)
                {
                    formattedData = System.Text.Encoding.ASCII.GetString(data);
                    // 过滤不可见字符
                    formattedData = new string(formattedData.Where(c => c >= 32 || c == 10 || c == 13).ToArray());
                    AppLogger.Info($"RawSendViewModel.AddSentData: ASCII formatted: '{formattedData}'");
                }
                else
                {
                    formattedData = BitConverter.ToString(data).Replace("-", " ");
                    AppLogger.Info($"RawSendViewModel.AddSentData: HEX formatted: {formattedData}");
                }

                // 添加时间戳和方向标识
                string timestamp = DateTime.Now.ToString("[HH:mm:ss.fff] ");
                string direction = "[Tx] ";
                string newData = timestamp + direction + formattedData + Environment.NewLine;

                // 限制显示长度
                DisplayData += newData;
                if (DisplayData.Length > MaxDisplayLength)
                {
                    int startIndex = DisplayData.Length - MaxDisplayLength;
                    int newlineIndex = DisplayData.IndexOf('\n', startIndex);
                    if (newlineIndex > 0)
                    {
                        DisplayData = DisplayData.Substring(newlineIndex + 1);
                    }
                }

                AppLogger.Info($"RawSendViewModel.AddSentData: DisplayData updated, current length: {DisplayData.Length}");
            });
        }

        /// <summary>解析十六进制字符串</summary>
        private byte[]? ParseHexString(string hexString)
        {
            try
            {
                // 移除所有空格和换行符
                hexString = Regex.Replace(hexString, @"\s+", "");

                if (hexString.Length % 2 != 0)
                {
                    System.Diagnostics.Debug.WriteLine("十六进制字符串长度必须为偶数");
                    return null;
                }

                byte[] data = new byte[hexString.Length / 2];
                for (int i = 0; i < data.Length; i++)
                {
                    string byteStr = hexString.Substring(i * 2, 2);
                    if (!byte.TryParse(byteStr, System.Globalization.NumberStyles.HexNumber, null, out data[i]))
                    {
                        System.Diagnostics.Debug.WriteLine($"无效的十六进制字符: {byteStr}");
                        return null;
                    }
                }

                return data;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"解析十六进制字符串失败: {ex.Message}");
                return null;
            }
        }
    }
}
