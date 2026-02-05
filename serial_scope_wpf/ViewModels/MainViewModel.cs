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
