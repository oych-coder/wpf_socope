using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ProtocolTest
{
    /// <summary>
    /// 内存型回放服务（最小实现）
    /// - 在 Load 时把整个日志解析为 List<SerialFrame>
    /// - Start/Pause/Resume/Stop/Seek/SetSpeed 支持
    /// - 触发 FrameReady 事件将每帧发布出去（在后台线程）
    /// </summary>
    public class ReplayService : IReplayService, IDisposable
    {
        private List<SerialFrame> _frames = new List<SerialFrame>();
        private double _speed = 1.0;
        private int _index = 0;
        private CancellationTokenSource? _cts;
        private ManualResetEventSlim _pauseEvent = new ManualResetEventSlim(true);
        private DateTime _baseTimestamp;
        private Stopwatch _playbackClock = new Stopwatch();
        private TimeSpan _playbackOffset = TimeSpan.Zero; // 已经播放的时间（用于暂停/恢复）

        public event Action<SerialFrame>? FrameReady;
        public event Action? PlaybackStopped;

        public ReplayService() { }

        public async Task LoadAsync(string filePath)
        {
            // 使用已有的 SerialLogParser 解析整个文件到内存
            var parser = new SerialLogParser();
            var frames = await Task.Run(() => parser.ParseLogFile(filePath));
            _frames = frames ?? new List<SerialFrame>();

            if (_frames.Count > 0)
            {
                _baseTimestamp = _frames.First().Timestamp;
            }

            _index = 0;
        }

        public void Start()
        {
            if (_frames == null || _frames.Count == 0) return;

            // 如果之前处于暂停状态，Resume 会处理；Start 用于从当前索引开始播放
            if (_cts != null)
            {
                // 已在播放
                return;
            }

            _cts = new CancellationTokenSource();
            _pauseEvent.Set();
            _playbackClock = Stopwatch.StartNew();

            Task.Run(() => PlaybackLoop(_cts.Token));
        }

        public void Pause()
        {
            if (_cts == null) return;
            // 记录已经播放的时间
            _playbackOffset += TimeSpan.FromMilliseconds(_playbackClock.ElapsedMilliseconds * _speed);
            _playbackClock.Stop();
            _pauseEvent.Reset();
        }

        public void Resume()
        {
            if (_cts == null) return;
            _pauseEvent.Set();
            _playbackClock = Stopwatch.StartNew();
        }

        public void Stop()
        {
            if (_cts == null) return;
            _cts.Cancel();
            _pauseEvent.Set();
            _cts = null;
            _index = 0;
            _playbackOffset = TimeSpan.Zero;
            _playbackClock.Reset();
            PlaybackStopped?.Invoke();
        }

        public void SetSpeed(double speed)
        {
            if (speed <= 0) return;
            _speed = speed;
        }

        public void SeekByTime(double seconds)
        {
            if (_frames == null || _frames.Count == 0) return;
            var target = _baseTimestamp + TimeSpan.FromSeconds(seconds);
            // 找到第一个时间戳 >= target
            int i = _frames.FindIndex(f => f.Timestamp >= target);
            if (i < 0) i = _frames.Count - 1;
            _index = Math.Max(0, i);
            // 更新播放偏移
            _playbackOffset = _frames[_index].Timestamp - _baseTimestamp;
            _playbackClock.Restart();
        }

        private void PlaybackLoop(CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested && _index < _frames.Count)
                {
                    _pauseEvent.Wait(token);

                    // 目标相对于起始时间的偏移
                    var targetOffset = _frames[_index].Timestamp - _baseTimestamp;

                    // 已播放时长 = playbackOffset + elapsed*speed
                    var elapsed = TimeSpan.FromMilliseconds(_playbackClock.ElapsedMilliseconds);
                    var played = _playbackOffset + TimeSpan.FromMilliseconds(elapsed.TotalMilliseconds * _speed);

                    if (played >= targetOffset)
                    {
                        // 发布帧
                        var frame = _frames[_index];
                        try
                        {
                            FrameReady?.Invoke(frame);
                        }
                        catch
                        {
                            // 忽略订阅者异常
                        }
                        _index++;
                        continue;
                    }

                    // 计算下一次等待时长（毫秒）
                    var remaining = targetOffset - played;
                    int waitMs = (int)Math.Max(1, remaining.TotalMilliseconds / Math.Max(1.0, _speed));
                    // 移除50ms限制，允许更长的等待时间以保持准确的回放 timing
                    // if (waitMs > 50) waitMs = 50;
                    if (waitMs > 1000) waitMs = 1000; // 最大等待1秒，避免过长的等待
                    Thread.Sleep(waitMs); // 使用Thread.Sleep而不是Task.Delay，避免可能的死锁
                }
            }
            catch (OperationCanceledException)
            {
                // 取消正常
            }
            finally
            {
                // 播放结束或被取消
                _cts = null;
                PlaybackStopped?.Invoke();
            }
        }

        public void Dispose()
        {
            _cts?.Cancel();
            _pauseEvent?.Dispose();
        }
    }
}
