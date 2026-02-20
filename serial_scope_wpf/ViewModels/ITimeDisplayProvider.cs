using System;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// 表示支持时间显示格式切换的 ViewModel
    /// </summary>
    public interface ITimeDisplayProvider
    {
        /// <summary>当前时间显示格式</summary>
        TimeFormat TimeDisplayFormat { get; set; }

        /// <summary>切换时间显示格式（相对/绝对）</summary>
        void ToggleTimeDisplayFormat();

        /// <summary>是否允许切换时间显示</summary>
        bool CanToggleTimeDisplay { get; }
    }
}
