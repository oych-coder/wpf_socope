using System.Collections.ObjectModel;

namespace serial_scope_wpf.ViewModels
{
    public sealed class ReplayViewModel
    {
        public ObservableCollection<ReplayFileViewModel> ReplayFiles { get; }

        public ReplayViewModel(ObservableCollection<ReplayFileViewModel> replayFiles)
        {
            ReplayFiles = replayFiles;
        }
    }
}
