using serial_scope_wpf.Models;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// Trace 条目 ViewModel（简化列）
    /// 新增高亮变化效果支持
    /// Fix 5：缓存 HighlightMask/HighlightOpacity 数组，长度相同时原地复用，消除每帧 new bool[]/new double[]
    /// </summary>
    public sealed class TraceEntryViewModel : INotifyPropertyChanged
    {
        private TraceEntry _model;
        private string _displayTime;
        private TimeFormat _currentTimeFormat = TimeFormat.Relative;
        // 褪色等级映射（0~3）
        private static readonly double[] FadeLevelOpacity = { 1.0, 0.75, 0.5, 0.2 };

        // Fix 5：缓存数组，对象池复用时只要长度匹配就不重新分配
        private bool[]   _cachedHighlightMask    = Array.Empty<bool>();
        private double[] _cachedHighlightOpacity = Array.Empty<double>();

        public TraceEntryViewModel(TraceEntry model)
        {
            _model = model;
            _displayTime = _model.TimeStamp ?? string.Empty;
        }

        /// <summary>
        /// 重置模型（对象池复用时使用）
        /// Fix 5：不再 ByteItems.Clear()，保留 ByteItems 内容供后续 EnsureByteItems 原地复用
        /// Fix 9：Reset 后发 PropertyChanged，确保 RecycleOldest 原地复用时 UI 绑定更新
        /// </summary>
        public void Reset(TraceEntry model)
        {
            _model = model;
            _displayTime = _model.TimeStamp ?? string.Empty;
            _currentTimeFormat = TimeFormat.Relative;
            // 不清空 ByteItems —— EnsureByteItems 会按需增减，避免触发 ObservableCollection Reset
            _model.Index = 0;
            _model.TimeDelta = "0";
            // 通知所有绑定属性刷新（RecycleOldest 原地复用场景下 DataContext 引用不变，
            // 必须发 PropertyChanged 才能让 DataGrid 行刷新内容）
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
            OnPropertyChanged(nameof(HighlightMask));
            OnPropertyChanged(nameof(HighlightOpacity));
        }

        /// <summary>
        /// Fix 9：从 src 吸收全部状态（用于 RecycleOldest 零分配复用）。
        /// 调用后本 VM 拥有 src 的模型和显示数据；src 会被归还 Pool（ByteItems 内容已转移）。
        ///
        /// 处理 ByteItems 同步：
        ///   - src 有更多 byte：本 VM ByteItems 增补空项后再复制
        ///   - src 有更少 byte：本 VM ByteItems 末尾多余项移除
        ///   - 逐 item 直接 set Text/Opacity（PropertyChanged 由 TraceByteViewModel 自己发）
        ///
        /// 最后调 NotifyAllProperties() 刷新简单属性（FrameId/Data/Index 等）。
        /// </summary>
        public void AbsorbFrom(TraceEntryViewModel src)
        {
            // 1. 接管模型和显示时间
            _model = src._model;
            _displayTime = src._displayTime;
            _currentTimeFormat = src._currentTimeFormat;

            // 2. 接管缓存数组引用（src 即将归还 Pool，数组随 VM 一起被 Pool 持有，不会 GC）
            _cachedHighlightMask    = src._cachedHighlightMask;
            _cachedHighlightOpacity = src._cachedHighlightOpacity;
            // 同步 _model 里的引用（HighlightMask/HighlightOpacity 属性读的是 _model）
            _model.HighlightMask    = _cachedHighlightMask;
            _model.HighlightOpacity = _cachedHighlightOpacity;

            // 3. 同步 ByteItems（直接修改 item 属性，PropertyChanged 自动通知 ByteRunTextBlock）
            int srcLen = src.ByteItems.Count;
            // 3a. 补充不足的 ByteItem
            while (ByteItems.Count < srcLen)
                ByteItems.Add(new TraceByteViewModel());
            // 3b. 移除多余的 ByteItem
            while (ByteItems.Count > srcLen)
                ByteItems.RemoveAt(ByteItems.Count - 1);
            // 3c. 逐项复制（setter 内有值变化判断，无变化不发通知）
            for (int i = 0; i < srcLen; i++)
            {
                ByteItems[i].Text    = src.ByteItems[i].Text;
                ByteItems[i].Opacity = src.ByteItems[i].Opacity;
            }

            // 4. 通知简单属性刷新（Index/FrameId/Data 等由 _model 字段驱动）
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
        /// Fix 5：复用 _cachedHighlightMask/_cachedHighlightOpacity，仅在长度变化时重新分配
        /// </summary>
        public void UpdateHighlightWithStreaks(byte[]? lastData, int[] streaks)
        {
            var newData = _model.RawData ?? Array.Empty<byte>();
            _model.LastRawData = lastData;          // Fix 5：直接引用，不再 Clone（调用方负责生命周期）

            // Fix 5：原地复用数组，仅在长度变化时重新分配
            int len = newData.Length;
            if (_cachedHighlightMask.Length != len)
            {
                _cachedHighlightMask    = new bool[len];
                _cachedHighlightOpacity = new double[len];
            }
            _model.HighlightMask    = _cachedHighlightMask;
            _model.HighlightOpacity = _cachedHighlightOpacity;

            // 初始化逐字节显示
            EnsureByteItems(len);

            for (int i = 0; i < len; i++)
            {
                bool changed = lastData == null || lastData.Length != len || lastData[i] != newData[i];
                _cachedHighlightMask[i] = changed;
                int level = Math.Min(3, streaks.Length > i ? streaks[i] : 0);
                double opacity = FadeLevelOpacity[level];
                _cachedHighlightOpacity[i] = opacity;
                ByteItems[i].Text    = newData[i].ToString("X2");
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
