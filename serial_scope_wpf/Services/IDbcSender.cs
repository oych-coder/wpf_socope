using serial_scope_wpf.Models;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// DBC发送器接口
    /// </summary>
    public interface IDbcSender
    {
        /// <summary>
        /// 发送DBC帧
        /// </summary>
        Task<bool> SendFrameAsync(FrameDefinition frameDef, Dictionary<string, double> signalValues);

        /// <summary>
        /// 启动周期性发送
        /// </summary>
        Task<bool> StartPeriodicSendAsync(FrameDefinition frameDef, Dictionary<string, double> signalValues, int periodMs);

        /// <summary>
        /// 停止周期性发送
        /// </summary>
        Task<bool> StopPeriodicSendAsync(FrameDefinition frameDef);

        /// <summary>
        /// 获取所有活跃的周期性发送任务
        /// </summary>
        IEnumerable<(FrameDefinition Frame, Dictionary<string, double> Values, int Period)> GetActivePeriodicSends();
    }
}