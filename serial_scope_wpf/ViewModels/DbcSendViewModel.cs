using System.Collections.ObjectModel;
using serial_scope_wpf.Models;
using serial_scope_wpf.ViewModels.Base;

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

        public DbcSendViewModel()
        {
            SendOnceCommand = new RelayCommand(_ => { /* 阶段5c实现 */ });
            StartCyclicCommand = new RelayCommand(_ => { IsCyclicSending = true; /* 阶段5c实现 */ });
            StopCyclicCommand = new RelayCommand(_ => { IsCyclicSending = false; /* 阶段5c实现 */ });

            // Mock 数据
            DbcMessages.Add(new DbcMessageViewModel(new DbcMessage { Name = "BL_Body", IdHex = "0x318", Dlc = "8", Comment = "" }));

            SendFrames.Add(new DbcSendFrameViewModel(new DbcSendFrame
            {
                IsSelected = true,
                MessageName = "BL_BLE_BLECo...",
                IdHex = "0000001F",
                CanType = "CAN",
                SendCount = "1",
                PeriodMs = "1000",
                Status = "无",
                SentCount = "0",
                Dlc = "64",
                B1 = "00", B2 = "00", B3 = "00", B4 = "00",
                B5 = "00", B6 = "00", B7 = "00", B8 = "00",
            }));
        }
    }
}
