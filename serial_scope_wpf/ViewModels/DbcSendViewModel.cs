using System.Collections.ObjectModel;
using serial_scope_wpf.Models;
using serial_scope_wpf.ViewModels.Base;
using serial_scope_wpf.Services;
using System.Timers;
using serial_scope_wpf.Infrastructure.Logging;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// DBC 发送页面 ViewModel
    /// 管理帧列表、信号列表、发送命令
    /// </summary>
    public sealed class DbcSendViewModel : ObservableObject
    {
        private string _sendPreviewHex = "AA 55 03 78 01 ...";
        private int _cyclicPeriodMs = 100;
        private bool _isCyclicSending;

        // ── 服务 ──
        private readonly ISignalEncoder _signalEncoder;
        private readonly ISerialService _serialService;
        private readonly IDbcSender _dbcSender;
        private readonly ExternalFileManager _externalFileManager;

        public ObservableCollection<DbcMessageViewModel> DbcMessages { get; } = new();
        public ObservableCollection<DbcSendFrameViewModel> SendFrames { get; } = new();
        public ObservableCollection<DbcSignalItemViewModel> SignalItems { get; } = new();

        /// <summary>发送预览（Hex）</summary>
        public string SendPreviewHex
        {
            get => _sendPreviewHex;
            set => SetProperty(ref _sendPreviewHex, value);
        }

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

        // ── 命令 ──
        public RelayCommand SendOnceCommand { get; }
        public RelayCommand StartCyclicCommand { get; }
        public RelayCommand StopCyclicCommand { get; }
        public RelayCommand AddSendFrameCommand { get; }
        public RelayCommand RemoveSelectedFrameCommand { get; }
        public RelayCommand ClearAllFramesCommand { get; }

        public DbcSendViewModel(ISerialService serialService, IDbcSender dbcSender, ExternalFileManager externalFileManager)
        {
            _signalEncoder = new SignalEncoder();
            _serialService = serialService ?? throw new ArgumentNullException(nameof(serialService));
            _dbcSender = dbcSender ?? throw new ArgumentNullException(nameof(dbcSender));
            _externalFileManager = externalFileManager ?? throw new ArgumentNullException(nameof(externalFileManager));

            SendOnceCommand = new RelayCommand(_ => SendOnce());
            StartCyclicCommand = new RelayCommand(_ => StartCyclic());
            StopCyclicCommand = new RelayCommand(_ => StopCyclic());
            AddSendFrameCommand = new RelayCommand(AddSendFrame);
            RemoveSelectedFrameCommand = new RelayCommand(_ => RemoveSelectedFrame());
            ClearAllFramesCommand = new RelayCommand(_ => ClearAllFrames());

            // 加载DBC消息数据
            LoadDbcMessages();
        }

        /// <summary>
        /// 重新加载DBC消息数据
        /// </summary>
        public void ReloadDbcMessages()
        {
            AppLogger.Info("重新加载DBC消息数据...");
            LoadDbcMessages();
            AppLogger.Info("DBC消息数据重新加载完成");
        }

        /// <summary>
        /// 从加载的DBC文件中加载消息列表
        /// </summary>
        private void LoadDbcMessages()
        {
            try
            {
                AppLogger.Info("开始加载DBC消息数据...");
                var loadedFrames = _externalFileManager.GetLoadedFrames();
                
                if (loadedFrames == null)
                {
                    AppLogger.Warn("ExternalFileManager.GetLoadedFrames() 返回 null");
                    return;
                }
                
                if (loadedFrames.Count == 0)
                {
                    AppLogger.Warn("ExternalFileManager.GetLoadedFrames() 返回空集合");
                    return;
                }

                AppLogger.Info($"找到 {loadedFrames.Count} 个DBC帧，开始转换为消息...");
                DbcMessages.Clear();

                foreach (var frameEntry in loadedFrames)
                {
                    var frameDef = frameEntry.Value;
                    AppLogger.Info($"处理DBC帧: {frameDef.Name}, ID: 0x{frameDef.Id:X}, DLC: {frameDef.Dlc}");
                    
                    var dbcMessage = new DbcMessage
                    {
                        Name = frameDef.Name,
                        IdHex = $"0x{frameDef.Id:X}",
                        Dlc = frameDef.Dlc.ToString()
                    };

                    DbcMessages.Add(new DbcMessageViewModel(dbcMessage));
                    AppLogger.Info($"添加DBC消息: {dbcMessage.Name}");
                }

                AppLogger.Info($"DBC消息加载完成，共加载 {DbcMessages.Count} 个消息");
            }
            catch (Exception ex)
            {
                AppLogger.Error("加载DBC消息时发生错误", ex);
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
        /// 开始周期发送
        /// </summary>
        private async void StartCyclic()
        {
            if (IsCyclicSending)
                return;

            // 检查是否有选中的帧
            var selectedFrames = SendFrames.Where(f => f.IsSelected).ToList();
            if (!selectedFrames.Any())
            {
                // 没有选中任何帧
                return;
            }

            IsCyclicSending = true;

            foreach (var frame in selectedFrames)
            {
                try
                {
                    // 转换为FrameDefinition
                    var frameDef = ConvertToFrameDefinition(frame);
                    
                    // 收集信号值
                    var signalValues = CollectSignalValues();
                    
                    // 使用DBC发送器启动周期发送
                    var success = await _dbcSender.StartPeriodicSendAsync(frameDef, signalValues, CyclicPeriodMs);
                    
                    if (success)
                    {
                        frame.Status = "周期发送中";
                    }
                    else
                    {
                        frame.Status = "启动周期发送失败";
                    }
                }
                catch (Exception ex)
                {
                    frame.Status = $"启动周期发送失败: {ex.Message}";
                }
            }
        }

        /// <summary>
        /// 停止周期发送
        /// </summary>
        private async void StopCyclic()
        {
            if (!IsCyclicSending)
                return;

            IsCyclicSending = false;

            // 停止所有选中帧的周期发送
            var selectedFrames = SendFrames.Where(f => f.IsSelected).ToList();
            foreach (var frame in selectedFrames)
            {
                try
                {
                    var frameDef = ConvertToFrameDefinition(frame);
                    var success = await _dbcSender.StopPeriodicSendAsync(frameDef);
                    
                    if (success)
                    {
                        frame.Status = "已停止";
                    }
                    else
                    {
                        frame.Status = "停止失败";
                    }
                }
                catch (Exception ex)
                {
                    frame.Status = $"停止失败: {ex.Message}";
                }
            }
        }



        /// <summary>
        /// 异步发送选中帧（用于周期发送）
        /// </summary>
        private async Task SendOnceAsync()
        {
            // 获取所有选中的发送帧
            var selectedFrames = SendFrames.Where(f => f.IsSelected).ToList();
            
            if (!selectedFrames.Any())
            {
                return;
            }

            foreach (var frame in selectedFrames)
            {
                try
                {
                    // 转换为FrameDefinition
                    var frameDef = ConvertToFrameDefinition(frame);
                    
                    // 收集信号值
                    var signalValues = CollectSignalValues();
                    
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
        /// 单次发送选中的帧
        /// </summary>
        private async void SendOnce()
        {
            await SendOnceAsync();
        }

        /// <summary>
        /// 将DbcSendFrameViewModel转换为FrameDefinition
        /// </summary>
        private FrameDefinition ConvertToFrameDefinition(DbcSendFrameViewModel frame)
        {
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
                    Length = 8, // 默认8位，实际应该从DBC解析
                    Endianness = 0, // 默认Intel小端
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
        /// 从SignalItems收集信号值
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
                CanType = "CAN",
                SendCount = "1",
                PeriodMs = "1000",
                Status = "无",
                SentCount = "0",
                Dlc = dbcMessage.Dlc,
                // 初始化所有字节为00
                B1 = "00", B2 = "00", B3 = "00", B4 = "00",
                B5 = "00", B6 = "00", B7 = "00", B8 = "00",
            };

            SendFrames.Add(new DbcSendFrameViewModel(sendFrame));
            
            // 选中新创建的帧
            SelectedSendFrame = SendFrames.Last();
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
                    _selectedSendFrame = value;
                    OnPropertyChanged();
                    UpdateSignalItems();
                }
            }
        }

        /// <summary>
        /// 更新信号项列表
        /// </summary>
        private void UpdateSignalItems()
        {
            SignalItems.Clear();
            
            if (_selectedSendFrame == null)
                return;

            // 从DBC数据库中获取选中帧的信号定义
            var loadedFrames = _externalFileManager.GetLoadedFrames();
            if (loadedFrames == null || !loadedFrames.TryGetValue(_selectedSendFrame.MessageName, out var frameDef))
            {
                // 如果找不到对应的帧定义，添加一个提示
                SignalItems.Add(new DbcSignalItemViewModel(new DbcSignalItem
                {
                    Name = "未找到信号定义",
                    RawHex = "00",
                    ActualValue = "0.0",
                    ValueDesc = "请检查DBC文件是否正确加载",
                    Unit = "",
                    Scale = "1.0",
                    Offset = "0.0",
                    StartBit = "0"
                }));
                return;
            }

            // 为每个信号创建信号项
            foreach (var signalDef in frameDef.Signals)
            {
                // 计算当前信号的原始值（这里使用默认值0）
                var rawValue = 0.0;
                var physicalValue = (rawValue - signalDef.Offset) / signalDef.Scale;

                SignalItems.Add(new DbcSignalItemViewModel(new DbcSignalItem
                {
                    Name = signalDef.Name,
                    RawHex = "00",
                    ActualValue = physicalValue.ToString("F2"),
                    ValueDesc = signalDef.Comment,
                    Unit = signalDef.Unit,
                    Scale = signalDef.Scale.ToString("F2"),
                    Offset = signalDef.Offset.ToString("F2"),
                    StartBit = signalDef.StartBit.ToString()
                }));
            }
        }

        /// <summary>
        /// 移除选中的发送帧
        /// </summary>
        private void RemoveSelectedFrame()
        {
            if (SelectedSendFrame != null)
            {
                SendFrames.Remove(SelectedSendFrame);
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
            SelectedSendFrame = null;
            SignalItems.Clear();
        }
    }
}
