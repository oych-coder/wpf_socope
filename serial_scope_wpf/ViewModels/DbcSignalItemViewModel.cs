using serial_scope_wpf.Models;
using System.ComponentModel;

namespace serial_scope_wpf.ViewModels
{
    public sealed class DbcSignalItemViewModel : INotifyPropertyChanged
    {
        private readonly DbcSignalItem _model;

        public DbcSignalItemViewModel(DbcSignalItem model)
        {
            _model = model;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        // 自定义事件，当RawHex改变时触发
        public event EventHandler<string>? RawHexChanged;

        // 自定义事件，当ActualValue改变时触发
        public event EventHandler<string>? ActualValueChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public string Name
        {
            get => _model.Name;
            set => _model.Name = value;
        }

        public string RawHex
        {
            get => _model.RawHex;
            set
            {
                if (_model.RawHex != value)
                {
                    _model.RawHex = value;
                    OnPropertyChanged(nameof(RawHex));
                    // 触发自定义事件
                    RawHexChanged?.Invoke(this, value);
                }
            }
        }

        public string ActualValue
        {
            get => _model.ActualValue;
            set
            {
                if (_model.ActualValue != value)
                {
                    _model.ActualValue = value;
                    OnPropertyChanged(nameof(ActualValue));
                    // 触发自定义事件
                    ActualValueChanged?.Invoke(this, value);
                }
            }
        }

        public string ValueDesc
        {
            get => _model.ValueDesc;
            set => _model.ValueDesc = value;
        }

        public string Unit
        {
            get => _model.Unit;
            set => _model.Unit = value;
        }

        public string Scale
        {
            get => _model.Scale;
            set => _model.Scale = value;
        }

        public string Offset
        {
            get => _model.Offset;
            set => _model.Offset = value;
        }

        public string StartBit
        {
            get => _model.StartBit;
            set => _model.StartBit = value;
        }
    }
}
