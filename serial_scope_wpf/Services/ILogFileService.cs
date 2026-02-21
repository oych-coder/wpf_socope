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
    /// 追加协议帧收发记录到现有文件（固定格式）
    /// </summary>
    Task<bool> AppendSerialFrameRecordAsync(string filePath, string direction, byte[] data, DateTime timestamp);

    /// <summary>
    /// 追加协议帧收发记录并按大小自动切换文件（返回实际写入的文件路径）
    /// </summary>
    Task<string> AppendSerialFrameRecordWithRotationAsync(string filePath, string direction, byte[] data, DateTime timestamp, long maxFileBytes);

    /// <summary>
    /// 追加协议帧收发记录并按大小自动切换文件（同步，返回实际写入的文件路径）
    /// </summary>
    string AppendSerialFrameRecordWithRotationSync(string filePath, string direction, byte[] data, DateTime timestamp, long maxFileBytes);

    /// <summary>
    /// 初始化协议帧日志文件路径（后台写入队列使用）
    /// </summary>
    void InitializeSerialFrameLogPath(string filePath);

    /// <summary>
    /// 将协议帧收发记录加入后台队列（按时间戳排序写入）
    /// </summary>
    void EnqueueSerialFrameRecord(string direction, byte[] data, DateTime timestamp, long maxFileBytes);

        /// <summary>
        /// 获取默认日志文件路径
        /// </summary>
        string GetDefaultLogFilePath();

        /// <summary>
        /// 获取默认协议帧日志文件路径
        /// </summary>
        string GetDefaultSerialFrameLogFilePath();
    }
}