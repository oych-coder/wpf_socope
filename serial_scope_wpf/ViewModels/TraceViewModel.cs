using System.Collections.ObjectModel;
using serial_scope_wpf.ViewModels.Base;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// Trace 页面 ViewModel
    /// 管理帧列表显示，提供清空/暂停/自动滚动命令占位
    /// </summary>
    public sealed class TraceViewModel : ObservableObject
    {
        private bool _isAutoScroll = true;
        private bool _isPaused;

        public ObservableCollection<TraceEntryViewModel> TraceEntries { get; }

        /// <summary>是否自动滚动到最新条目</summary>
        public bool IsAutoScroll
        {
            get => _isAutoScroll;
            set => SetProperty(ref _isAutoScroll, value);
        }

        /// <summary>是否暂停更新</summary>
        public bool IsPaused
        {
            get => _isPaused;
            set => SetProperty(ref _isPaused, value);
        }

        // ── 命令 ──
        public RelayCommand ClearCommand { get; }
        public RelayCommand TogglePauseCommand { get; }

        public TraceViewModel(ObservableCollection<TraceEntryViewModel> traceEntries)
        {
            TraceEntries = traceEntries;
            ClearCommand = new RelayCommand(_ => TraceEntries.Clear());
            TogglePauseCommand = new RelayCommand(_ => IsPaused = !IsPaused);
        }
    }
}
