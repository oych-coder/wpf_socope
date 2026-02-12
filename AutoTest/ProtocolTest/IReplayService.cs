using System;
using System.Threading.Tasks;

namespace ProtocolTest
{
    public interface IReplayService
    {
        /// <summary>
        /// 载入回放文件（解析为内存帧列表）
        /// </summary>
        Task LoadAsync(string filePath);

        /// <summary>
        /// 开始播放（从当前索引）
        /// </summary>
        void Start();

        /// <summary>
        /// 暂停播放
        /// </summary>
        void Pause();

        /// <summary>
        /// 恢复播放（如果之前已暂停）
        /// </summary>
        void Resume();

        /// <summary>
        /// 停止播放并重置位置
        /// </summary>
        void Stop();

        /// <summary>
        /// 设置播放速度倍率（1.0 = 实时）
        /// </summary>
        void SetSpeed(double speed);

        /// <summary>
        /// 跳转到相对于起始时间的偏移（秒）
        /// </summary>
        void SeekByTime(double seconds);

        /// <summary>
        /// 当每个帧准备好时触发（在后台线程），订阅者应在 UI 侧使用 Dispatcher 处理
        /// </summary>
        event Action<SerialFrame>? FrameReady;

        /// <summary>
        /// 播放停止事件
        /// </summary>
        event Action? PlaybackStopped;
    }
}
