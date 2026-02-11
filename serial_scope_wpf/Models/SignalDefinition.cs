namespace serial_scope_wpf.Models
{
    /// <summary>
    /// 信号定义模型（类似DBC的Signal定义）
    /// </summary>
    public sealed class SignalDefinition
    {
        /// <summary>信号名称</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>起始位</summary>
        public int StartBit { get; set; }

        /// <summary>位长度</summary>
        public int Length { get; set; }

        /// <summary>字节序（0=Intel小端，1=Motorola大端）</summary>
        public int Endianness { get; set; }

        /// <summary>缩放因子</summary>
        public double Scale { get; set; } = 1.0;

        /// <summary>偏移量</summary>
        public double Offset { get; set; }

        /// <summary>最小值</summary>
        public double Min { get; set; }

        /// <summary>最大值</summary>
        public double Max { get; set; }

        /// <summary>单位</summary>
        public string Unit { get; set; } = string.Empty;

        /// <summary>信号描述</summary>
        public string Comment { get; set; } = string.Empty;

        /// <summary>枚举值定义（可选）</summary>
        public Dictionary<int, string>? EnumValues { get; set; }

        /// <summary>是否为有符号数</summary>
        public bool IsSigned { get; set; }

        /// <summary>信号颜色（用于波形显示）</summary>
        public string Color { get; set; } = "#0078D4";
    }
}