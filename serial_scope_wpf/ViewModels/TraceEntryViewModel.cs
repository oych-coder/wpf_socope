using serial_scope_wpf.Models;
using System.ComponentModel;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// Trace 条目 ViewModel（简化列）
    /// </summary>
    public sealed class TraceEntryViewModel : INotifyPropertyChanged
    {
        private TraceEntry _model;
        private string _displayTime;
        private TimeFormat _currentTimeFormat = TimeFormat.Relative;

        public TraceEntryViewModel(TraceEntry model)
        {
            _model = model;
            _displayTime = _model.TimeStamp ?? string.Empty;
        }

        /// <summary>
        /// 重置模型（对象池复用时使用）
        /// Fix 9：Reset 后发 PropertyChanged，确保 RecycleOldest 原地复用时 UI 绑定更新
        /// </summary>
        public void Reset(TraceEntry model)
        {
            _model = model;
            _displayTime = _model.TimeStamp ?? string.Empty;
            _currentTimeFormat = TimeFormat.Relative;
            _model.Index = 0;
            _model.TimeDelta = "0";
            // 通知所有绑定属性刷新
            NotifyAllProperties();
        }

        /// <summary>通知所有绑定属性已更改（用于原地复用后强制 UI 刷新）</summary>
        public void NotifyAllProperties()
        {
            OnPropertyChanged(nameof(Index));
            OnPropertyChanged(nameof(TimeDelta));
            OnPropertyChanged(nameof(TimeStamp));
            OnPropertyChanged(nameof(RawTimeStamp));
            OnPropertyChanged(nameof(FrameId));
            OnPropertyChanged(nameof(Direction));
            OnPropertyChanged(nameof(Length));
            OnPropertyChanged(nameof(Data));
            OnPropertyChanged(nameof(RawData));
        }

        /// <summary>
        /// Fix 9：从 src 吸收全部状态（用于 RecycleOldest 零分配复用）。
        /// 调用后本 VM 拥有 src 的模型和显示数据；src 会被归还 Pool。
        /// </summary>
        public void AbsorbFrom(TraceEntryViewModel src)
        {
            // 1. 接管模型和显示时间
            _model = src._model;
            _displayTime = src._displayTime;
            _currentTimeFormat = src._currentTimeFormat;

            // 2. 通知简单属性刷新
            NotifyAllProperties();
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        // ── 基础属性 ──
        public int Index => _model.Index;
        public string TimeDelta => _model.TimeDelta ?? string.Empty;
        public string RawTimeStamp => _model.TimeStamp ?? string.Empty;
        public string TimeStamp => _displayTime;
        public string FrameId => _model.FrameId ?? string.Empty;
        public string Direction => _model.Direction ?? string.Empty;
        public string Length => _model.Length ?? string.Empty;
        public string Data => _model.Data ?? string.Empty;
        public byte[]? RawData => _model.RawData;

        /// <summary>更新序号与时间差</summary>
        public void UpdateSequenceInfo(int index, string timeDelta)
        {
            _model.Index = index;
            _model.TimeDelta = timeDelta;
            OnPropertyChanged(nameof(Index));
            OnPropertyChanged(nameof(TimeDelta));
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
                _displayTime = _model.TimeStamp ?? string.Empty;
            }
            else if (format == TimeFormat.System)
            {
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
