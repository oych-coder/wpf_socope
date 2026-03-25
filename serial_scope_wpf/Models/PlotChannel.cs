using serial_scope_wpf.Helpers;
using System.Windows.Media;

namespace serial_scope_wpf.Models
{
    // Fix 8b：为 StreamGeometry / Pen / Brush 添加通道级缓存，避免每帧 OnRender 重复分配
    /// <summary>
    /// 绘图通道数据模型
    /// 一个通道 = 一条信号曲线，包含数据缓冲区、颜色、Y轴范围等
    /// </summary>
    public sealed class PlotChannel
    {
        /// <summary>默认缓冲区容量（可由 appsettings.json 中 Plot.BufferCapacity 覆盖）</summary>
        public static int DefaultBufferCapacity { get; set; } = 500_000;
        /// <summary>是否启用LOD缓存（降采样缓存）</summary>
        public static bool EnableLodBuffers { get; set; } = true;
        private const int LodLevel1Factor = 10;
        private const int LodLevel2Factor = 100;

        /// <summary>通道名称（信号名）</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>通道单位</summary>
        public string Unit { get; set; } = string.Empty;

        /// <summary>通道颜色</summary>
        public Color Color { get; set; } = Colors.SteelBlue;

        /// <summary>是否可见</summary>
        public bool IsVisible { get; set; } = true;

        /// <summary>时间戳数据缓冲区（秒）</summary>
        public RingBuffer<float> TimeData { get; }

        /// <summary>信号值数据缓冲区</summary>
        public RingBuffer<float> ValueData { get; }

        /// <summary>LOD 1 级时间戳数据（1:10 采样）</summary>
        public RingBuffer<float> TimeDataL1 { get; }

        /// <summary>LOD 1 级信号值（1:10 采样）</summary>
        public RingBuffer<float> ValueDataL1 { get; }

        /// <summary>LOD 2 级时间戳数据（1:100 采样）</summary>
        public RingBuffer<float> TimeDataL2 { get; }

        /// <summary>LOD 2 级信号值（1:100 采样）</summary>
        public RingBuffer<float> ValueDataL2 { get; }

        /// <summary>Y 轴最小值</summary>
        public double YMin { get; set; } = -100;

        /// <summary>Y 轴最大值</summary>
        public double YMax { get; set; } = 100;

        /// <summary>理论最小值（信号定义范围）</summary>
        public double? LimitMin { get; set; }

        /// <summary>理论最大值（信号定义范围）</summary>
        public double? LimitMax { get; set; }

        // ── 渲染缓存（Fix 8b：复用 StreamGeometry / Pen / Brush，避免每帧堆分配）──
        /// <summary>曲线几何缓存（每帧 Open() 重写路径，不 new）</summary>
        public StreamGeometry CurveGeometry { get; } = new StreamGeometry();
        /// <summary>当前缓存的画笔颜色（Color 变化时重新生成 Pen）</summary>
        private Color _cachedPenColor = Colors.Transparent;
        /// <summary>曲线 Pen（1px，按 Color 缓存）</summary>
        public Pen? CachedPen1 { get; private set; }
        /// <summary>曲线 Pen（2.5px，选中高亮用，按 Color 缓存）</summary>
        public Pen? CachedPen2 { get; private set; }
        /// <summary>画刷缓存（配合 Pen）</summary>
        public SolidColorBrush? CachedBrush { get; private set; }

        /// <summary>确保 Pen/Brush 与当前 Color 匹配，颜色变化时重新生成并 Freeze</summary>
        public void EnsurePen()
        {
            if (Color == _cachedPenColor && CachedPen1 != null) return;
            _cachedPenColor = Color;
            var brush = new SolidColorBrush(Color);
            brush.Freeze();
            CachedBrush = brush;
            var pen1 = new Pen(brush, 1.0);
            pen1.Freeze();
            CachedPen1 = pen1;
            var pen2 = new Pen(brush, 2.5);
            pen2.Freeze();
            CachedPen2 = pen2;
        }

        private int _lodCounter;
        private int _lod1Count;
        private int _lod2Count;
        private float _lod1Min;
        private float _lod1Max;
        private float _lod2Min;
        private float _lod2Max;
        private float _lod1MinTime;
        private float _lod1MaxTime;
        private float _lod2MinTime;
        private float _lod2MaxTime;

        public PlotChannel(int bufferCapacity = 500_000)
        {
            if (bufferCapacity < 10_000)
            {
                bufferCapacity = 10_000;
            }

            TimeData = new RingBuffer<float>(bufferCapacity);
            ValueData = new RingBuffer<float>(bufferCapacity);

            int level1Capacity = EnableLodBuffers ? Math.Max(2, bufferCapacity / LodLevel1Factor * 2) : 2;
            int level2Capacity = EnableLodBuffers ? Math.Max(2, bufferCapacity / LodLevel2Factor * 2) : 2;
            TimeDataL1 = new RingBuffer<float>(level1Capacity);
            ValueDataL1 = new RingBuffer<float>(level1Capacity);
            TimeDataL2 = new RingBuffer<float>(level2Capacity);
            ValueDataL2 = new RingBuffer<float>(level2Capacity);
        }

        /// <summary>追加一个数据点</summary>
        public void AddPoint(double time, double value)
        {
            float timeF = (float)time;
            float valueF = (float)value;
            TimeData.Push(timeF);
            ValueData.Push(valueF);

            if (!EnableLodBuffers)
            {
                return;
            }

            _lodCounter++;

            // LOD1（1:10）Min-Max 采样
            if (_lod1Count == 0)
            {
                _lod1Min = valueF;
                _lod1Max = valueF;
                _lod1MinTime = timeF;
                _lod1MaxTime = timeF;
            }
            else
            {
                if (valueF < _lod1Min) { _lod1Min = valueF; _lod1MinTime = timeF; }
                if (valueF > _lod1Max) { _lod1Max = valueF; _lod1MaxTime = timeF; }
            }
            _lod1Count++;
            if (_lod1Count >= LodLevel1Factor)
            {
                PushMinMax(TimeDataL1, ValueDataL1, _lod1MinTime, _lod1Min, _lod1MaxTime, _lod1Max);
                _lod1Count = 0;
            }

            // LOD2（1:100）Min-Max 采样
            if (_lod2Count == 0)
            {
                _lod2Min = valueF;
                _lod2Max = valueF;
                _lod2MinTime = timeF;
                _lod2MaxTime = timeF;
            }
            else
            {
                if (valueF < _lod2Min) { _lod2Min = valueF; _lod2MinTime = timeF; }
                if (valueF > _lod2Max) { _lod2Max = valueF; _lod2MaxTime = timeF; }
            }
            _lod2Count++;
            if (_lod2Count >= LodLevel2Factor)
            {
                PushMinMax(TimeDataL2, ValueDataL2, _lod2MinTime, _lod2Min, _lod2MaxTime, _lod2Max);
                _lod2Count = 0;
            }
        }

        /// <summary>自动适配 Y 轴范围到当前数据（留 5% 余量）</summary>
        public void AutoFitY()
        {
            if (ValueData.Count == 0) return;

            double min = double.MaxValue;
            double max = double.MinValue;
            for (int i = 0; i < ValueData.Count; i++)
            {
                var v = ValueData[i];
                if (v < min) min = v;
                if (v > max) max = v;
            }

            double margin = (max - min) * 0.05;
            if (margin < 0.1) margin = 1.0; // 避免数据恒定时范围为0
            YMin = min - margin;
            YMax = max + margin;

            // 夹紧到理论范围
            if (LimitMin.HasValue && LimitMax.HasValue)
            {
                double limitMin = LimitMin.Value;
                double limitMax = LimitMax.Value;
                if (limitMin > limitMax)
                {
                    (limitMin, limitMax) = (limitMax, limitMin);
                }
                if (YMin < limitMin) YMin = limitMin;
                if (YMax > limitMax) YMax = limitMax;
                if (YMax <= YMin)
                {
                    YMin = limitMin;
                    YMax = limitMax;
                }
            }
        }

        /// <summary>清空数据</summary>
        public void Clear()
        {
            TimeData.Clear();
            ValueData.Clear();
            TimeDataL1.Clear();
            ValueDataL1.Clear();
            TimeDataL2.Clear();
            ValueDataL2.Clear();
            _lodCounter = 0;
            _lod1Count = 0;
            _lod2Count = 0;
        }

        private static void PushMinMax(RingBuffer<float> timeData, RingBuffer<float> valueData,
            float minTime, float minValue, float maxTime, float maxValue)
        {
            if (minTime <= maxTime)
            {
                timeData.Push(minTime);
                valueData.Push(minValue);
                if (maxTime != minTime)
                {
                    timeData.Push(maxTime);
                    valueData.Push(maxValue);
                }
            }
            else
            {
                timeData.Push(maxTime);
                valueData.Push(maxValue);
                if (maxTime != minTime)
                {
                    timeData.Push(minTime);
                    valueData.Push(minValue);
                }
            }
        }
    }
}
