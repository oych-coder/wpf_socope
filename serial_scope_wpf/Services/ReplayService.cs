using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 内存回放服务（最小实现）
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
        private TimeSpan _playbackOffset = TimeSpan.Zero;

        public event Action<SerialFrame>? FrameReady;
        public event Action? PlaybackStopped;

        public ReplayService() { }

        public async Task LoadAsync(string filePath)
        {
            var parser = new SerialLogParser();
            var frames = await Task.Run(() => parser.ParseLogFile(filePath));
            _frames = frames ?? new List<SerialFrame>();
            if (_frames.Count > 0) _baseTimestamp = _frames[0].Timestamp;
            _index = 0;
        }

        public void Start()
        {
            if (_frames == null || _frames.Count == 0) return;
            if (_cts != null) return;
            _cts = new CancellationTokenSource();
            _pauseEvent.Set();
            _playbackClock = Stopwatch.StartNew();
            Task.Run(() => PlaybackLoop(_cts.Token));
        }

        public void Pause()
        {
            if (_cts == null) return;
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

        public int GetFrameCount()
        {
            return _frames.Count;
        }

        private void PlaybackLoop(CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested && _index < _frames.Count)
                {
                    _pauseEvent.Wait(token);
                    var targetOffset = _frames[_index].Timestamp - _baseTimestamp;
                    var elapsed = TimeSpan.FromMilliseconds(_playbackClock.ElapsedMilliseconds);
                    var played = _playbackOffset + TimeSpan.FromMilliseconds(elapsed.TotalMilliseconds * _speed);
                    if (played >= targetOffset)
                    {
                        var frame = _frames[_index];
                        try { FrameReady?.Invoke(frame); } catch { }
                        _index++;
                        continue;
                    }
                    var remaining = targetOffset - played;
                    int waitMs = (int)Math.Max(1, remaining.TotalMilliseconds / Math.Max(1.0, _speed));
                    // 移除50ms限制，允许更长的等待时间以保持准确的回放 timing
                    // if (waitMs > 50) waitMs = 50;
                    if (waitMs > 1000) waitMs = 1000; // 最大等待1秒，避免过长的等待
                    Thread.Sleep(waitMs); // 使用Thread.Sleep而不是Task.Delay，避免可能的死锁
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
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
