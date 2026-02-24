using System.ComponentModel;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// Trace 字节 ViewModel（用于逐字节显示与褪色）
    /// </summary>
    public sealed class TraceByteViewModel : INotifyPropertyChanged
    {
        private string _text = string.Empty;
        private double _opacity = 1.0;

        /// <summary>字节文本（如"AF"）</summary>
        public string Text
        {
            get => _text;
            set
            {
                if (_text != value)
                {
                    _text = value;
                    OnPropertyChanged(nameof(Text));
                }
            }
        }

        /// <summary>字节透明度（0.0~1.0）</summary>
        public double Opacity
        {
            get => _opacity;
            set
            {
                if (Math.Abs(_opacity - value) > 0.0001)
                {
                    _opacity = value;
                    OnPropertyChanged(nameof(Opacity));
                }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
