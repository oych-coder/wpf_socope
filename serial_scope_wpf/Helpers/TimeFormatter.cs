using System;

namespace serial_scope_wpf.Helpers
{
    /// <summary>
    /// 智能时间格式化器
    /// 支持相对时间和绝对时间，以及动态精度和层次显示
    /// </summary>
    public static class TimeFormatter
    {
        /// <summary>
        /// 时间显示层次枚举
        /// </summary>
        public enum TimeLevel
        {
            Milliseconds,
            Seconds,
            Minutes,
            Hours,
            Days,
            Months,
            Years
        }

        /// <summary>
        /// 时间基准枚举
        /// </summary>
        public enum TimeBase
        {
            Relative,  // 相对时间
            Absolute   // 绝对时间
        }

        /// <summary>
        /// 智能格式化时间显示
        /// </summary>
        /// <param name="totalSeconds">总秒数</param>
        /// <param name="tickStep">刻度步长（用于确定显示精度）</param>
        /// <param name="timeBase">时间基准</param>
        /// <param name="absoluteBaseTime">绝对时间基准（仅TimeBase.Absolute时有效）</param>
        /// <returns>格式化后的时间字符串</returns>
        public static string FormatTime(double totalSeconds, double tickStep, TimeBase timeBase, DateTime? absoluteBaseTime = null)
        {
            // 确定显示层次
            var level = DetermineDisplayLevel(totalSeconds);

            // 计算显示精度
            var precision = CalculatePrecision(tickStep);

            // 检查是否需要显示上下文（边界过渡）
            var showContext = ShouldShowContext(totalSeconds, level);

            // 格式化时间
            return FormatWithLevel(totalSeconds, level, precision, showContext, timeBase, absoluteBaseTime);
        }

        /// <summary>
        /// 根据时间值确定显示层次
        /// </summary>
        private static TimeLevel DetermineDisplayLevel(double totalSeconds)
        {
            if (totalSeconds < 1) return TimeLevel.Milliseconds;
            if (totalSeconds < 60) return TimeLevel.Seconds;
            if (totalSeconds < 3600) return TimeLevel.Minutes;
            if (totalSeconds < 86400) return TimeLevel.Hours;
            if (totalSeconds < 2592000) return TimeLevel.Days; // 30天
            if (totalSeconds < 31536000) return TimeLevel.Months; // 365天
            return TimeLevel.Years;
        }

        /// <summary>
        /// 根据刻度步长计算显示精度
        /// </summary>
        private static int CalculatePrecision(double tickStep)
        {
            if (tickStep >= 1) return 0;           // 整数秒
            if (tickStep >= 0.1) return 1;         // 1位小数
            if (tickStep >= 0.01) return 2;        // 2位小数
            if (tickStep >= 0.001) return 3;       // 3位小数
            return 4;                              // 4位小数
        }

        /// <summary>
        /// 判断是否需要在边界处显示上下文
        /// </summary>
        private static bool ShouldShowContext(double seconds, TimeLevel level)
        {
            // 在单位边界附近时显示更大的单位上下文
            switch (level)
            {
                case TimeLevel.Milliseconds:
                    return seconds >= 0.99; // 接近1秒
                case TimeLevel.Seconds:
                    return seconds >= 59.5; // 接近1分钟
                case TimeLevel.Minutes:
                    return seconds >= 3599; // 接近1小时
                case TimeLevel.Hours:
                    return seconds >= 86399; // 接近1天
                case TimeLevel.Days:
                    return seconds >= 2591999; // 接近1月
                case TimeLevel.Months:
                    return seconds >= 31535999; // 接近1年
                default:
                    return false;
            }
        }

        /// <summary>
        /// 根据层次格式化时间
        /// </summary>
        private static string FormatWithLevel(double totalSeconds, TimeLevel level, int precision,
            bool showContext, TimeBase timeBase, DateTime? absoluteBaseTime)
        {
            // 如果是绝对时间，转换为实际时间
            if (timeBase == TimeBase.Absolute && absoluteBaseTime.HasValue)
            {
                var actualTime = absoluteBaseTime.Value.AddSeconds(totalSeconds);
                return FormatAbsoluteTime(actualTime, level, precision);
            }

            // 相对时间格式化
            return FormatRelativeTime(totalSeconds, level, precision, showContext);
        }

        /// <summary>
        /// 格式化绝对时间
        /// </summary>
        private static string FormatAbsoluteTime(DateTime time, TimeLevel level, int precision)
        {
            switch (level)
            {
                case TimeLevel.Milliseconds:
                case TimeLevel.Seconds:
                    return time.ToString("HH:mm:ss.fff");
                case TimeLevel.Minutes:
                    return time.ToString("HH:mm:ss");
                case TimeLevel.Hours:
                    return time.ToString("MM-dd HH:mm:ss");
                case TimeLevel.Days:
                    return time.ToString("yyyy-MM-dd HH:mm:ss");
                case TimeLevel.Months:
                    return time.ToString("yyyy-MM-dd HH:mm");
                case TimeLevel.Years:
                    return time.ToString("yyyy-MM-dd");
                default:
                    return time.ToString("yyyy-MM-dd HH:mm:ss");
            }
        }

        /// <summary>
        /// 格式化相对时间
        /// </summary>
        private static string FormatRelativeTime(double totalSeconds, TimeLevel level, int precision, bool showContext)
        {
            switch (level)
            {
                case TimeLevel.Milliseconds:
                    if (showContext)
                        return $"{totalSeconds:F2}s"; // 显示为秒
                    return $"{totalSeconds * 1000:F0}ms";

                case TimeLevel.Seconds:
                    if (showContext)
                        return $"{(int)(totalSeconds / 60)}:{(totalSeconds % 60):F2}"; // 显示为分:秒
                    return totalSeconds.ToString($"F{precision}");

                case TimeLevel.Minutes:
                    {
                        int minutes = (int)(totalSeconds / 60);
                        double seconds = totalSeconds % 60;
                        if (showContext)
                            return $"{(int)(totalSeconds / 3600)}:{minutes % 60:D2}:{seconds:F2}"; // 显示为时:分:秒
                        return $"{minutes}:{seconds.ToString($"F{precision}")}";
                    }

                case TimeLevel.Hours:
                    {
                        int hours = (int)(totalSeconds / 3600);
                        int minutes = (int)((totalSeconds % 3600) / 60);
                        double seconds = totalSeconds % 60;
                        if (showContext)
                            return $"{(int)(totalSeconds / 86400)}天 {hours % 24:D2}:{minutes:D2}:{seconds:F2}"; // 显示为天 时:分:秒
                        return $"{hours}:{minutes:D2}:{seconds.ToString($"F{precision}")}";
                    }

                case TimeLevel.Days:
                    {
                        int days = (int)(totalSeconds / 86400);
                        int hours = (int)((totalSeconds % 86400) / 3600);
                        int minutes = (int)((totalSeconds % 3600) / 60);
                        if (showContext)
                            return $"{(int)(totalSeconds / 2592000)}月 {days % 30}天 {hours:D2}:{minutes:D2}"; // 显示为月 天 时:分
                        return $"{days}天 {hours:D2}:{minutes:D2}";
                    }

                case TimeLevel.Months:
                    {
                        int months = (int)(totalSeconds / 2592000);
                        int days = (int)((totalSeconds % 2592000) / 86400);
                        if (showContext)
                            return $"{(int)(totalSeconds / 31536000)}年 {months % 12}月 {days}天"; // 显示为年 月 天
                        return $"{months}月 {days}天";
                    }

                case TimeLevel.Years:
                    {
                        int years = (int)(totalSeconds / 31536000);
                        int months = (int)((totalSeconds % 31536000) / 2592000);
                        return $"{years}年 {months}月";
                    }

                default:
                    return $"{totalSeconds:F2}s";
            }
        }
    }
}