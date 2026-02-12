namespace serial_scope_wpf.Models
{
    /// <summary>
    /// 帧定义模型（类似DBC的Message定义）
    /// </summary>
    public sealed class FrameDefinition
    {
        /// <summary>帧名称</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>帧ID（十六进制字符串）</summary>
        public string IdHex { get; set; } = string.Empty;

        /// <summary>帧ID（整数值，用于快速比较）</summary>
        public uint Id { get; set; }

        /// <summary>数据长度（字节数）</summary>
        public int Dlc { get; set; }

        /// <summary>帧描述</summary>
        public string Comment { get; set; } = string.Empty;

        /// <summary>该帧包含的信号列表</summary>
        public List<SignalDefinition> Signals { get; set; } = new();

        /// <summary>校验方式（CRC/Checksum/None）</summary>
        public string ChecksumType { get; set; } = "None";

        /// <summary>是否为周期性帧</summary>
        public bool IsPeriodic { get; set; }

        /// <summary>周期（毫秒，0表示非周期性）</summary>
        public int PeriodMs { get; set; }
    }
}