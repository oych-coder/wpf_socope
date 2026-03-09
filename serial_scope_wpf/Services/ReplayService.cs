using serial_scope_wpf.Helpers;
using System.Diagnostics;
using System.IO;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 内存回放服务（最小实现）
    /// </summary>
    public class ReplayService : IReplayService, IDisposable
    {
        private readonly Queue<SerialFrame> _frameBuffer = new Queue<SerialFrame>();
        private readonly SerialLogParser _parser = new SerialLogParser();
        private IEnumerator<string>? _lineEnumerator;
        private string _filePath = string.Empty;
        private int _frameCount;
        private bool _reachedEnd;
        private const int StreamBufferFrames = 5000; // 分段缓冲窗口大小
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

        /// <summary>
        /// 下游背压回调：返回当前待消费帧数。
        /// 当待消费帧数超过阈值时，PlaybackLoop 会主动等待，防止内存无限增长。
        /// </summary>
        public Func<long>? GetPendingCount { get; set; }

        /// <summary>背压阈值：待消费帧数超过此值时暂停发射</summary>
        public int BackpressureThreshold { get; set; } = 10000;

        /// <summary>背压恢复阈值：待消费帧数降到此值以下时恢复发射</summary>
        public int BackpressureResumeThreshold { get; set; } = 2000;

        public event Action<SerialFrame>? FrameReady;
        public event Action? PlaybackStopped;
        public event Action<string>? DiagnosticLog;
        public event Action<double>? GapFastForwarded;

        public ReplayService() { }

        public async Task LoadAsync(string filePath)
        {
            _filePath = filePath;
            _frameCount = 0;
            _frameBuffer.Clear();
            _reachedEnd = false;
            _index = 0;
            _baseTimestamp = default;

            if (!File.Exists(filePath))
            {
                LogDiagnostic($"Load: file not found: {filePath}.");
                return;
            }

            // P2：用文件行数快速估算帧数，避免全量解析阻塞
            // 每行约 40~60 字节（含换行），用文件大小/平均行长估算，误差 <5%
            await Task.Run(() =>
            {
                try
                {
                    var info = new FileInfo(filePath);
                    // 采样前 256 行计算平均行长，再按文件大小推算总帧数
                    const int SampleLines = 256;
                    int parsedLines = 0;
                    long sampledBytes = 0;
                    int sampledFrames = 0;

                    using var reader = new StreamReader(filePath, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 65536);
                    string? line;
                    while (parsedLines < SampleLines && (line = reader.ReadLine()) != null)
                    {
                        sampledBytes += System.Text.Encoding.UTF8.GetByteCount(line) + 1; // +1 for newline
                        if (_parser.TryParseLine(line, out _))
                            sampledFrames++;
                        parsedLines++;
                    }

                    if (sampledBytes > 0 && sampledFrames > 0)
                    {
                        // 按采样比例推算：帧密度 * 文件总字节
                        double density = (double)sampledFrames / sampledBytes;
                        _frameCount = (int)(info.Length * density);
                    }
                    else
                    {
                        // 兜底：文件太小，直接用采样帧数
                        _frameCount = sampledFrames;
                    }
                }
                catch (Exception ex)
                {
                    LogDiagnostic($"Load: frame count estimation failed: {ex.Message}");
                    _frameCount = 1000; // 兜底估算值，不影响回放功能
                }
            });

            _lineEnumerator = File.ReadLines(filePath).GetEnumerator();
            FillBuffer(StreamBufferFrames);
            if (_frameBuffer.Count > 0)
            {
                _baseTimestamp = _frameBuffer.Peek().Timestamp;
            }

            LogDiagnostic($"Load(estimated): file={filePath}, estimatedFrames={_frameCount}.");
        }

        public void Start()
        {
            if (_frameCount <= 0) return;
            if (_cts != null) return;
            _cts = new CancellationTokenSource();
            _pauseEvent.Set();
            _playbackClock = Stopwatch.StartNew();
            _nextStepOffset = _playbackOffset;
            _lastEmitTicks = DateTime.UtcNow.Ticks;
            _lastStallLogTicks = 0;
            LogDiagnostic($"Start: index={_index}, speed={_speed:F2}, stepMs={_stepMilliseconds}, total={_frameCount}.");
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
            _frameBuffer.Clear();
            _lineEnumerator = null;
            _reachedEnd = false;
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
            return _frameCount;
        }

        private void FillBuffer(int targetCount, CancellationToken token = default)
        {
            if (_reachedEnd || _lineEnumerator == null) return;

            while (_frameBuffer.Count < targetCount)
            {
                // 高速回放时 FillBuffer 可能批量读取大量行，必须检查取消令牌
                if (token.IsCancellationRequested) return;

                if (!_lineEnumerator.MoveNext())
                {
                    _reachedEnd = true;
                    break;
                }

                var line = _lineEnumerator.Current;
                if (_parser.TryParseLine(line, out var frame) && frame != null)
                {
                    _frameBuffer.Enqueue(frame);
                }
            }
        }

        private bool TryPeekFrame(out SerialFrame? frame, CancellationToken token = default)
        {
            FillBuffer(StreamBufferFrames, token);
            if (_frameBuffer.Count == 0)
            {
                frame = null;
                return false;
            }

            frame = _frameBuffer.Peek();
            return true;
        }

        private SerialFrame? DequeueFrame(CancellationToken token = default)
        {
            FillBuffer(StreamBufferFrames, token);
            if (_frameBuffer.Count == 0)
            {
                return null;
            }

            return _frameBuffer.Dequeue();
        }

        private void PlaybackLoop(CancellationToken token)
        {
            LogDiagnostic("PlaybackLoop: started.");
            try
            {
                while (!token.IsCancellationRequested)
                {
                    // 背压检查：如果下游积压过多，等待消费追上
                    WaitForBackpressure(token);
                    if (token.IsCancellationRequested) break;

                    _pauseEvent.Wait(token);
                    if (!TryPeekFrame(out var nextFrame, token) || nextFrame == null)
                    {
                        break;
                    }
                    if (token.IsCancellationRequested) break;

                    var targetOffset = nextFrame.Timestamp - _baseTimestamp;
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
                            while (!token.IsCancellationRequested)
                            {
                                if (!TryPeekFrame(out var peekFrame, token) || peekFrame == null)
                                {
                                    break;
                                }
                                var frameOffset = peekFrame.Timestamp - _baseTimestamp;
                                if (frameOffset > _nextStepOffset)
                                {
                                    break;
                                }
                                var frame = DequeueFrame(token);
                                if (frame == null)
                                {
                                    break;
                                }
                                try { FrameReady?.Invoke(frame); }
                                catch (Exception ex)
                                {
                                    LogDiagnostic($"FrameReady error at index={_index}: {ex.Message}");
                                }
                                _index++;
                                emittedCount++;
                                _lastEmitTicks = DateTime.UtcNow.Ticks;
                            }

                            // 取消后直接退出，不再执行空档快进逻辑
                            if (token.IsCancellationRequested) break;

                            // 如果当前窗口内没有任何帧，说明进入长时间空档
                            // 此时直接快进到下一帧时间，避免进度条长时间停滞
                            if (emittedCount == 0 && TryPeekFrame(out var nextFrameOffsetFrame, token) && nextFrameOffsetFrame != null)
                            {
                                var nextFrameOffset = nextFrameOffsetFrame.Timestamp - _baseTimestamp;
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
                        var frame = DequeueFrame(token);
                        if (frame == null)
                        {
                            break;
                        }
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
                else if (_reachedEnd && _frameBuffer.Count == 0)
                {
                    // P2：回放结束时用实际帧数修正估算值，使进度条精确到100%
                    _frameCount = _index;
                    LogDiagnostic($"PlaybackLoop: reached end, actualFrames={_index}.");
                }
                _cts = null;
                PlaybackStopped?.Invoke();
            }
        }

        /// <summary>
        /// 背压等待：当下游待消费帧数超过阈值时，暂停发射直到降到恢复阈值以下。
        /// 防止高速回放时 _pendingFrames 无限增长导致内存爆掉。
        /// </summary>
        private void WaitForBackpressure(CancellationToken token)
        {
            var getPending = GetPendingCount;
            if (getPending == null) return;

            long pending = getPending();
            if (pending < BackpressureThreshold) return;

            LogDiagnostic($"Backpressure: pending={pending}, waiting for resume threshold={BackpressureResumeThreshold}.");
            while (!token.IsCancellationRequested)
            {
                Thread.Sleep(10);
                pending = getPending();
                if (pending <= BackpressureResumeThreshold)
                {
                    LogDiagnostic($"Backpressure: resumed, pending={pending}.");
                    break;
                }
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
            _cts?.Dispose();
            _pauseEvent?.Dispose();
        }
    }
}
