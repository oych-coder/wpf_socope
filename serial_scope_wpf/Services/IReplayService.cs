using System;
using System.Threading.Tasks;

namespace serial_scope_wpf.Services
{
    public interface IReplayService
    {
        Task LoadAsync(string filePath);
        void Start();
        void Pause();
        void Resume();
        void Stop();
        void SetSpeed(double speed);
    void SetStepMilliseconds(int stepMilliseconds);
        void SetGapFastForwardThresholdMs(int thresholdMs);
        int GetFrameCount();

        event Action<SerialFrame>? FrameReady;
        event Action? PlaybackStopped;
        event Action<string>? DiagnosticLog;
        event Action<double>? GapFastForwarded;
    }
}
