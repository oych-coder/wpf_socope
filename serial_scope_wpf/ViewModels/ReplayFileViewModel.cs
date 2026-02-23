using serial_scope_wpf.Models;

namespace serial_scope_wpf.ViewModels
{
    public sealed class ReplayFileViewModel : System.ComponentModel.INotifyPropertyChanged
    {
        private readonly ReplayFile _model;

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        public ReplayFileViewModel(ReplayFile model)
        {
            _model = model;
        }

        private void OnPropertyChanged(string? propertyName)
        {
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));
        }

        public bool IsSelected
        {
            get => _model.IsSelected;
            set
            {
                if (_model.IsSelected != value)
                {
                    _model.IsSelected = value;
                    OnPropertyChanged(nameof(IsSelected));
                }
            }
        }

        public string FileName => _model.FileName;
        public string StartTime => _model.StartTime;
        public string EndTime => _model.EndTime;
        public string SendStatus
        {
            get => _model.SendStatus;
            set
            {
                if (_model.SendStatus != value)
                {
                    _model.SendStatus = value;
                    OnPropertyChanged(nameof(SendStatus));
                }
            }
        }
        public string FilePath => _model.FilePath;
    }
}
