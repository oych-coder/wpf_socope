using serial_scope_wpf.Models;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 协议解析器接口
    /// </summary>
    public interface IProtocolParser
    {
        /// <summary>
        /// 加载协议定义文件
        /// </summary>
        Task<bool> LoadProtocolDefinitionAsync(string filePath);

        /// <summary>
        /// 解析接收到的数据帧
        /// </summary>
        ProtocolFrame? ParseFrame(byte[] data);

        /// <summary>
        /// 根据帧ID获取帧定义
        /// </summary>
        FrameDefinition? GetFrameDefinition(uint frameId);

        /// <summary>
        /// 获取所有帧定义
        /// </summary>
        IEnumerable<FrameDefinition> GetAllFrameDefinitions();

        /// <summary>
        /// 验证帧校验和
        /// </summary>
        bool ValidateChecksum(byte[] data, FrameDefinition frameDef);

        /// <summary>
        /// 获取当前加载的协议类型（"hex" 或 "at"），默认 "hex"
        /// </summary>
        string ProtocolType { get; }
    }
}