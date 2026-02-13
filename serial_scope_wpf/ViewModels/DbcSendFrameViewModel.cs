using serial_scope_wpf.Models;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace serial_scope_wpf.ViewModels
{
    public sealed class DbcSendFrameViewModel : INotifyPropertyChanged
    {
        private readonly DbcSendFrame _model;

        public ObservableCollection<ByteItemViewModel> ByteItems { get; } = new();

        public DbcSendFrameViewModel(DbcSendFrame model)
        {
            _model = model;
            // 初始化 ByteItems 并订阅变化
            SyncByteItemsFromModel();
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
                _model.Bytes = value ?? Array.Empty<string>();
                // 同步 ByteItems 与 Model
                SyncByteItemsFromModel();
                OnPropertyChanged(nameof(Bytes));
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

        public string B9
        {
            get => _model.B9;
            set
            {
                if (_model.B9 != value)
                {
                    _model.B9 = value;
                    OnPropertyChanged(nameof(B9));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B10
        {
            get => _model.B10;
            set
            {
                if (_model.B10 != value)
                {
                    _model.B10 = value;
                    OnPropertyChanged(nameof(B10));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B11
        {
            get => _model.B11;
            set
            {
                if (_model.B11 != value)
                {
                    _model.B11 = value;
                    OnPropertyChanged(nameof(B11));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B12
        {
            get => _model.B12;
            set
            {
                if (_model.B12 != value)
                {
                    _model.B12 = value;
                    OnPropertyChanged(nameof(B12));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B13
        {
            get => _model.B13;
            set
            {
                if (_model.B13 != value)
                {
                    _model.B13 = value;
                    OnPropertyChanged(nameof(B13));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B14
        {
            get => _model.B14;
            set
            {
                if (_model.B14 != value)
                {
                    _model.B14 = value;
                    OnPropertyChanged(nameof(B14));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B15
        {
            get => _model.B15;
            set
            {
                if (_model.B15 != value)
                {
                    _model.B15 = value;
                    OnPropertyChanged(nameof(B15));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B16
        {
            get => _model.B16;
            set
            {
                if (_model.B16 != value)
                {
                    _model.B16 = value;
                    OnPropertyChanged(nameof(B16));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B17
        {
            get => _model.B17;
            set
            {
                if (_model.B17 != value)
                {
                    _model.B17 = value;
                    OnPropertyChanged(nameof(B17));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B18
        {
            get => _model.B18;
            set
            {
                if (_model.B18 != value)
                {
                    _model.B18 = value;
                    OnPropertyChanged(nameof(B18));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B19
        {
            get => _model.B19;
            set
            {
                if (_model.B19 != value)
                {
                    _model.B19 = value;
                    OnPropertyChanged(nameof(B19));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B20
        {
            get => _model.B20;
            set
            {
                if (_model.B20 != value)
                {
                    _model.B20 = value;
                    OnPropertyChanged(nameof(B20));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B21
        {
            get => _model.B21;
            set
            {
                if (_model.B21 != value)
                {
                    _model.B21 = value;
                    OnPropertyChanged(nameof(B21));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B22
        {
            get => _model.B22;
            set
            {
                if (_model.B22 != value)
                {
                    _model.B22 = value;
                    OnPropertyChanged(nameof(B22));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B23
        {
            get => _model.B23;
            set
            {
                if (_model.B23 != value)
                {
                    _model.B23 = value;
                    OnPropertyChanged(nameof(B23));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B24
        {
            get => _model.B24;
            set
            {
                if (_model.B24 != value)
                {
                    _model.B24 = value;
                    OnPropertyChanged(nameof(B24));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B25
        {
            get => _model.B25;
            set
            {
                if (_model.B25 != value)
                {
                    _model.B25 = value;
                    OnPropertyChanged(nameof(B25));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B26
        {
            get => _model.B26;
            set
            {
                if (_model.B26 != value)
                {
                    _model.B26 = value;
                    OnPropertyChanged(nameof(B26));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B27
        {
            get => _model.B27;
            set
            {
                if (_model.B27 != value)
                {
                    _model.B27 = value;
                    OnPropertyChanged(nameof(B27));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B28
        {
            get => _model.B28;
            set
            {
                if (_model.B28 != value)
                {
                    _model.B28 = value;
                    OnPropertyChanged(nameof(B28));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B29
        {
            get => _model.B29;
            set
            {
                if (_model.B29 != value)
                {
                    _model.B29 = value;
                    OnPropertyChanged(nameof(B29));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B30
        {
            get => _model.B30;
            set
            {
                if (_model.B30 != value)
                {
                    _model.B30 = value;
                    OnPropertyChanged(nameof(B30));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B31
        {
            get => _model.B31;
            set
            {
                if (_model.B31 != value)
                {
                    _model.B31 = value;
                    OnPropertyChanged(nameof(B31));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B32
        {
            get => _model.B32;
            set
            {
                if (_model.B32 != value)
                {
                    _model.B32 = value;
                    OnPropertyChanged(nameof(B32));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B33
        {
            get => _model.B33;
            set
            {
                if (_model.B33 != value)
                {
                    _model.B33 = value;
                    OnPropertyChanged(nameof(B33));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B34
        {
            get => _model.B34;
            set
            {
                if (_model.B34 != value)
                {
                    _model.B34 = value;
                    OnPropertyChanged(nameof(B34));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B35
        {
            get => _model.B35;
            set
            {
                if (_model.B35 != value)
                {
                    _model.B35 = value;
                    OnPropertyChanged(nameof(B35));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B36
        {
            get => _model.B36;
            set
            {
                if (_model.B36 != value)
                {
                    _model.B36 = value;
                    OnPropertyChanged(nameof(B36));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B37
        {
            get => _model.B37;
            set
            {
                if (_model.B37 != value)
                {
                    _model.B37 = value;
                    OnPropertyChanged(nameof(B37));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B38
        {
            get => _model.B38;
            set
            {
                if (_model.B38 != value)
                {
                    _model.B38 = value;
                    OnPropertyChanged(nameof(B38));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B39
        {
            get => _model.B39;
            set
            {
                if (_model.B39 != value)
                {
                    _model.B39 = value;
                    OnPropertyChanged(nameof(B39));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B40
        {
            get => _model.B40;
            set
            {
                if (_model.B40 != value)
                {
                    _model.B40 = value;
                    OnPropertyChanged(nameof(B40));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B41
        {
            get => _model.B41;
            set
            {
                if (_model.B41 != value)
                {
                    _model.B41 = value;
                    OnPropertyChanged(nameof(B41));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B42
        {
            get => _model.B42;
            set
            {
                if (_model.B42 != value)
                {
                    _model.B42 = value;
                    OnPropertyChanged(nameof(B42));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B43
        {
            get => _model.B43;
            set
            {
                if (_model.B43 != value)
                {
                    _model.B43 = value;
                    OnPropertyChanged(nameof(B43));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B44
        {
            get => _model.B44;
            set
            {
                if (_model.B44 != value)
                {
                    _model.B44 = value;
                    OnPropertyChanged(nameof(B44));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B45
        {
            get => _model.B45;
            set
            {
                if (_model.B45 != value)
                {
                    _model.B45 = value;
                    OnPropertyChanged(nameof(B45));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B46
        {
            get => _model.B46;
            set
            {
                if (_model.B46 != value)
                {
                    _model.B46 = value;
                    OnPropertyChanged(nameof(B46));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B47
        {
            get => _model.B47;
            set
            {
                if (_model.B47 != value)
                {
                    _model.B47 = value;
                    OnPropertyChanged(nameof(B47));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B48
        {
            get => _model.B48;
            set
            {
                if (_model.B48 != value)
                {
                    _model.B48 = value;
                    OnPropertyChanged(nameof(B48));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B49
        {
            get => _model.B49;
            set
            {
                if (_model.B49 != value)
                {
                    _model.B49 = value;
                    OnPropertyChanged(nameof(B49));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B50
        {
            get => _model.B50;
            set
            {
                if (_model.B50 != value)
                {
                    _model.B50 = value;
                    OnPropertyChanged(nameof(B50));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B51
        {
            get => _model.B51;
            set
            {
                if (_model.B51 != value)
                {
                    _model.B51 = value;
                    OnPropertyChanged(nameof(B51));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B52
        {
            get => _model.B52;
            set
            {
                if (_model.B52 != value)
                {
                    _model.B52 = value;
                    OnPropertyChanged(nameof(B52));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B53
        {
            get => _model.B53;
            set
            {
                if (_model.B53 != value)
                {
                    _model.B53 = value;
                    OnPropertyChanged(nameof(B53));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B54
        {
            get => _model.B54;
            set
            {
                if (_model.B54 != value)
                {
                    _model.B54 = value;
                    OnPropertyChanged(nameof(B54));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B55
        {
            get => _model.B55;
            set
            {
                if (_model.B55 != value)
                {
                    _model.B55 = value;
                    OnPropertyChanged(nameof(B55));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B56
        {
            get => _model.B56;
            set
            {
                if (_model.B56 != value)
                {
                    _model.B56 = value;
                    OnPropertyChanged(nameof(B56));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B57
        {
            get => _model.B57;
            set
            {
                if (_model.B57 != value)
                {
                    _model.B57 = value;
                    OnPropertyChanged(nameof(B57));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B58
        {
            get => _model.B58;
            set
            {
                if (_model.B58 != value)
                {
                    _model.B58 = value;
                    OnPropertyChanged(nameof(B58));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B59
        {
            get => _model.B59;
            set
            {
                if (_model.B59 != value)
                {
                    _model.B59 = value;
                    OnPropertyChanged(nameof(B59));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B60
        {
            get => _model.B60;
            set
            {
                if (_model.B60 != value)
                {
                    _model.B60 = value;
                    OnPropertyChanged(nameof(B60));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B61
        {
            get => _model.B61;
            set
            {
                if (_model.B61 != value)
                {
                    _model.B61 = value;
                    OnPropertyChanged(nameof(B61));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B62
        {
            get => _model.B62;
            set
            {
                if (_model.B62 != value)
                {
                    _model.B62 = value;
                    OnPropertyChanged(nameof(B62));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B63
        {
            get => _model.B63;
            set
            {
                if (_model.B63 != value)
                {
                    _model.B63 = value;
                    OnPropertyChanged(nameof(B63));
                    BytesChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public string B64
        {
            get => _model.B64;
            set
            {
                if (_model.B64 != value)
                {
                    _model.B64 = value;
                    OnPropertyChanged(nameof(B64));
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
            // 同时通知对应的 B{i+1} 属性改变
            if (byteIndex >= 0 && byteIndex < 64)
            {
                OnPropertyChanged($"B{byteIndex + 1}");
            }
        }

        /// <summary>
        /// 将 Model.Bytes 同步为 ByteItems，并订阅 ByteItem 的变更
        /// </summary>
        private void SyncByteItemsFromModel()
        {
            // 取消现有订阅
            foreach (var bi in ByteItems)
            {
                bi.PropertyChanged -= ByteItem_PropertyChanged;
            }

            ByteItems.Clear();

            var src = _model.Bytes ?? Array.Empty<string>();
            for (int i = 0; i < src.Length; i++)
            {
                var item = new ByteItemViewModel(i, src[i]);
                item.PropertyChanged += ByteItem_PropertyChanged;
                ByteItems.Add(item);
            }

            // 保证 B1..Bn 的 PropertyChanged 被触发，以便 UI 刷新
            for (int i = 0; i < src.Length && i < 64; i++)
            {
                OnPropertyChanged($"B{i + 1}");
            }
        }

        private void ByteItem_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (sender is not ByteItemViewModel bi) return;
            if (e.PropertyName != nameof(ByteItemViewModel.Value)) return;

            // 写回到 model.Bytes
            var arr = _model.Bytes ?? Array.Empty<string>();
            if (bi.Index >= arr.Length)
            {
                // 扩展并以 "00" 填充
                var newArr = new string[bi.Index + 1];
                for (int i = 0; i < newArr.Length; i++)
                {
                    newArr[i] = (i < arr.Length && !string.IsNullOrEmpty(arr[i])) ? arr[i] : "00";
                }
                arr = newArr;
                _model.Bytes = arr;
            }

            arr[bi.Index] = bi.Value ?? "00";

            // 通知对应的 B{i} 属性与 BytesChanged
            OnPropertyChanged($"B{bi.Index + 1}");
            BytesChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
