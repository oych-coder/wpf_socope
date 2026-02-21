using System.Collections.Generic;
using System.Threading.Tasks;
using serial_scope_wpf.Models;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 发送列表配置服务接口
    /// </summary>
    public interface ISendListConfigService
    {
        /// <summary>配置文件路径</summary>
        string ConfigFilePath { get; }

        /// <summary>加载DBC发送列表配置</summary>
        Task<IReadOnlyList<DbcSendFrameConfig>> LoadDbcSendFramesAsync();

        /// <summary>加载普通发送列表配置</summary>
        Task<IReadOnlyList<RawSendItemConfig>> LoadRawSendItemsAsync();

        /// <summary>保存DBC发送列表配置</summary>
        Task SaveDbcSendFramesAsync(IEnumerable<DbcSendFrameConfig> frames);

        /// <summary>保存普通发送列表配置</summary>
        Task SaveRawSendItemsAsync(IEnumerable<RawSendItemConfig> items);
    }
}
