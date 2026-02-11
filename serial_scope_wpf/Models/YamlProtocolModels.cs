using System.Collections.Generic;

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
        public Dictionary<string, string> Nodes { get; set; } = new();
        public Dictionary<string, YamlFrameDefinition> Frames { get; set; } = new();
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
    }

    /// <summary>
    /// YAML信号定义
    /// </summary>
    public class YamlSignalDefinition
    {
        public string Name { get; set; } = string.Empty;
        public int StartBit { get; set; }
        public int Length { get; set; }
        public string Endianness { get; set; } = "little"; // little 或 big
        public double Scale { get; set; } = 1.0;
        public double Offset { get; set; }
        public double Min { get; set; }
        public double Max { get; set; }
        public string Unit { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public Dictionary<int, string>? Enum { get; set; }
    }
}