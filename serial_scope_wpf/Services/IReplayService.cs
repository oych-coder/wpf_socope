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

        event Action<SerialFrame>? FrameReady;
        event Action? PlaybackStopped;
    }
}
