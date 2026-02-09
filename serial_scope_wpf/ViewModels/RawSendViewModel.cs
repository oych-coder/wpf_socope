using System.Collections.ObjectModel;
using serial_scope_wpf.Models;
using serial_scope_wpf.ViewModels.Base;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// 普通发送页面 ViewModel
    /// 支持 ASCII / Hex 格式切换，单次/周期发送，发送历史记录
    /// </summary>
    public sealed class RawSendViewModel : ObservableObject
    {
        private bool _isAsciiMode = true;
        private string _inputText = string.Empty;
        private int _periodMs = 100;
        private bool _isCyclicSending;

        /// <summary>发送历史记录</summary>
        public ObservableCollection<RawSendHistoryViewModel> SendHistory { get; } = new();

        /// <summary>是否 ASCII 模式（false 为 Hex 模式）</summary>
        public bool IsAsciiMode
        {
            get => _isAsciiMode;
            set => SetProperty(ref _isAsciiMode, value);
        }

        /// <summary>发送输入框内容</summary>
        public string InputText
        {
            get => _inputText;
            set => SetProperty(ref _inputText, value);
        }

        /// <summary>周期发送间隔（毫秒）</summary>
        public int PeriodMs
        {
            get => _periodMs;
            set => SetProperty(ref _periodMs, value);
        }

        /// <summary>是否正在周期发送</summary>
        public bool IsCyclicSending
        {
            get => _isCyclicSending;
            set => SetProperty(ref _isCyclicSending, value);
        }

        // ── 空命令占位，阶段2接入串口服务后实现 ──
        public RelayCommand SendCommand { get; }
        public RelayCommand StartCyclicCommand { get; }
        public RelayCommand StopCyclicCommand { get; }
        public RelayCommand ClearHistoryCommand { get; }

        public RawSendViewModel()
        {
            SendCommand = new RelayCommand(_ => { /* 阶段2实现 */ });
            StartCyclicCommand = new RelayCommand(_ => { /* 阶段2实现 */ });
            StopCyclicCommand = new RelayCommand(_ => { /* 阶段2实现 */ });
            ClearHistoryCommand = new RelayCommand(_ => SendHistory.Clear());

            // Mock 发送历史
            SendHistory.Add(new RawSendHistoryViewModel(new RawSendHistory
            {
                Index = 1, TimeStamp = "12:00:00.120", Content = "AA 55 01 02 03", Length = 5
            }));
            SendHistory.Add(new RawSendHistoryViewModel(new RawSendHistory
            {
                Index = 2, TimeStamp = "12:00:01.350", Content = "AT+MODE=1\\r\\n", Length = 12
            }));
        }
    }
}
