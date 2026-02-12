namespace serial_scope_wpf.Models
{
    /// <summary>
    /// 串口信息
    /// </summary>
    public class SerialPortInfo
    {
        /// <summary>端口名，如COM3</summary>
        public string PortName { get; set; } = string.Empty;

        /// <summary>显示名称，包含描述信息</summary>
        public string DisplayName { get; set; } = string.Empty;

        public override string ToString() => DisplayName;

        public override bool Equals(object? obj)
        {
            return obj is SerialPortInfo info && PortName == info.PortName;
        }

        public override int GetHashCode()
        {
            return PortName.GetHashCode();
        }
    }
}