namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// 表示可被清理（清空显示/数据）的 ViewModel 或组件
    /// </summary>
    public interface IClearable
    {
        /// <summary>清空可视/缓存数据</summary>
        void Clear();

        /// <summary>表示当前是否可以执行 Clear 操作</summary>
        bool CanClear { get; }
    }
}
