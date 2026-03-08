using serial_scope_wpf.Helpers;
using serial_scope_wpf.Models;
using serial_scope_wpf.Services;
using serial_scope_wpf.ViewModels.Base;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text.RegularExpressions;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// 普通发送页面 ViewModel
    /// 支持高级发送功能：列表发送、批量发送、发送控制等
    /// </summary>
    public sealed class RawSendViewModel : ObservableObject, IDisposable
    {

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


        // ── 命令 ──
        public RelayCommand AddToListCommand { get; }
        public AsyncRelayCommand SendImmediatelyCommand { get; }
        public RelayCommand ToggleSendListCommand { get; }
        public RelayCommand MoveUpCommand { get; }
        public RelayCommand MoveDownCommand { get; }
        public RelayCommand DeleteSelectedCommand { get; }
        public RelayCommand ClearListCommand { get; }
        public AsyncRelayCommand SendSingleItemCommand { get; }

        public RawSendViewModel(ISerialService serialService, ISendListConfigService sendListConfigService)
        {
            _serialService = serialService ?? throw new ArgumentNullException(nameof(serialService));
            _sendListConfigService = sendListConfigService ?? throw new ArgumentNullException(nameof(sendListConfigService));

            // 默认不处于发送状态
            IsSending = false;

            AddToListCommand = new RelayCommand(_ => AddToList());
            SendImmediatelyCommand = new AsyncRelayCommand(async _ => await SendImmediatelyAsync());
            ToggleSendListCommand = new RelayCommand(_ => ToggleSendList());
            MoveUpCommand = new RelayCommand(_ => MoveUp());
            MoveDownCommand = new RelayCommand(_ => MoveDown());
            DeleteSelectedCommand = new RelayCommand(_ => DeleteSelected());
            ClearListCommand = new RelayCommand(_ => ClearList());
            SendSingleItemCommand = new AsyncRelayCommand(async param => await SendSingleItemAsync(param as SendItem));

            // 监听发送列表变化
            SendItems.CollectionChanged += OnSendItemsCollectionChanged;

            // 异步加载已保存的发送列表
            _ = Task.Run(async () => await LoadSavedSendItemsAsync());
        }

        /// <summary>合并发送/停止为一个切换命令</summary>
        private void ToggleSendList()
        {
            if (IsSending)
            {
                StopSending();
                return;
            }

            _ = SendListAsync();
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
                    IsSending = false;
                });
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"RawSendViewModel.LoadSavedSendItemsAsync failed | {ex}");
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
            _saveCts?.Dispose();  // 释放旧 CTS，避免内存泄漏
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
                DebugLog.WriteLine($"RawSendViewModel.SaveSendItemsAsync failed | {ex}");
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
                DebugLog.WriteLine("RawSendViewModel.SendImmediatelyAsync: DataContent is empty");
                return;
            }

            IsSending = true;
            try
            {
                var data = ParseData(DataContent, SendType);
                if (data == null)
                {
                    DebugLog.WriteLine("RawSendViewModel.SendImmediatelyAsync: Failed to parse data");
                    return;
                }

                DebugLog.WriteLine($"RawSendViewModel.SendImmediatelyAsync: Parsed data ({data.Length} bytes): {BitConverter.ToString(data)}");

                // 立即发送走串口发送接口，避免假发送
                bool success = await _serialService.SendDataAsync(data).ConfigureAwait(false);
                if (!success)
                {
                    DebugLog.WriteLine("RawSendViewModel.SendImmediatelyAsync: Send operation failed");
                }
                else
                {
                    DebugLog.WriteLine("RawSendViewModel.SendImmediatelyAsync: Send operation completed");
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
            DebugLog.WriteLine("RawSendViewModel.SendListAsync: Requesting send lock for sequential list send");

            // 尝试立刻获取锁，如果已经在发送则直接返回，不排队，避免UI操作被阻塞或重复发送
            if (!await _sendLock.WaitAsync(0).ConfigureAwait(false))
            {
                DebugLog.WriteLine("RawSendViewModel.SendListAsync: Another send is in progress, aborting list send");
                return;
            }

            try
            {
                if (LoopCount > 0)
                {
                    _listLoopCts = new CancellationTokenSource();
                    var token = _listLoopCts.Token;
                    IsSending = true;
                    DebugLog.WriteLine($"RawSendViewModel.SendListAsync: Starting loop for {LoopCount} iterations");

                    for (int i = 0; i < LoopCount; i++)
                    {
                        if (token.IsCancellationRequested || !IsSending)
                        {
                            DebugLog.WriteLine("RawSendViewModel.SendListAsync: Loop cancelled or stopped");
                            break;
                        }

                        DebugLog.WriteLine($"RawSendViewModel.SendListAsync: Loop iteration {i + 1}/{LoopCount}");
                        await SendListCoreAsync(token, isLoop: true).ConfigureAwait(false);

                        if (i < LoopCount - 1)
                        {
                            await Task.Delay(50, token).ConfigureAwait(false);
                        }
                    }

                    IsSending = false;
                    DebugLog.WriteLine("RawSendViewModel.SendListAsync: Loop completed");
                }
            }
            finally
            {
                IsSending = false;
                DebugLog.WriteLine("RawSendViewModel.SendListAsync: Set IsSending to false");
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
        /// 停止所有发送（供模式切换时外部调用）
        /// </summary>
        public void StopAllSending() => StopSending();

        /// <summary>
        /// 列表发送核心逻辑（假定已经持有 _sendLock）
        /// 可被单次发送和循环发送复用
        /// </summary>
        private async Task SendListCoreAsync(System.Threading.CancellationToken token = default, bool isLoop = false)
        {
            // 在持有锁的情况下进行发送
            // 支持再次发送：收集所有选中项（不局限于 Pending），将非正在发送的项重置为 Pending 再逐个发送
            var selectedItems = SendItems.Where(item => item.IsSelected).ToList();

            if (!selectedItems.Any())
            {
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
            DebugLog.WriteLine($"RawSendViewModel.SendListCoreAsync: Prepared {itemsToSend.Count} items to send (Pending)");

            if (!itemsToSend.Any())
            {
                DebugLog.WriteLine("RawSendViewModel.SendListCoreAsync: No pending items to send after preparation");
                return;
            }

            if (!isLoop) IsSending = true;
            DebugLog.WriteLine("RawSendViewModel.SendListCoreAsync: Set IsSending to true");

            DebugLog.WriteLine("RawSendViewModel.SendListCoreAsync: Starting sequential send");

            // 顺序发送
            foreach (var item in itemsToSend)
            {
                if (!IsSending)
                {
                    DebugLog.WriteLine("RawSendViewModel.SendListCoreAsync: Sending stopped by user");
                    break;
                }

                DebugLog.WriteLine($"RawSendViewModel.SendListCoreAsync: Sending item {item.Index}");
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
                        DebugLog.WriteLine("RawSendViewModel.SendListCoreAsync: Delay cancelled by token");
                        break;
                    }
                }

                DebugLog.WriteLine($"RawSendViewModel.SendListCoreAsync: Item {item.Index} send completed");
            }

            DebugLog.WriteLine("RawSendViewModel.SendListCoreAsync: Sequential send completed");

            if (!isLoop) IsSending = false;
            DebugLog.WriteLine("RawSendViewModel.SendListCoreAsync: Set IsSending to false");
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

            DebugLog.WriteLine($"RawSendViewModel.SendSingleItemAsync: Sending single item {item.Index}");

            // 如果正在进行其他发送（列表或单项），则拒绝本次单项发送，避免交错
            if (!await _sendLock.WaitAsync(0).ConfigureAwait(false))
            {
                DebugLog.WriteLine($"RawSendViewModel.SendSingleItemAsync: Cannot send item {item.Index} because another send is in progress");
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
            DebugLog.WriteLine($"RawSendViewModel.SendItemAsync: STARTING send for item {item.Index}, data: {item.Data}, count: {item.Count}, interval: {item.Interval}");

            item.Status = SendStatus.Sending;
            DebugLog.WriteLine($"RawSendViewModel.SendItemAsync: Set status to Sending for item {item.Index}");

            try
            {
                var data = ParseData(item.Data, item.Type);
                if (data != null)
                {
                    DebugLog.WriteLine($"RawSendViewModel.SendItemAsync: Parsed data for item {item.Index}: {BitConverter.ToString(data)}");

                    bool allSuccess = true;

                    for (int i = 0; i < item.Count; i++)
                    {
                        if (!IsSending)
                        {
                            DebugLog.WriteLine($"RawSendViewModel.SendItemAsync: Sending stopped for item {item.Index}");
                            break;
                        }

                        DebugLog.WriteLine($"RawSendViewModel.SendItemAsync: Sending packet {i + 1}/{item.Count} for item {item.Index}");
                        bool success = await _serialService.SendDataAsync(data);
                        DebugLog.WriteLine($"RawSendViewModel.SendItemAsync: Send result for item {item.Index}, packet {i + 1}: {success}");

                        if (!success)
                        {
                            allSuccess = false;
                            DebugLog.WriteLine($"RawSendViewModel.SendItemAsync: Send failed for item {item.Index}, packet {i + 1}");
                        }

                        if (i < item.Count - 1 && item.Interval > 0)
                        {
                            DebugLog.WriteLine($"RawSendViewModel.SendItemAsync: Waiting {item.Interval}ms before next packet for item {item.Index}");
                            await Task.Delay(item.Interval);
                        }
                    }

                    item.Status = allSuccess ? SendStatus.Success : SendStatus.Failed;
                    DebugLog.WriteLine($"RawSendViewModel.SendItemAsync: COMPLETED send for item {item.Index}, status: {item.Status}, allSuccess: {allSuccess}");
                }
                else
                {
                    DebugLog.WriteLine($"RawSendViewModel.SendItemAsync: Failed to parse data for item {item.Index}");
                    item.Status = SendStatus.Failed;
                }
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"RawSendViewModel.SendItemAsync: Exception occurred for item {item.Index} | {ex}");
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
            DebugLog.WriteLine($"RawSendViewModel.ParseData: Parsing data '{data}' as {type}");

            if (type == SendType.ASCII)
            {
                var result = System.Text.Encoding.ASCII.GetBytes(data);
                DebugLog.WriteLine($"RawSendViewModel.ParseData: ASCII parsed to {result.Length} bytes: {BitConverter.ToString(result)}");
                return result;
            }
            else
            {
                var result = ParseHexString(data);
                if (result != null)
                {
                    DebugLog.WriteLine($"RawSendViewModel.ParseData: HEX parsed to {result.Length} bytes: {BitConverter.ToString(result)}");
                }
                else
                {
                    DebugLog.WriteLine($"RawSendViewModel.ParseData: Failed to parse HEX data '{data}'");
                }
                return result;
            }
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

        public void Dispose()
        {
            // 停止发送
            _listLoopCts?.Cancel();
            _listLoopCts?.Dispose();
            _saveCts?.Cancel();
            _saveCts?.Dispose();
            _sendLock?.Dispose();

            // 退订 SendItems 集合变化事件
            SendItems.CollectionChanged -= OnSendItemsCollectionChanged;
            // 退订每个 SendItem 的属性变化事件
            foreach (var item in SendItems)
            {
                item.PropertyChanged -= OnSendItemPropertyChanged;
            }
        }
    }
}
