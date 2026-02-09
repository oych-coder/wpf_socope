namespace serial_scope_wpf.Models
{
    /// <summary>
    /// 普通发送历史记录模型
    /// </summary>
    public sealed class RawSendHistory
    {
        public int Index { get; set; }              // 序号
        public string TimeStamp { get; set; } = string.Empty;  // 发送时间
        public string Content { get; set; } = string.Empty;    // 发送内容
        public int Length { get; set; }              // 数据长度
    }
}
