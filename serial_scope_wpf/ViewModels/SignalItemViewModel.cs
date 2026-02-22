using serial_scope_wpf.Models;
using serial_scope_wpf.ViewModels.Base;
using System.Windows.Media;

namespace serial_scope_wpf.ViewModels
{
    public sealed class SignalItemViewModel : ObservableObject
    {
        private readonly SignalItem _model;

        public SignalItemViewModel(SignalItem model)
        {
            _model = model;
        }

        public bool IsVisible
        {
            get => _model.IsVisible;
            set
            {
                if (_model.IsVisible != value)
                {
                    _model.IsVisible = value;
                    OnPropertyChanged();
                }
            }
        }

        public Brush Color
        {
            get => _model.Color;
            set
            {
                if (_model.Color != value)
                {
                    _model.Color = value;
                    OnPropertyChanged();
                }
            }
        }

        public string Name
        {
            get => _model.Name;
            set
            {
                if (_model.Name != value)
                {
                    _model.Name = value;
                    OnPropertyChanged();
                }
            }
        }

        public string Unit
        {
            get => _model.Unit;
            set
            {
                if (_model.Unit != value)
                {
                    _model.Unit = value;
                    OnPropertyChanged();
                }
            }
        }

        public string Value
        {
            get => _model.Value;
            set
            {
                _model.Value = value;
                OnPropertyChanged();
            }
        }

        /// <summary>
        /// 强制确认信号值，即使值没有变化也触发PropertyChanged
        /// 用于确保在数据帧到达时，即使信号值不变，也会在plot中添加数据点
        /// </summary>
        public void ConfirmValue()
        {
            OnPropertyChanged(nameof(Value));
        }

        public string CursorValue
        {
            get => _model.CursorValue;
            set
            {
                if (_model.CursorValue != value)
                {
                    _model.CursorValue = value;
                    OnPropertyChanged();
                }
            }
        }

        public string CursorAValue
        {
            get => _model.CursorAValue;
            set
            {
                if (_model.CursorAValue != value)
                {
                    _model.CursorAValue = value;
                    OnPropertyChanged();
                }
            }
        }

        public string CursorBValue
        {
            get => _model.CursorBValue;
            set
            {
                if (_model.CursorBValue != value)
                {
                    _model.CursorBValue = value;
                    OnPropertyChanged();
                }
            }
        }

        public string DeltaValue
        {
            get => _model.DeltaValue;
            set
            {
                if (_model.DeltaValue != value)
                {
                    _model.DeltaValue = value;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>信号理论最小值（用于Y轴缩放限制）</summary>
        public double? MinValue => _model.MinValue;

        /// <summary>信号理论最大值（用于Y轴缩放限制）</summary>
        public double? MaxValue => _model.MaxValue;
    }
}
