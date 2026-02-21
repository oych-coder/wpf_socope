using System.Collections.Generic;

namespace serial_scope_wpf.Models
{
    /// <summary>
    /// 发送列表配置根对象
    /// </summary>
    public sealed class SendListConfigRoot
    {
        public List<DbcSendFrameConfig> DbcSendFrames { get; set; } = new();
        public List<RawSendItemConfig> RawSendItems { get; set; } = new();
    }

    /// <summary>
    /// DBC发送帧配置（用于持久化）
    /// </summary>
    public sealed class DbcSendFrameConfig
    {
        public bool IsSelected { get; set; }
        public string MessageName { get; set; } = string.Empty;
        public string IdHex { get; set; } = string.Empty;
        public int PeriodMs { get; set; }
        public int Dlc { get; set; }
        public string[] Bytes { get; set; } = new string[0];
    }

    /// <summary>
    /// 普通发送列表项配置（用于持久化）
    /// </summary>
    public sealed class RawSendItemConfig
    {
        public int Index { get; set; }
        public string Data { get; set; } = string.Empty;
        public SendType Type { get; set; }
        public int Interval { get; set; }
        public int Count { get; set; } = 1;
        public bool IsSelected { get; set; }
    }
}
