namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// 信号值查询接口，提供对接收端已解码信号最新值的只读访问。
    /// 用于 DBC 发送等场景中自动填充依赖接收信号值的字段（如 disconnectID）。
    /// </summary>
    public interface ISignalValueProvider
    {
        /// <summary>
        /// 获取指定信号的当前值（已解码的字符串值）。
        /// 返回 null 表示信号不存在或尚未收到数据。
        /// </summary>
        /// <param name="signalName">DBC/映射中定义的信号名称</param>
        string? GetSignalValue(string signalName);

        /// <summary>
        /// 获取指定信号的当前数值（尝试解析为 double）。
        /// 返回 null 表示信号不存在、尚未收到数据或值无法解析为数字。
        /// </summary>
        /// <param name="signalName">DBC/映射中定义的信号名称</param>
        double? GetSignalNumericValue(string signalName);
    }
}
