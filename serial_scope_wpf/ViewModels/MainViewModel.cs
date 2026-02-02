using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using serial_scope_wpf.Services;
using serial_scope_wpf.Models;
using serial_scope_wpf.ViewModels.Base;

namespace serial_scope_wpf.ViewModels
{
    public sealed class MainViewModel : ObservableObject
    {
        private bool _isSignalListVisible = true;
        private GridLength _signalListWidth = new GridLength(380);
        private double _lastSignalListWidth = 380;
        private GridLength _signalListSplitterWidth = new GridLength(3);

        public ObservableCollection<SignalItemViewModel> Signals { get; } = new ObservableCollection<SignalItemViewModel>();

        public ObservableCollection<TraceEntryViewModel> TraceEntries { get; } = new ObservableCollection<TraceEntryViewModel>();

        public ObservableCollection<ReplayFileViewModel> ReplayFiles { get; } = new ObservableCollection<ReplayFileViewModel>();

        public RelayCommand ToggleSignalListCommand { get; }
        public RelayCommand SelectSignalColorCommand { get; }

        public PlotViewModel PlotViewModel { get; }
        public TraceViewModel TraceViewModel { get; }
        public ReplayViewModel ReplayViewModel { get; }
        public DbcSendViewModel DbcSendViewModel { get; }

        public MainViewModel()
        {
            ToggleSignalListCommand = new RelayCommand(_ => ToggleSignalList());
            SelectSignalColorCommand = new RelayCommand(OnSelectSignalColor);

            LoadSignals();
            LoadTraceEntries();
            LoadReplayFiles();

            PlotViewModel = new PlotViewModel();
            TraceViewModel = new TraceViewModel(TraceEntries);
            ReplayViewModel = new ReplayViewModel(ReplayFiles);
            DbcSendViewModel = new DbcSendViewModel();
        }

        public bool IsSignalListVisible
        {
            get => _isSignalListVisible;
            set
            {
                SetProperty(ref _isSignalListVisible, value);
            }
        }

        public GridLength SignalListWidth
        {
            get => _signalListWidth;
            set
            {
                if (SetProperty(ref _signalListWidth, value))
                {
                    if (value.Value > 0)
                    {
                        _lastSignalListWidth = value.Value;
                    }
                }
            }
        }

        public GridLength SignalListSplitterWidth
        {
            get => _signalListSplitterWidth;
            set => SetProperty(ref _signalListSplitterWidth, value);
        }

        private void LoadSignals()
        {
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_AdvSts", Value = "active", Color = Brushes.Purple }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_ScanSts", Value = "active", Color = Brushes.SteelBlue }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_Connected_1", Value = "no active", Color = Brushes.Olive }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_BLE_Polling_RSSI", Value = "-254", Color = Brushes.Red }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_Connected_2", Value = "--", Color = Brushes.Gray }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_Connected_3", Value = "--", Color = Brushes.Gray }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_HeartBeat", Value = "--", Color = Brushes.Gray }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_IndicateEnable_1", Value = "--", Color = Brushes.Gray }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_IndicateEnable_2", Value = "--", Color = Brushes.Gray }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_IndicateEnable_3", Value = "--", Color = Brushes.Gray }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_Role_1", Value = "--", Color = Brushes.Gray }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_Role_2", Value = "--", Color = Brushes.Gray }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_Role_3", Value = "--", Color = Brushes.Gray }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_SwVer", Value = "--", Color = Brushes.Gray }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_UserRstRsn", Value = "90", Color = Brushes.SaddleBrown }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_TBOX_CDCU_RTCDate_Hour", Value = "10", Color = Brushes.DarkCyan }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_TBOX_CDCU_RTCDate_Minute", Value = "18", Color = Brushes.Teal }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_TBOX_CDCU_RTCDate_Second", Value = "23", Color = Brushes.LimeGreen }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_BLE_RSSI_KEY2", Value = "--", Color = Brushes.Gray }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_BLE_RSSI_KEY3", Value = "--", Color = Brushes.Gray }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MBLE_RstCntr", Value = "1", Color = Brushes.Purple }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MMCU_RstBleCntr", Value = "0", Color = Brushes.OliveDrab }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MMCU_RstBleRsn", Value = "0", Color = Brushes.Green }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MMCU_RstSource", Value = "6", Color = Brushes.DarkRed }));
            Signals.Add(new SignalItemViewModel(new SignalItem { Name = "BL_DBG_MMCU_SelfRstRsn", Value = "0", Color = Brushes.Blue }));
        }

        private void LoadTraceEntries()
        {
            TraceEntries.Add(new TraceEntryViewModel(new TraceEntry
            {
                Index = 9974,
                TimeStamp = "7079.521000",
                Channel = "0",
                FrameId = "0x33E",
                Direction = "Rx",
                Length = "16",
                Data = "00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00"
            }));
            TraceEntries.Add(new TraceEntryViewModel(new TraceEntry
            {
                Index = 9975,
                TimeStamp = "7079.522128",
                Channel = "0",
                FrameId = "0x296",
                Direction = "Rx",
                Length = "32",
                Data = "00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00"
            }));
            TraceEntries.Add(new TraceEntryViewModel(new TraceEntry
            {
                Index = 9976,
                TimeStamp = "7079.524029",
                Channel = "0",
                FrameId = "0x33F",
                Direction = "Rx",
                Length = "16",
                Data = "00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00"
            }));
        }

        private void LoadReplayFiles()
        {
            ReplayFiles.Add(new ReplayFileViewModel(new ReplayFile
            {
                FileName = "can_20250214134447.asc",
                StartTime = "2025-02-14 13:44:50",
                EndTime = "2025-02-14 13:46:19",
                SendStatus = "无",
                FilePath = "D:/Project/companyProject/D01A/日志/can_20250214134447.asc"
            }));
            ReplayFiles.Add(new ReplayFileViewModel(new ReplayFile
            {
                FileName = "can_20250322172916_2.asc",
                StartTime = "2025-03-22 17:53:28",
                EndTime = "2025-03-22 18:15:43",
                SendStatus = "无",
                FilePath = "D:/Project/companyProject/D01A/日志/can_20250322172916_2.asc"
            }));
            ReplayFiles.Add(new ReplayFileViewModel(new ReplayFile
            {
                FileName = "can_20250402171423.asc",
                StartTime = "2025-04-02 17:15:22",
                EndTime = "2025-04-02 17:16:33",
                SendStatus = "无",
                FilePath = "D:/Project/companyProject/D01A/日志/can_20250402171423.asc"
            }));
            ReplayFiles.Add(new ReplayFileViewModel(new ReplayFile
            {
                FileName = "BT.blf",
                StartTime = "1601-01-01 00:00:00",
                EndTime = "1601-01-01 00:00:18",
                SendStatus = "无",
                FilePath = "D:/Project/companyProject/D01A/日志/BT.blf"
            }));
            ReplayFiles.Add(new ReplayFileViewModel(new ReplayFile
            {
                IsSelected = true,
                FileName = "can_20250816115515_2.can",
                StartTime = "12:59:51",
                EndTime = "13:36:46",
                SendStatus = "无",
                FilePath = "D:/Project/companyProject/D01A/日志/can_20250816115515_2.can"
            }));
        }

        private void OnSelectSignalColor(object? parameter)
        {
            if (parameter is SignalItemViewModel signal)
            {
                var picker = new ColorPickerService();
                var selected = picker.ShowPicker(signal.Color);
                if (selected != null)
                {
                    signal.Color = selected;
                }
            }
        }

        private void ToggleSignalList()
        {
            if (IsSignalListVisible)
            {
                if (SignalListWidth.Value > 0)
                {
                    _lastSignalListWidth = SignalListWidth.Value;
                }
                SignalListWidth = new GridLength(0);
                SignalListSplitterWidth = new GridLength(0);
                IsSignalListVisible = false;
            }
            else
            {
                SignalListWidth = new GridLength(_lastSignalListWidth);
                SignalListSplitterWidth = new GridLength(3);
                IsSignalListVisible = true;
            }
        }
    }
}
