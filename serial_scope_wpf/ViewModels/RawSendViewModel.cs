using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using System.Windows;
using serial_scope_wpf.Models;
using serial_scope_wpf.ViewModels.Base;
using serial_scope_wpf.Services;
using serial_scope_wpf.Infrastructure.Logging;
using System.Collections.Specialized;
using System.ComponentModel;
using System;
using System.Linq;
using System.Threading.Tasks;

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
    private readonly ISendListConfigService _sendListConfigService;
    private CancellationTokenSource? _saveCts;
    // 防止同时发起多个并发发送（列表发送和单项发送互斥）
    private readonly System.Threading.SemaphoreSlim _sendLock = new(1, 1);

        // 循环发送相关
        private CancellationTokenSource? _listLoopCts;
        private int _loopCount = 1;
        /// <summary>列表循环次数（>=1），1表示只发送一次</summary>
        public int LoopCount
        {
            get => _loopCount;
            set => SetProperty(ref _loopCount, value);
        }

        // 数据发送配置
        private SendType _sendType = SendType.HEX;
    // 发送次数目前由发送列表项控制，保留字段会造成未使用警告
        private string _dataContent = "00 11 22 33 44 55 66 77";
        private int _sendInterval = 0;

        // 发送控制
        private bool _isSending;
        private int _nextItemIndex = 1;

        /// <summary>发送列表</summary>
        public ObservableCollection<SendItem> SendItems { get; } = new();

        /// <summary>当前选中的项目</summary>
        private SendItem? _selectedItem;
        public SendItem? SelectedItem
        {
            get => _selectedItem;
            set => SetProperty(ref _selectedItem, value);
        }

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
        /// <summary>发送间隔（毫秒）</summary>
        public int SendInterval
        {
            get => _sendInterval;
            set => SetProperty(ref _sendInterval, value);
        }

        /// <summary>是否正在发送</summary>
        public bool IsSending
        {
            get => _isSending;
            set
            {
                SetProperty(ref _isSending, value);
            }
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
        public AsyncRelayCommand ToggleSendListCommand { get; }
        public RelayCommand MoveUpCommand { get; }
        public RelayCommand MoveDownCommand { get; }
        public RelayCommand DeleteSelectedCommand { get; }
        public RelayCommand ClearListCommand { get; }
        public RelayCommand ClearDisplayCommand { get; }
        public AsyncRelayCommand SendSingleItemCommand { get; }

        public RawSendViewModel(ISerialService serialService, ISendListConfigService sendListConfigService)
        {
            _serialService = serialService ?? throw new ArgumentNullException(nameof(serialService));
            _sendListConfigService = sendListConfigService ?? throw new ArgumentNullException(nameof(sendListConfigService));

            AddToListCommand = new RelayCommand(_ => AddToList());
            SendImmediatelyCommand = new AsyncRelayCommand(async _ => await SendImmediatelyAsync());
            ToggleSendListCommand = new AsyncRelayCommand(async _ => await ToggleSendListAsync());
            MoveUpCommand = new RelayCommand(_ => MoveUp());
            MoveDownCommand = new RelayCommand(_ => MoveDown());
            DeleteSelectedCommand = new RelayCommand(_ => DeleteSelected());
            ClearListCommand = new RelayCommand(_ => ClearList());
            ClearDisplayCommand = new RelayCommand(_ => ClearDisplay());
            SendSingleItemCommand = new AsyncRelayCommand(async param => await SendSingleItemAsync(param as SendItem));

            // 监听发送列表变化
            SendItems.CollectionChanged += OnSendItemsCollectionChanged;

            // 异步加载已保存的发送列表
            _ = Task.Run(async () => await LoadSavedSendItemsAsync());
        }

        /// <summary>合并发送/停止为一个切换命令</summary>
        private async Task ToggleSendListAsync()
        {
            if (IsSending)
            {
                StopSending();
            }
            else
            {
                await SendListAsync();
            }
        }

        private async Task LoadSavedSendItemsAsync()
        {
            try
            {
                var configs = await _sendListConfigService.LoadRawSendItemsAsync().ConfigureAwait(false);
                if (configs.Count == 0)
                {
                    return;
                }

                await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    SendItems.Clear();
                    foreach (var cfg in configs)
                    {
                        var item = new SendItem
                        {
                            Index = cfg.Index,
                            Data = cfg.Data ?? string.Empty,
                            Type = cfg.Type,
                            Length = CalculateLength(cfg.Data ?? string.Empty, cfg.Type),
                            Interval = cfg.Interval,
                            Count = cfg.Count <= 0 ? 1 : cfg.Count,
                            Status = SendStatus.Pending,
                            IsSelected = cfg.IsSelected
                        };
                        SendItems.Add(item);
                    }

                    _nextItemIndex = SendItems.Count > 0 ? SendItems.Max(i => i.Index) + 1 : 1;
                });
            }
            catch (Exception ex)
            {
                AppLogger.Error("RawSendViewModel.LoadSavedSendItemsAsync failed", ex);
            }
        }

        private void OnSendItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null)
            {
                foreach (SendItem item in e.NewItems)
                {
                    item.PropertyChanged += OnSendItemPropertyChanged;
                }
            }

            if (e.OldItems != null)
            {
                foreach (SendItem item in e.OldItems)
                {
                    item.PropertyChanged -= OnSendItemPropertyChanged;
                }
            }

            ScheduleSaveSendItems();
        }

        private void OnSendItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(e.PropertyName))
            {
                return;
            }

            if (e.PropertyName == nameof(SendItem.Status) || e.PropertyName == nameof(SendItem.StatusText))
            {
                return;
            }

            ScheduleSaveSendItems();
        }

        private void ScheduleSaveSendItems()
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
                        await SaveSendItemsAsync().ConfigureAwait(false);
                    }
                }
                catch (TaskCanceledException)
                {
                    // ignore
                }
            });
        }

        private async Task SaveSendItemsAsync()
        {
            try
            {
                var configs = SendItems.Select(item => new RawSendItemConfig
                {
                    Index = item.Index,
                    Data = item.Data ?? string.Empty,
                    Type = item.Type,
                    Interval = item.Interval,
                    Count = item.Count,
                    IsSelected = item.IsSelected
                }).ToList();

                await _sendListConfigService.SaveRawSendItemsAsync(configs).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                AppLogger.Error("RawSendViewModel.SaveSendItemsAsync failed", ex);
            }
        }

        private static int CalculateLength(string data, SendType type)
        {
            if (string.IsNullOrWhiteSpace(data))
            {
                return 0;
            }

            if (type == SendType.ASCII)
            {
                return data.Length;
            }

            var hexString = Regex.Replace(data, @"\s+", "");
            return hexString.Length / 2;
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
                Interval = SendInterval,
                Status = SendStatus.Pending,
                IsSelected = true  // 新添加的项目默认勾选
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

                // 立即发送走串口发送接口，避免假发送
                bool success = await _serialService.SendDataAsync(data).ConfigureAwait(false);
                if (!success)
                {
                    AppLogger.Warn("RawSendViewModel.SendImmediatelyAsync: Send operation failed");
                }
                else
                {
                    AppLogger.Info("RawSendViewModel.SendImmediatelyAsync: Send operation completed");
                }
            }
            finally
            {
                IsSending = false;
            }
        }

        /// <summary>列表发送</summary>
        private async Task SendListAsync()
        {
            AppLogger.Info("RawSendViewModel.SendListAsync: Requesting send lock for sequential list send");

            // 尝试立刻获取锁，如果已经在发送则直接返回，不排队，避免UI操作被阻塞或重复发送
            if (!await _sendLock.WaitAsync(0).ConfigureAwait(false))
            {
                AppLogger.Warn("RawSendViewModel.SendListAsync: Another send is in progress, aborting list send");
                return;
            }

            try
            {
                if (LoopCount>0)
                {
                    _listLoopCts = new CancellationTokenSource();
                    var token = _listLoopCts.Token;
                    IsSending = true;
                    AppLogger.Info($"RawSendViewModel.SendListAsync: Starting loop for {LoopCount} iterations");

                    for (int i = 0; i < LoopCount; i++)
                    {
                        if (token.IsCancellationRequested || !IsSending)
                        {
                            AppLogger.Info("RawSendViewModel.SendListAsync: Loop cancelled or stopped");
                            break;
                        }

                        AppLogger.Info($"RawSendViewModel.SendListAsync: Loop iteration {i + 1}/{LoopCount}");
                        await SendListCoreAsync(token, isLoop: true).ConfigureAwait(false);

                        if (i < LoopCount - 1)
                        {
                            await Task.Delay(50, token).ConfigureAwait(false);
                        }
                    }

                    IsSending = false;
                    AppLogger.Info("RawSendViewModel.SendListAsync: Loop completed");
                }
            }
            finally
            {
                IsSending = false;
                AppLogger.Info("RawSendViewModel.SendListAsync: Set IsSending to false");
                _sendLock.Release();
            }
        }

        /// <summary>停止发送</summary>
        private void StopSending()
        {
            IsSending = false;
            _listLoopCts?.Cancel();
        }

        /// <summary>
        /// 列表发送核心逻辑（假定已经持有 _sendLock）
        /// 可被单次发送和循环发送复用
        /// </summary>
        private async Task SendListCoreAsync(System.Threading.CancellationToken token = default, bool isLoop = false)
        {
            // 在持有锁的情况下进行发送
            // 支持再次发送：收集所有选中项（不局限于 Pending），将非正在发送的项重置为 Pending 再逐个发送
            var selectedItems = SendItems.Where(item => item.IsSelected).ToList();
            AppLogger.Info($"RawSendViewModel.SendListCoreAsync: Found {selectedItems.Count} selected items");

            if (!selectedItems.Any())
            {
                AppLogger.Info("RawSendViewModel.SendListCoreAsync: No selected items to send");
                return;
            }

            // 将非发送中的项目状态重置为 Pending，这样用户再次点击列表发送会重发成功/失败的项
            // 在循环模式下，总是重置所有选中项为 Pending，确保每次循环都重新发送
            foreach (var it in selectedItems)
            {
                if (it.Status != SendStatus.Sending)
                {
                    it.Status = SendStatus.Pending;
                }
            }

            // 只发送处于 Pending 的项（会跳过仍在 Sending 的项）
            var itemsToSend = selectedItems.Where(item => item.Status == SendStatus.Pending).ToList();
            AppLogger.Info($"RawSendViewModel.SendListCoreAsync: Prepared {itemsToSend.Count} items to send (Pending)");

            if (!itemsToSend.Any())
            {
                AppLogger.Info("RawSendViewModel.SendListCoreAsync: No pending items to send after preparation");
                return;
            }

            if (!isLoop) IsSending = true;
            AppLogger.Info("RawSendViewModel.SendListCoreAsync: Set IsSending to true");

            AppLogger.Info("RawSendViewModel.SendListCoreAsync: Starting sequential send");

            // 顺序发送
            foreach (var item in itemsToSend)
            {
                if (!IsSending)
                {
                    AppLogger.Info("RawSendViewModel.SendListCoreAsync: Sending stopped by user");
                    break;
                }

                AppLogger.Info($"RawSendViewModel.SendListCoreAsync: Sending item {item.Index}");
                await SendItemAsync(item).ConfigureAwait(false);

                // respect per-item interval between sends
                if (item.Interval > 0)
                {
                    try
                    {
                        await Task.Delay(item.Interval, token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        AppLogger.Info("RawSendViewModel.SendListCoreAsync: Delay cancelled by token");
                        break;
                    }
                }

                AppLogger.Info($"RawSendViewModel.SendListCoreAsync: Item {item.Index} send completed");
            }

            AppLogger.Info("RawSendViewModel.SendListCoreAsync: Sequential send completed");

            if (!isLoop) IsSending = false;
            AppLogger.Info("RawSendViewModel.SendListCoreAsync: Set IsSending to false");
        }

        /// <summary>上移</summary>
        private void MoveUp()
        {
            if (SelectedItem == null) return;

            int index = SendItems.IndexOf(SelectedItem);
            if (index > 0)
            {
                SendItems.Move(index, index - 1);
                // 移动后重新编号
                RenumberItems();
            }
        }

        /// <summary>下移</summary>
        private void MoveDown()
        {
            if (SelectedItem == null) return;

            int index = SendItems.IndexOf(SelectedItem);
            if (index < SendItems.Count - 1)
            {
                SendItems.Move(index, index + 1);
                // 移动后重新编号
                RenumberItems();
            }
        }

        /// <summary>删除选中项</summary>
        private void DeleteSelected()
        {
            if (SelectedItem == null) return;

            SendItems.Remove(SelectedItem);
            SelectedItem = null;

            // 删除后重新编号
            RenumberItems();
        }

        /// <summary>清空列表</summary>
        private void ClearList()
        {
            SendItems.Clear();
            _nextItemIndex = 1;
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

        /// <summary>发送单个项目</summary>
        private async Task SendSingleItemAsync(SendItem? item)
        {
            if (item == null) return;

            AppLogger.Info($"RawSendViewModel.SendSingleItemAsync: Sending single item {item.Index}");

            // 如果正在进行其他发送（列表或单项），则拒绝本次单项发送，避免交错
            if (!await _sendLock.WaitAsync(0).ConfigureAwait(false))
            {
                AppLogger.Warn($"RawSendViewModel.SendSingleItemAsync: Cannot send item {item.Index} because another send is in progress");
                return;
            }

            try
            {
                IsSending = true;
                await SendItemAsync(item).ConfigureAwait(false);
            }
            finally
            {
                IsSending = false;
                _sendLock.Release();
            }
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

        /// <summary>测试用的公开发送单个项目方法</summary>
        public async Task TestSendSingleItemAsync(SendItem item)
        {
            await SendSingleItemAsync(item);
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
            // 注意：此方法已在UI线程调用，无需Dispatcher.Invoke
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
        }

        /// <summary>添加发送数据到显示</summary>
        public void AddSentData(byte[] data)
        {
            // 注意：此方法已在UI线程调用，无需Dispatcher.Invoke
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
