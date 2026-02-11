using serial_scope_wpf.Models;

namespace serial_scope_wpf.Models
{
    /// <summary>
    /// 解析后的协议帧
    /// </summary>
    public sealed class ProtocolFrame
    {
        /// <summary>帧ID</summary>
        public int FrameId { get; set; }

        /// <summary>帧名称</summary>
        public string FrameName { get; set; } = string.Empty;

        /// <summary>原始数据</summary>
        public byte[] RawData { get; set; } = Array.Empty<byte>();

        /// <summary>解析出的信号值列表</summary>
        public List<ProtocolSignal> Signals { get; set; } = new();

        /// <summary>校验状态</summary>
        public bool IsValid { get; set; }

        /// <summary>校验错误信息</summary>
        public string ValidationError { get; set; } = string.Empty;

        /// <summary>时间戳</summary>
        public DateTime Timestamp { get; set; }
    }

    /// <summary>
    /// 解析后的信号值
    /// </summary>
    public sealed class ProtocolSignal
    {
        /// <summary>信号名称</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>原始值（解码前）</summary>
        public long RawValue { get; set; }

        /// <summary>物理值（解码后）</summary>
        public double PhysicalValue { get; set; }

        /// <summary>单位</summary>
        public string Unit { get; set; } = string.Empty;

        /// <summary>枚举描述（如果有的话）</summary>
        public string EnumDescription { get; set; } = string.Empty;

        /// <summary>是否在有效范围内</summary>
        public bool IsInRange { get; set; }
    }
}