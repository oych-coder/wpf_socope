namespace serial_scope_wpf.Models
{
    // 表示单个字段的映射规则
    public sealed class FieldMapping
    {
        // 要更新的信号名称（对应 SignalItem.Name）
        public string Signal { get; set; } = string.Empty;

        // 字节偏移（相对于 CMD 后第一个字节，也就是 payload 起点的字节索引）
        // JSON 字段名: "offsetByte"
        // 仅 Hex 模式使用
        public int OffsetByte { get; set; }

        // 数据类型，例如: int8, uint8, int16, uint16, int32, uint32, float32, bit
        // AT 模式额外支持: string, decimal（逗号分隔参数的文本解析）
        public string Type { get; set; } = string.Empty;

        // 字节序：LE 或 BE（对单字节类型可忽略）
        public string Endianness { get; set; } = "LE";

        // 单位（可选）
        public string Unit { get; set; } = string.Empty;

        // 因子（可选），用于缩放原始值
        public double Factor { get; set; } = 1.0;

        // 位偏移（可选），用于 bit 类型，指定字节内要提取的起始 bit 位（0-7）
        // JSON 字段名: "offsetBit"
        public int? OffsetBit { get; set; }

        // 位宽（可选），用于 bit 类型，指定要提取的 bit 位数（默认1，省略即为1）
        public int? BitLength { get; set; }

        // ── AT 模式专用字段 ──

        // 参数索引（AT 模式）：指定从逗号分隔的参数列表中取第几个参数（0-based）
        // 例如 "+WS_DATA:0,4,test" 中 paramIndex=0 取 "0"，paramIndex=1 取 "4"
        // JSON 字段名: "paramIndex"
        public int? ParamIndex { get; set; }
    }

    // 表示某个命令的字段映射集合
    public sealed class CmdMapping
    {
        // 命令码（0-255），Hex 模式使用
        public int Cmd { get; set; }

        // 命令名称（AT 模式使用），例如 "WS_DATA"、"BLEADDR"、"RSSI"
        // JSON 字段名: "cmdName"
        // 当 cmdName 非空时，按字符串匹配 AT 命令名；否则按 Cmd 字节值匹配 Hex 命令码
        public string? CmdName { get; set; }

        // 字段列表
        public List<FieldMapping> Fields { get; set; } = new List<FieldMapping>();
    }

    // 根对象，用于从 JSON 反序列化
    public sealed class SignalMappingRoot
    {
        public List<CmdMapping> Mappings { get; set; } = new List<CmdMapping>();
    }
}
