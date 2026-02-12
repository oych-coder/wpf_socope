using System.Collections.Generic;
using serial_scope_wpf.Models;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 日志文件服务接口
    /// 负责保存Trace记录、发送数据、接收数据到日志文件
    /// </summary>
    public interface ILogFileService
    {
        /// <summary>
        /// 保存Trace记录到文件
        /// </summary>
        Task<bool> SaveTraceRecordsAsync(string filePath, IEnumerable<TraceEntry> records);

        /// <summary>
        /// 保存发送数据到文件
        /// </summary>
        Task<bool> SaveSentDataAsync(string filePath, byte[] data, DateTime timestamp);

        /// <summary>
        /// 保存接收数据到文件
        /// </summary>
        Task<bool> SaveReceivedDataAsync(string filePath, byte[] data, DateTime timestamp);

        /// <summary>
        /// 追加Trace记录到现有文件
        /// </summary>
        Task<bool> AppendTraceRecordAsync(string filePath, TraceEntry record);

        /// <summary>
        /// 追加发送数据到现有文件
        /// </summary>
        Task<bool> AppendSentDataAsync(string filePath, byte[] data, DateTime timestamp);

        /// <summary>
        /// 追加接收数据到现有文件
        /// </summary>
        Task<bool> AppendReceivedDataAsync(string filePath, byte[] data, DateTime timestamp);

        /// <summary>
        /// 获取默认日志文件路径
        /// </summary>
        string GetDefaultLogFilePath();
    }
}