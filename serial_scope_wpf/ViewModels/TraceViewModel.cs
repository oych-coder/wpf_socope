using System.Collections.ObjectModel;

namespace serial_scope_wpf.ViewModels
{
    public sealed class TraceViewModel
    {
        public ObservableCollection<TraceEntryViewModel> TraceEntries { get; }

        public TraceViewModel(ObservableCollection<TraceEntryViewModel> traceEntries)
        {
            TraceEntries = traceEntries;
        }
    }
}
