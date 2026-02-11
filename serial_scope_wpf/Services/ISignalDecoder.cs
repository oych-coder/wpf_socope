using serial_scope_wpf.Models;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 信号解码器接口
    /// </summary>
    public interface ISignalDecoder
    {
        /// <summary>
        /// 从协议帧中提取信号值
        /// </summary>
        Dictionary<string, double> DecodeSignals(ProtocolFrame frame);

        /// <summary>
        /// 获取指定信号的历史值
        /// </summary>
        List<double> GetSignalHistory(string signalName, int maxCount = 1000);

        /// <summary>
        /// 清除信号历史
        /// </summary>
        void ClearHistory();
    }
}