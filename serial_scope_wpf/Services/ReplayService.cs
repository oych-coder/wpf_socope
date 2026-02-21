using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using serial_scope_wpf.Helpers;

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
    private long _lastEmitTicks;
    private long _lastStallLogTicks;
    private int _gapFastForwardThresholdMs = 2000; // 空档快进阈值（毫秒）

        public event Action<SerialFrame>? FrameReady;
        public event Action? PlaybackStopped;
        public event Action<string>? DiagnosticLog;
    public event Action<double>? GapFastForwarded;

        public ReplayService() { }

        public async Task LoadAsync(string filePath)
        {
            var parser = new SerialLogParser();
            var frames = await Task.Run(() => parser.ParseLogFile(filePath));
            _frames = frames ?? new List<SerialFrame>();
            if (_frames.Count > 0) _baseTimestamp = _frames[0].Timestamp;
            _index = 0;
            LogDiagnostic($"Load: file={filePath}, frames={_frames.Count}.");
        }

        public void Start()
        {
            if (_frames == null || _frames.Count == 0) return;
            if (_cts != null) return;
            _cts = new CancellationTokenSource();
            _pauseEvent.Set();
            _playbackClock = Stopwatch.StartNew();
            _nextStepOffset = _playbackOffset;
            _lastEmitTicks = DateTime.UtcNow.Ticks;
            _lastStallLogTicks = 0;
            LogDiagnostic($"Start: index={_index}, speed={_speed:F2}, stepMs={_stepMilliseconds}, total={_frames.Count}.");
            Task.Run(() => PlaybackLoop(_cts.Token));
        }

        public void Pause()
        {
            if (_cts == null) return;
            _playbackOffset += TimeSpan.FromMilliseconds(_playbackClock.ElapsedMilliseconds * _speed);
            _playbackClock.Stop();
            _pauseEvent.Reset();
            LogDiagnostic($"Pause: index={_index}, offset={_playbackOffset.TotalMilliseconds:F0}ms.");
        }

        public void Resume()
        {
            if (_cts == null) return;
            _pauseEvent.Set();
            _playbackClock = Stopwatch.StartNew();
            LogDiagnostic($"Resume: index={_index}, offset={_playbackOffset.TotalMilliseconds:F0}ms.");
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
            LogDiagnostic("Stop: reset playback state.");
            PlaybackStopped?.Invoke();
        }

        public void SetSpeed(double speed)
        {
            if (speed <= 0) return;
            _speed = speed;
            LogDiagnostic($"SetSpeed: speed={_speed:F2}.");
        }

        public void SetStepMilliseconds(int stepMilliseconds)
        {
            _stepMilliseconds = stepMilliseconds;
            LogDiagnostic($"SetStepMilliseconds: stepMs={_stepMilliseconds}.");
        }

        public void SetGapFastForwardThresholdMs(int thresholdMs)
        {
            if (thresholdMs < 0) return;
            _gapFastForwardThresholdMs = thresholdMs;
            LogDiagnostic($"SetGapFastForwardThresholdMs: thresholdMs={_gapFastForwardThresholdMs}.");
        }

        public int GetFrameCount()
        {
            return _frames.Count;
        }

        private void PlaybackLoop(CancellationToken token)
        {
            LogDiagnostic("PlaybackLoop: started.");
            try
            {
                while (!token.IsCancellationRequested && _index < _frames.Count)
                {
                    _pauseEvent.Wait(token);
                    var targetOffset = _frames[_index].Timestamp - _baseTimestamp;
                    var elapsed = TimeSpan.FromMilliseconds(_playbackClock.ElapsedMilliseconds);
                    var played = _playbackOffset + TimeSpan.FromMilliseconds(elapsed.TotalMilliseconds * _speed);

                    long nowTicks = DateTime.UtcNow.Ticks;
                    if (nowTicks - _lastEmitTicks > TimeSpan.FromSeconds(5).Ticks
                        && nowTicks - _lastStallLogTicks > TimeSpan.FromSeconds(5).Ticks)
                    {
                        _lastStallLogTicks = nowTicks;
                        LogDiagnostic($"StallDetect: index={_index}, played={played.TotalMilliseconds:F0}ms, target={targetOffset.TotalMilliseconds:F0}ms, nextStep={_nextStepOffset.TotalMilliseconds:F0}ms, speed={_speed:F2}, stepMs={_stepMilliseconds}, paused={!_pauseEvent.IsSet}.");
                    }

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
                                    LogDiagnostic($"StepWindow: break at index={_index}, frameOffset={frameOffset.TotalMilliseconds:F0}ms, nextStep={_nextStepOffset.TotalMilliseconds:F0}ms.");
                                    break;
                                }
                                var frame = _frames[_index];
                                try { FrameReady?.Invoke(frame); }
                                catch (Exception ex)
                                {
                                    LogDiagnostic($"FrameReady error at index={_index}: {ex.Message}");
                                }
                                _index++;
                                emittedCount++;
                                _lastEmitTicks = DateTime.UtcNow.Ticks;
                            }

                            LogDiagnostic($"StepWindow: emitted={emittedCount}, index={_index}.");

                            // 如果当前窗口内没有任何帧，说明进入长时间空档
                            // 此时直接快进到下一帧时间，避免进度条长时间停滞
                            if (emittedCount == 0 && _index < _frames.Count)
                            {
                                var nextFrameOffset = _frames[_index].Timestamp - _baseTimestamp;
                                if (nextFrameOffset > _nextStepOffset)
                                {
                                    var gapSeconds = (nextFrameOffset - _nextStepOffset).TotalSeconds;
                                    LogDiagnostic($"GapFastForward: nextFrameOffset={nextFrameOffset.TotalMilliseconds:F0}ms.");
                                    _nextStepOffset = nextFrameOffset;
                                    _playbackOffset = nextFrameOffset;
                                    _playbackClock.Restart();
                                    GapFastForwarded?.Invoke(gapSeconds);
                                }
                            }
                            continue;
                        }

                        var remainingStep = (_nextStepOffset + step) - played;
                        int waitMs = (int)Math.Max(1, remainingStep.TotalMilliseconds / Math.Max(1.0, _speed));
                        if (waitMs > 50) waitMs = 50;
                        WaitWithPrecision(waitMs, token);
                        continue;
                    }

                    if (played >= targetOffset)
                    {
                        var frame = _frames[_index];
                        try { FrameReady?.Invoke(frame); }
                        catch (Exception ex)
                        {
                            LogDiagnostic($"FrameReady error at index={_index}: {ex.Message}");
                        }
                        _index++;
                        _lastEmitTicks = DateTime.UtcNow.Ticks;
                        continue;
                    }

                    var remaining = targetOffset - played;
                    // 非步进模式下遇到长时间空档，直接快进到下一帧时间，避免长时间等待
                    if (_gapFastForwardThresholdMs > 0 && remaining.TotalMilliseconds > _gapFastForwardThresholdMs)
                    {
                        LogDiagnostic($"GapFastForwardLegacy: remaining={remaining.TotalMilliseconds:F0}ms, target={targetOffset.TotalMilliseconds:F0}ms.");
                        _playbackOffset = targetOffset;
                        _playbackClock.Restart();
                        GapFastForwarded?.Invoke(remaining.TotalSeconds);
                        continue;
                    }
                    int waitMsLegacy = (int)Math.Max(1, remaining.TotalMilliseconds / Math.Max(1.0, _speed));
                    if (waitMsLegacy > 50) waitMsLegacy = 50;
                    WaitWithPrecision(waitMsLegacy, token);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                LogDiagnostic($"PlaybackLoop exception: {ex.Message}");
            }
            finally
            {
                if (token.IsCancellationRequested)
                {
                    LogDiagnostic($"PlaybackLoop: canceled at index={_index}.");
                }
                else if (_index >= _frames.Count)
                {
                    LogDiagnostic("PlaybackLoop: reached end of frames.");
                }
                _cts = null;
                PlaybackStopped?.Invoke();
            }
        }

        private static void WaitWithPrecision(int waitMs, CancellationToken token)
        {
            // 低毫秒级使用自旋等待，降低系统定时器分辨率导致的抖动
            if (waitMs <= 3)
            {
                long start = Stopwatch.GetTimestamp();
                long target = start + (long)(waitMs / 1000.0 * Stopwatch.Frequency);
                while (Stopwatch.GetTimestamp() < target)
                {
                    if (token.IsCancellationRequested)
                    {
                        token.ThrowIfCancellationRequested();
                    }
                    Thread.SpinWait(50);
                }
                return;
            }

            Task.Delay(waitMs, token).Wait(token);
        }

        private void LogDiagnostic(string message)
        {
            DiagnosticLog?.Invoke($"[ReplayService] {message}");
            DebugLog.WriteLine($"[ReplayService] {message}");
        }

        public void Dispose()
        {
            _cts?.Cancel();
            _pauseEvent?.Dispose();
        }
    }
}
