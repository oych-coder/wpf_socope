using System.Collections.ObjectModel;
using serial_scope_wpf.Models;

namespace serial_scope_wpf.ViewModels
{
    public sealed class DbcSendViewModel
    {
        public ObservableCollection<DbcMessageViewModel> DbcMessages { get; } = new ObservableCollection<DbcMessageViewModel>();
        public ObservableCollection<DbcSendFrameViewModel> SendFrames { get; } = new ObservableCollection<DbcSendFrameViewModel>();
        public ObservableCollection<DbcSignalItemViewModel> SignalItems { get; } = new ObservableCollection<DbcSignalItemViewModel>();

        public DbcSendViewModel()
        {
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
                B1 = "00",
                B2 = "00",
                B3 = "00",
                B4 = "00",
                B5 = "00",
                B6 = "00",
                B7 = "00",
                B8 = "00",
            }));
        }
    }
}
