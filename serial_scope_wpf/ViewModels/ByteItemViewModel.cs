using System.ComponentModel;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// 表示帧中单个字节的 ViewModel，支持双向绑定和编辑通知。
    /// </summary>
    public sealed class ByteItemViewModel : INotifyPropertyChanged
    {
        private string _value = "00";

        public ByteItemViewModel(int index, string initialHex)
        {
            Index = index;
            _value = string.IsNullOrEmpty(initialHex) ? "00" : initialHex.ToUpperInvariant();
        }

        public int Index { get; }

        public string Value
        {
            get => _value;
            set
            {
                if (_value != value)
                {
                    _value = (value ?? "").Trim().ToUpperInvariant();
                    if (_value.StartsWith("0X")) _value = _value.Substring(2);
                    if (_value.Length == 0) _value = "00";
                    // 保证两位十六进制显示（如果是有效 hex）
                    try
                    {
                        var b = System.Byte.Parse(_value, System.Globalization.NumberStyles.HexNumber);
                        _value = b.ToString("X2");
                    }
                    catch
                    {
                        // 非法输入保留原样，UI 层或上层可做校验
                    }
                    OnPropertyChanged(nameof(Value));
                }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged(string name)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
