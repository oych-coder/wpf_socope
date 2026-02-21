using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using serial_scope_wpf.Models;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// Trace 条目 ViewModel，包含帧名称和校验状态列
    /// 新增高亮变化效果支持
    /// </summary>
    public sealed class TraceEntryViewModel : INotifyPropertyChanged
    {
        private TraceEntry _model;
        private string _displayTime;
        private TimeFormat _currentTimeFormat = TimeFormat.Relative;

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
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        // ── 基础属性 ──
        public int Index => _model.Index;
        public string RealTimeStamp => _model.RealTimeStamp;
        public string TimeStamp => _displayTime;
        public string FrameId => _model.FrameId;
        public string FrameName => _model.FrameName;
        public string Direction => _model.Direction;
        public string Length => _model.Length;
        public string Data => _model.Data;
        public string CheckStatus => _model.CheckStatus;

        // ── 高亮变化效果相关 ──
        public byte[]? RawData => _model.RawData;
        public byte[]? LastRawData => _model.LastRawData;
        public bool[]? HighlightMask => _model.HighlightMask;
        public double[]? HighlightOpacity => _model.HighlightOpacity;

        /// <summary>更新高亮状态（当新数据到来时调用）</summary>
        public void UpdateHighlight(byte[] newData)
        {
            if (_model.LastRawData != null && _model.LastRawData.Length == newData.Length)
            {
                // 与上次数据对比，找出变化的字节
                _model.HighlightMask = new bool[newData.Length];
                _model.HighlightOpacity = new double[newData.Length];
                bool hasChanges = false;

                for (int i = 0; i < newData.Length; i++)
                {
                    if (_model.LastRawData[i] != newData[i])
                    {
                        _model.HighlightMask[i] = true;
                        _model.HighlightOpacity[i] = 1.0; // 完全不透明
                        hasChanges = true;
                    }
                    else
                    {
                        _model.HighlightMask[i] = false;
                        _model.HighlightOpacity[i] = 0.0; // 透明
                    }
                }

                if (hasChanges)
                {
                    _model.HighlightStartTime = DateTime.Now;
                    OnPropertyChanged(nameof(HighlightMask));
                    OnPropertyChanged(nameof(HighlightOpacity));
                }
            }

            // 更新历史数据
            _model.LastRawData = (byte[])newData.Clone();
            _model.RawData = (byte[])newData.Clone();
        }

        /// <summary>更新高亮透明度（褪色动画）</summary>
        public void UpdateHighlightOpacity()
        {
            if (_model.HighlightOpacity == null) return;

            bool hasChanges = false;
            TimeSpan elapsed = DateTime.Now - _model.HighlightStartTime;

            // 每100ms减少0.05透明度
            double fadeAmount = (elapsed.TotalMilliseconds / 100.0) * 0.05;

            for (int i = 0; i < _model.HighlightOpacity.Length; i++)
            {
                if (_model.HighlightOpacity[i] > 0)
                {
                    double newOpacity = Math.Max(0, 1.0 - fadeAmount);
                    if (newOpacity != _model.HighlightOpacity[i])
                    {
                        _model.HighlightOpacity[i] = newOpacity;
                        hasChanges = true;
                    }
                }
            }

            if (hasChanges)
            {
                OnPropertyChanged(nameof(HighlightOpacity));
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
