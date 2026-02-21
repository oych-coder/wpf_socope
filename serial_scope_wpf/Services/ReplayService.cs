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
    private int _stepMilliseconds = 0; // 步长（毫秒），<=0 表示逐帧
        private int _index = 0;
        private CancellationTokenSource? _cts;
        private ManualResetEventSlim _pauseEvent = new ManualResetEventSlim(true);
        private DateTime _baseTimestamp;
        private Stopwatch _playbackClock = new Stopwatch();
        private TimeSpan _playbackOffset = TimeSpan.Zero;
    private TimeSpan _nextStepOffset = TimeSpan.Zero;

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
            _nextStepOffset = _playbackOffset;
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
            _nextStepOffset = TimeSpan.Zero;
            _playbackClock.Reset();
            PlaybackStopped?.Invoke();
        }

        public void SetSpeed(double speed)
        {
            if (speed <= 0) return;
            _speed = speed;
        }

        public void SetStepMilliseconds(int stepMilliseconds)
        {
            _stepMilliseconds = stepMilliseconds;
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

                    Console.WriteLine($"[ReplayService] Loop: index={_index}, played={played.TotalMilliseconds:F0}ms, target={targetOffset.TotalMilliseconds:F0}ms, nextStep={_nextStepOffset.TotalMilliseconds:F0}ms, speed={_speed:F2}, stepMs={_stepMilliseconds}");

                    if (_stepMilliseconds > 0)
                    {
                        var step = TimeSpan.FromMilliseconds(_stepMilliseconds);
                        if (played >= _nextStepOffset + step)
                        {
                            while (played >= _nextStepOffset + step)
                            {
                                _nextStepOffset += step;
                            }

                            // 统计本次窗口内实际发送的帧数，用于判断是否进入空档
                            int emittedCount = 0;
                            while (_index < _frames.Count)
                            {
                                var frameOffset = _frames[_index].Timestamp - _baseTimestamp;
                                if (frameOffset > _nextStepOffset)
                                {
                                    Console.WriteLine($"[ReplayService] Step window reached. frameOffset={frameOffset.TotalMilliseconds:F0}ms > nextStep={_nextStepOffset.TotalMilliseconds:F0}ms, break.");
                                    break;
                                }
                                var frame = _frames[_index];
                                try { FrameReady?.Invoke(frame); }
                                catch (Exception ex)
                                {
                                    Console.WriteLine($"[ReplayService] FrameReady error at index={_index}: {ex}");
                                }
                                _index++;
                                emittedCount++;
                            }

                            Console.WriteLine($"[ReplayService] Step window emitted {emittedCount} frames, index now {_index}.");

                            // 如果当前窗口内没有任何帧，说明进入长时间空档
                            // 此时直接快进到下一帧时间，避免进度条长时间停滞
                            if (emittedCount == 0 && _index < _frames.Count)
                            {
                                var nextFrameOffset = _frames[_index].Timestamp - _baseTimestamp;
                                if (nextFrameOffset > _nextStepOffset)
                                {
                                    Console.WriteLine($"[ReplayService] Gap detected. Fast-forward to nextFrameOffset={nextFrameOffset.TotalMilliseconds:F0}ms.");
                                    _nextStepOffset = nextFrameOffset;
                                    _playbackOffset = nextFrameOffset;
                                    _playbackClock.Restart();
                                }
                            }
                            continue;
                        }

                        var remainingStep = (_nextStepOffset + step) - played;
                        int waitMs = (int)Math.Max(1, remainingStep.TotalMilliseconds / Math.Max(1.0, _speed));
                        if (waitMs > 50) waitMs = 50;
                        Console.WriteLine($"[ReplayService] Waiting for step: {waitMs}ms (remaining {remainingStep.TotalMilliseconds:F0}ms).");
                        Task.Delay(waitMs, token).Wait(token);
                        continue;
                    }

                    if (played >= targetOffset)
                    {
                        var frame = _frames[_index];
                        try { FrameReady?.Invoke(frame); }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[ReplayService] FrameReady error at index={_index}: {ex}");
                        }
                        _index++;
                        continue;
                    }

                    var remaining = targetOffset - played;
                    int waitMsLegacy = (int)Math.Max(1, remaining.TotalMilliseconds / Math.Max(1.0, _speed));
                    if (waitMsLegacy > 50) waitMsLegacy = 50;
                    Console.WriteLine($"[ReplayService] Waiting for frame: {waitMsLegacy}ms (remaining {remaining.TotalMilliseconds:F0}ms).");
                    Task.Delay(waitMsLegacy, token).Wait(token);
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
