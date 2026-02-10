namespace serial_scope_wpf.Models
{
    /// <summary>
    /// 面板状态枚举
    /// </summary>
    public enum PanelState
    {
        /// <summary>停靠在主窗口内部</summary>
        Docked,
        /// <summary>最小化（只显示标题栏按钮）</summary>
        Minimized,
        /// <summary>最大化（占据整个内容区）</summary>
        Maximized,
        /// <summary>已关闭（不显示）</summary>
        Closed,
        /// <summary>浮动窗口</summary>
        Float
    }

    /// <summary>
    /// 面板信息模型，描述单个可停靠面板的基本属性
    /// </summary>
    public class PanelInfo
    {
        /// <summary>面板唯一标识</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>面板显示标题</summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>面板图标（Segoe MDL2 Assets 字符）</summary>
        public string Icon { get; set; } = string.Empty;
    }
}
