using serial_scope_wpf.Models;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace serial_scope_wpf.ViewModels
{
    public sealed class DbcSendFrameViewModel : INotifyPropertyChanged
    {
        private readonly DbcSendFrame _model;

        public DbcSendFrameViewModel(DbcSendFrame model)
        {
            _model = model;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        // 新增事件：当字节数据改变时触发
        public event EventHandler? BytesChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public bool IsSelected
        {
            get => _model.IsSelected;
            set => _model.IsSelected = value;
        }

        public string MessageName
        {
            get => _model.MessageName;
            set => _model.MessageName = value;
        }

        public string IdHex
        {
            get => _model.IdHex;
            set => _model.IdHex = value;
        }

        public string CanType
        {
            get => _model.CanType;
            set => _model.CanType = value;
        }

        public string SendCount
        {
            get => _model.SendCount;
            set => _model.SendCount = value;
        }

        public string PeriodMs
        {
            get => _model.PeriodMs;
            set => _model.PeriodMs = value;
        }

        public string Status
        {
            get => _model.Status;
            set => _model.Status = value;
        }

        public string SentCount
        {
            get => _model.SentCount;
            set => _model.SentCount = value;
        }

        public string Dlc
        {
            get => _model.Dlc;
            set
            {
                _model.Dlc = value;
                // 当DLC改变时，更新字节数组长度
                if (int.TryParse(value, out int dlcValue))
                {
                    _model.SetDlcLength(dlcValue);
                    OnPropertyChanged(nameof(Bytes));
                }
            }
        }

        // 动态字节数组
        public string[] Bytes
        {
            get => _model.Bytes;
            set
            {
                _model.Bytes = value;
                OnPropertyChanged(nameof(Bytes));
                // 通知所有字节属性改变
                for (int i = 0; i < Math.Min(value.Length, 64); i++)
                {
                    OnPropertyChanged($"Bytes[{i}]");
                }
                // 触发字节改变事件
                BytesChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        // 为兼容性保留的属性
        public string B1
        {
            get => _model.B1;
            set
            {
                if (_model.B1 != value)
                {
                    _model.B1 = value;
                    OnPropertyChanged(nameof(B1));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B2
        {
            get => _model.B2;
            set
            {
                if (_model.B2 != value)
                {
                    _model.B2 = value;
                    OnPropertyChanged(nameof(B2));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B3
        {
            get => _model.B3;
            set
            {
                if (_model.B3 != value)
                {
                    _model.B3 = value;
                    OnPropertyChanged(nameof(B3));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B4
        {
            get => _model.B4;
            set
            {
                if (_model.B4 != value)
                {
                    _model.B4 = value;
                    OnPropertyChanged(nameof(B4));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B5
        {
            get => _model.B5;
            set
            {
                if (_model.B5 != value)
                {
                    _model.B5 = value;
                    OnPropertyChanged(nameof(B5));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B6
        {
            get => _model.B6;
            set
            {
                if (_model.B6 != value)
                {
                    _model.B6 = value;
                    OnPropertyChanged(nameof(B6));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B7
        {
            get => _model.B7;
            set
            {
                if (_model.B7 != value)
                {
                    _model.B7 = value;
                    OnPropertyChanged(nameof(B7));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B8
        {
            get => _model.B8;
            set
            {
                if (_model.B8 != value)
                {
                    _model.B8 = value;
                    OnPropertyChanged(nameof(B8));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        /// <summary>
        /// 通知指定字节索引的属性改变
        /// </summary>
        public void NotifyByteChanged(int byteIndex)
        {
            OnPropertyChanged($"Bytes[{byteIndex}]");
            // 同时通知对应的B{i+1}属性改变
            if (byteIndex >= 0 && byteIndex < 8)
            {
                OnPropertyChanged($"B{byteIndex + 1}");
            }
        }
    }
}
