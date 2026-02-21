using System.Windows.Media;
using serial_scope_wpf.Helpers;

namespace serial_scope_wpf.Models
{
    /// <summary>
    /// 绘图通道数据模型
    /// 一个通道 = 一条信号曲线，包含数据缓冲区、颜色、Y轴范围等
    /// </summary>
    public sealed class PlotChannel
    {
        /// <summary>通道名称（信号名）</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>通道单位</summary>
        public string Unit { get; set; } = string.Empty;

        /// <summary>通道颜色</summary>
        public Color Color { get; set; } = Colors.SteelBlue;

        /// <summary>是否可见</summary>
        public bool IsVisible { get; set; } = true;

        /// <summary>时间戳数据缓冲区（秒）</summary>
        public RingBuffer<double> TimeData { get; }

        /// <summary>信号值数据缓冲区</summary>
        public RingBuffer<double> ValueData { get; }

        /// <summary>Y 轴最小值</summary>
        public double YMin { get; set; } = -100;

        /// <summary>Y 轴最大值</summary>
        public double YMax { get; set; } = 100;

    /// <summary>理论最小值（信号定义范围）</summary>
    public double? LimitMin { get; set; }

    /// <summary>理论最大值（信号定义范围）</summary>
    public double? LimitMax { get; set; }

        public PlotChannel(int bufferCapacity = 500_000)
        {
            TimeData = new RingBuffer<double>(bufferCapacity);
            ValueData = new RingBuffer<double>(bufferCapacity);
        }

        /// <summary>追加一个数据点</summary>
        public void AddPoint(double time, double value)
        {
            TimeData.Push(time);
            ValueData.Push(value);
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
        }
    }
}
