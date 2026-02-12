using serial_scope_wpf.Models;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 信号编码器接口
    /// 负责将物理信号值编码为原始数据
    /// </summary>
    public interface ISignalEncoder
    {
        /// <summary>
        /// 将物理值转换为原始值
        /// 公式：原始值 = (物理值 - Offset) / Scale
        /// </summary>
        long PhysicalToRaw(double physicalValue, SignalDefinition signal);

        /// <summary>
        /// 将原始值转换为物理值
        /// 公式：物理值 = 原始值 * Scale + Offset
        /// </summary>
        double RawToPhysical(long rawValue, SignalDefinition signal);

        /// <summary>
        /// 将信号值编码到字节数组中
        /// </summary>
        void EncodeSignal(byte[] data, SignalDefinition signal, double physicalValue);

        /// <summary>
        /// 从字节数组中解码信号值
        /// </summary>
        double DecodeSignal(byte[] data, SignalDefinition signal);

        /// <summary>
        /// 验证信号值的有效性
        /// </summary>
        bool ValidateSignalValue(double physicalValue, SignalDefinition signal);
    }
}