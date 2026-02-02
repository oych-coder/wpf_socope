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
            DbcMessages.Add(new DbcMessageViewModel(new DbcMessage { Name = "BL_LDCU", IdHex = "0x319", Dlc = "24", Comment = "" }));
            DbcMessages.Add(new DbcMessageViewModel(new DbcMessage { Name = "BL_BLE_Foo", IdHex = "0x32C", Dlc = "64", Comment = "" }));
            DbcMessages.Add(new DbcMessageViewModel(new DbcMessage { Name = "BL_BLE_Bar", IdHex = "0x32D", Dlc = "64", Comment = "" }));
            DbcMessages.Add(new DbcMessageViewModel(new DbcMessage { Name = "BL_BLE_RSSI", IdHex = "0x33F", Dlc = "16", Comment = "" }));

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
            SendFrames.Add(new DbcSendFrameViewModel(new DbcSendFrame
            {
                IsSelected = true,
                MessageName = "BL_BLE_TBOX_...",
                IdHex = "0000002A",
                CanType = "CAN",
                SendCount = "1",
                PeriodMs = "1000",
                Status = "无",
                SentCount = "0",
                Dlc = "8",
                B1 = "00",
                B2 = "00",
                B3 = "00",
                B4 = "00",
                B5 = "00",
                B6 = "00",
                B7 = "00",
                B8 = "00",
            }));
            SendFrames.Add(new DbcSendFrameViewModel(new DbcSendFrame
            {
                IsSelected = true,
                MessageName = "BL_TBOX_BLE_...",
                IdHex = "00000082",
                CanType = "CAN",
                SendCount = "1",
                PeriodMs = "1000",
                Status = "无",
                SentCount = "0",
                Dlc = "8",
                B1 = "00",
                B2 = "00",
                B3 = "00",
                B4 = "00",
                B5 = "00",
                B6 = "00",
                B7 = "00",
                B8 = "00",
            }));
            SendFrames.Add(new DbcSendFrameViewModel(new DbcSendFrame
            {
                IsSelected = true,
                MessageName = "BL_BLE_R_RSSI...",
                IdHex = "0000033F",
                CanType = "CAN",
                SendCount = "1",
                PeriodMs = "40",
                Status = "无",
                SentCount = "0",
                Dlc = "16",
                B1 = "FE",
                B2 = "00",
                B3 = "FE",
                B4 = "FE",
                B5 = "FE",
                B6 = "FE",
                B7 = "FE",
                B8 = "FE",
            }));

            SignalItems.Add(new DbcSignalItemViewModel(new DbcSignalItem
            {
                Name = "BL_BLE_R_RSSI_KEY1",
                RawHex = "FE",
                ActualValue = "0",
                ValueDesc = "",
                Unit = "",
                Scale = "1",
                Offset = "-254",
                StartBit = "7"
            }));
            SignalItems.Add(new DbcSignalItemViewModel(new DbcSignalItem
            {
                Name = "BL_BLE_R_Mon_st",
                RawHex = "0",
                ActualValue = "0",
                ValueDesc = "0 - active",
                Unit = "",
                Scale = "1",
                Offset = "0",
                StartBit = "15"
            }));
            SignalItems.Add(new DbcSignalItemViewModel(new DbcSignalItem
            {
                Name = "BL_BLE_R_RSSI_KEY2",
                RawHex = "FE",
                ActualValue = "0",
                ValueDesc = "",
                Unit = "",
                Scale = "1",
                Offset = "-254",
                StartBit = "23"
            }));
            SignalItems.Add(new DbcSignalItemViewModel(new DbcSignalItem
            {
                Name = "BL_BLE_R_RSSI_KEY3",
                RawHex = "FE",
                ActualValue = "0",
                ValueDesc = "",
                Unit = "",
                Scale = "1",
                Offset = "-254",
                StartBit = "31"
            }));
            SignalItems.Add(new DbcSignalItemViewModel(new DbcSignalItem
            {
                Name = "BL_BLE_R_RSSI_KEY4",
                RawHex = "FE",
                ActualValue = "0",
                ValueDesc = "",
                Unit = "",
                Scale = "1",
                Offset = "-254",
                StartBit = "39"
            }));
        }
    }
}
