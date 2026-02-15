using serial_scope_wpf.Models;

namespace serial_scope_wpf.ViewModels
{
    public sealed class ReplayFileViewModel
    {
        private readonly ReplayFile _model;

        public ReplayFileViewModel(ReplayFile model)
        {
            _model = model;
        }

        public bool IsSelected
        {
            get => _model.IsSelected;
            set => _model.IsSelected = value;
        }

        public string FileName => _model.FileName;
        public string StartTime => _model.StartTime;
        public string EndTime => _model.EndTime;
        public string SendStatus
        {
            get => _model.SendStatus;
            set => _model.SendStatus = value;
        }
        public string FilePath => _model.FilePath;
    }
}
