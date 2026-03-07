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


}
