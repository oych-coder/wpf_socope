using YamlDotNet.Serialization;

namespace serial_scope_wpf.Models
{
    /// <summary>
    /// YAML协议定义根对象
    /// </summary>
    public class YamlProtocolDefinition
    {
        public string Version { get; set; } = "2.0";
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;

        /// <summary>
        /// 协议类型：hex（默认，二进制帧协议）或 at（AT 文本指令协议）
        /// 决定串口数据的分帧和解析方式
        /// </summary>
        [YamlMember(Alias = "protocol_type")]
        public string ProtocolType { get; set; } = "hex";

        public Dictionary<string, string> Nodes { get; set; } = new();
        public YamlFrameProtocol Protocol { get; set; } = new();
        public Dictionary<string, YamlFrameDefinition> Frames { get; set; } = new();

        // 支持多文件加载的帧文件列表
        [YamlMember(Alias = "frame_files")]
        public List<string> FrameFiles { get; set; } = new();

        // 支持DBC文件引用
        [YamlMember(Alias = "dbc_files")]
        public List<string> DbcFiles { get; set; } = new();
    }

    /// <summary>
    /// 帧协议定义
    /// </summary>
    public class YamlFrameProtocol
    {
        public YamlFrameFormat Format { get; set; } = new();
        public YamlFrameTiming Timing { get; set; } = new();
    }

    /// <summary>
    /// 帧格式定义
    /// </summary>
    public class YamlFrameFormat
    {
        [YamlMember(Alias = "header")]
        public List<int> Header { get; set; } = new();           // 帧头字节序列

        [YamlMember(Alias = "length_field_offset")]
        public int? LengthFieldOffset { get; set; }             // 长度字段偏移（从帧头后开始）

        [YamlMember(Alias = "length_field_size")]
        public int? LengthFieldSize { get; set; }               // 长度字段大小（字节）

        [YamlMember(Alias = "length_includes_header")]
        public bool LengthIncludesHeader { get; set; } = false; // 长度是否包含帧头

        [YamlMember(Alias = "length_includes_checksum")]
        public bool LengthIncludesChecksum { get; set; } = true; // 长度是否包含校验和

        [YamlMember(Alias = "length_field_has_complement")]
        public bool LengthFieldHasComplement { get; set; } = false; // 长度字段是否有反码校验

        [YamlMember(Alias = "footer")]
        public List<int> Footer { get; set; } = new();           // 帧尾字节序列

        [YamlMember(Alias = "escape_char")]
        public int? EscapeChar { get; set; }                    // 转义字符

        [YamlMember(Alias = "escape_mask")]
        public int? EscapeMask { get; set; }                    // 转义掩码

        [YamlMember(Alias = "checksum_type")]
        public string ChecksumType { get; set; } = "none";      // 默认校验和类型

        [YamlMember(Alias = "checksum_size")]
        public int? ChecksumSize { get; set; } = 1;             // 校验和大小（字节）

        [YamlMember(Alias = "endianness")]
        public string Endianness { get; set; } = "little";     // 帧级字节序（当前主要用于 YAML 配置兼容保留）
    }

    /// <summary>
    /// 帧时序定义
    /// </summary>
    public class YamlFrameTiming
    {
        [YamlMember(Alias = "inter_frame_timeout")]
        public int InterFrameTimeout { get; set; } = 100;       // 帧间超时(ms)

        [YamlMember(Alias = "response_timeout")]
        public int ResponseTimeout { get; set; } = 500;         // 响应超时(ms)

        [YamlMember(Alias = "min_frame_interval")]
        public int MinFrameInterval { get; set; } = 10;         // 最小帧间隔(ms)
    }

    /// <summary>
    /// YAML帧定义
    /// </summary>
    public class YamlFrameDefinition
    {
        public int Id { get; set; }
        public int Dlc { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Checksum { get; set; } = "none";
        public string Direction { get; set; } = "both"; // tx, rx, both
        public Dictionary<string, YamlSignalDefinition> Signals { get; set; } = new();

        // RSSI紧凑格式支持
        [YamlMember(Alias = "rssi_defaults")]
        public YamlSignalDefinition? RssiDefaults { get; set; }

        [YamlMember(Alias = "rssi_signals")]
        public List<YamlRssiGroup>? RssiSignals { get; set; }
    }

    /// <summary>
    /// RSSI信号组定义（紧凑格式）
    /// </summary>
    public class YamlRssiGroup
    {
        [YamlMember(Alias = "conn")]
        public int Conn { get; set; }

        [YamlMember(Alias = "filter")]
        public string Filter { get; set; } = string.Empty; // "filtered" 或 "raw"

        [YamlMember(Alias = "antennas")]
        public List<List<object>> Antennas { get; set; } = new(); // [[antenna_name, start_bit], ...]
    }

    /// <summary>
    /// YAML信号定义
    /// </summary>
    public class YamlSignalDefinition
    {
        [YamlMember(Alias = "name")]
        public string Name { get; set; } = string.Empty;

        [YamlMember(Alias = "start_bit")]
        public int StartBit { get; set; }

        [YamlMember(Alias = "length")]
        public int Length { get; set; }

        [YamlMember(Alias = "endianness")]
        public string Endianness { get; set; } = "little"; // little 或 big

        [YamlMember(Alias = "scale")]
        public double Scale { get; set; } = 1.0;

        [YamlMember(Alias = "offset")]
        public double Offset { get; set; }

        [YamlMember(Alias = "min")]
        public double Min { get; set; }

        [YamlMember(Alias = "max")]
        public double Max { get; set; }

        [YamlMember(Alias = "unit")]
        public string Unit { get; set; } = string.Empty;

        [YamlMember(Alias = "description")]
        public string Description { get; set; } = string.Empty;

        [YamlMember(Alias = "enum")]
        public Dictionary<int, string>? Enum { get; set; }
    }
}