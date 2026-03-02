using serial_scope_wpf.Models;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// Trace 条目 ViewModel（简化列）
    /// 新增高亮变化效果支持
    /// </summary>
    public sealed class TraceEntryViewModel : INotifyPropertyChanged
    {
        private TraceEntry _model;
        private string _displayTime;
        private TimeFormat _currentTimeFormat = TimeFormat.Relative;
    // 褪色等级映射（0~3）
    private static readonly double[] FadeLevelOpacity = { 1.0, 0.75, 0.5, 0.2 };

        public TraceEntryViewModel(TraceEntry model)
        {
            _model = model;
            _displayTime = _model.TimeStamp; // 初始使用相对时间
        }

        /// <summary>
        /// 重置模型（对象池复用时使用）
        /// </summary>
        public void Reset(TraceEntry model)
        {
            _model = model;
            _displayTime = _model.TimeStamp;
            _currentTimeFormat = TimeFormat.Relative;
            ByteItems.Clear();
            _model.Index = 0;
            _model.TimeDelta = "0";
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        // ── 基础属性 ──
    public int Index => _model.Index;
    public string TimeDelta => _model.TimeDelta;
    public string RawTimeStamp => _model.TimeStamp;
        public string TimeStamp => _displayTime;
        public string FrameId => _model.FrameId;
        public string Direction => _model.Direction;
        public string Length => _model.Length;
        public string Data => _model.Data;

        /// <summary>更新序号与时间差</summary>
        public void UpdateSequenceInfo(int index, string timeDelta)
        {
            _model.Index = index;
            _model.TimeDelta = timeDelta;
            OnPropertyChanged(nameof(Index));
            OnPropertyChanged(nameof(TimeDelta));
        }

    /// <summary>逐字节显示集合</summary>
    public ObservableCollection<TraceByteViewModel> ByteItems { get; } = new();

        // ── 高亮变化效果相关 ──
        public byte[]? RawData => _model.RawData;
        public byte[]? LastRawData => _model.LastRawData;
        public bool[]? HighlightMask => _model.HighlightMask;
        public double[]? HighlightOpacity => _model.HighlightOpacity;

        /// <summary>
        /// 更新高亮状态（与同帧ID上一包对比，仅在新数据到来时刷新）
        /// </summary>
        public void UpdateHighlightWithStreaks(byte[]? lastData, int[] streaks)
        {
            var newData = _model.RawData ?? Array.Empty<byte>();
            _model.LastRawData = lastData != null ? (byte[])lastData.Clone() : null;
            _model.HighlightMask = new bool[newData.Length];
            _model.HighlightOpacity = new double[newData.Length];

            // 初始化逐字节显示
            EnsureByteItems(newData.Length);

            for (int i = 0; i < newData.Length; i++)
            {
                bool changed = lastData == null || lastData.Length != newData.Length || lastData[i] != newData[i];
                _model.HighlightMask[i] = changed;
                int level = Math.Min(3, streaks.Length > i ? streaks[i] : 0);
                double opacity = FadeLevelOpacity[level];
                _model.HighlightOpacity[i] = opacity;
                ByteItems[i].Text = newData[i].ToString("X2");
                ByteItems[i].Opacity = opacity;
            }
        }

        /// <summary>更新高亮透明度（褪色动画）</summary>
        private void EnsureByteItems(int length)
        {
            while (ByteItems.Count < length)
            {
                ByteItems.Add(new TraceByteViewModel());
            }
            while (ByteItems.Count > length)
            {
                ByteItems.RemoveAt(ByteItems.Count - 1);
            }
        }

        /// <summary>检查是否还有高亮效果</summary>
        public bool HasActiveHighlights()
        {
            if (_model.HighlightOpacity == null) return false;

            foreach (double opacity in _model.HighlightOpacity)
            {
                if (opacity > 0) return true;
            }
            return false;
        }

        /// <summary>更新相对时间</summary>
        public void UpdateRelativeTime(double relativeSeconds)
        {
            _model.TimeStamp = relativeSeconds.ToString("F3");
            if (_currentTimeFormat == TimeFormat.Relative)
            {
                _displayTime = _model.TimeStamp;
                OnPropertyChanged(nameof(TimeStamp));
            }
        }

        /// <summary>更新时间显示格式</summary>
        public void UpdateTimeDisplay(TimeFormat format, DateTime baseTime)
        {
            _currentTimeFormat = format;

            if (format == TimeFormat.Relative)
            {
                _displayTime = _model.TimeStamp; // 相对时间格式
            }
            else if (format == TimeFormat.System)
            {
                // 将相对时间转换为系统时间格式
                if (double.TryParse(_model.TimeStamp, out double relativeSeconds))
                {
                    // 使用基准时间加上相对秒数
                    DateTime systemTime = baseTime.AddSeconds(relativeSeconds);
                    _displayTime = systemTime.ToString("HH:mm:ss.fff");
                }
                else
                {
                    _displayTime = _model.TimeStamp; // 解析失败时保持原样
                }
            }
            else // TimeFormat.Absolute
            {
                // 将相对时间转换为绝对时间格式
                if (double.TryParse(_model.TimeStamp, out double relativeSeconds))
                {
                    // 使用基准时间加上相对秒数
                    DateTime absoluteTime = baseTime.AddSeconds(relativeSeconds);
                    _displayTime = absoluteTime.ToString("yyyy-MM-dd HH:mm:ss.fff");
                }
                else
                {
                    _displayTime = _model.TimeStamp; // 解析失败时保持原样
                }
            }

            OnPropertyChanged(nameof(TimeStamp));
        }
    }
}
