using System.Collections.ObjectModel;
using serial_scope_wpf.ViewModels.Base;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// 回放控制 ViewModel
    /// 支持文件列表管理、速度倍率、进度、播放/暂停/停止
    /// </summary>
    public sealed class ReplayViewModel : ObservableObject
    {
        private double _speedMultiplier = 1.0;
        private double _progress;
        private string _currentTime = "00:00:00";
        private string _totalTime = "00:00:00";
        private bool _isPlaying;
        private bool _isPaused;

        public ObservableCollection<ReplayFileViewModel> ReplayFiles { get; }

        /// <summary>回放速度倍率</summary>
        public double SpeedMultiplier
        {
            get => _speedMultiplier;
            set => SetProperty(ref _speedMultiplier, value);
        }

        /// <summary>进度条 0~100</summary>
        public double Progress
        {
            get => _progress;
            set => SetProperty(ref _progress, value);
        }

        /// <summary>当前回放时间</summary>
        public string CurrentTime
        {
            get => _currentTime;
            set => SetProperty(ref _currentTime, value);
        }

        /// <summary>总时长</summary>
        public string TotalTime
        {
            get => _totalTime;
            set => SetProperty(ref _totalTime, value);
        }

        /// <summary>是否正在播放</summary>
        public bool IsPlaying
        {
            get => _isPlaying;
            set => SetProperty(ref _isPlaying, value);
        }

        /// <summary>是否暂停</summary>
        public bool IsPaused
        {
            get => _isPaused;
            set => SetProperty(ref _isPaused, value);
        }

        // ── 命令 ──
        public RelayCommand AddFileCommand { get; }
        public RelayCommand RemoveSelectedCommand { get; }
        public RelayCommand MoveUpCommand { get; }
        public RelayCommand MoveDownCommand { get; }
        public RelayCommand ClearAllCommand { get; }
        public RelayCommand PlayCommand { get; }
        public RelayCommand PauseCommand { get; }
        public RelayCommand StopCommand { get; }
        public RelayCommand SetSpeedCommand { get; }

        public ReplayViewModel(ObservableCollection<ReplayFileViewModel> replayFiles)
        {
            ReplayFiles = replayFiles;

            AddFileCommand = new RelayCommand(_ => { /* 阶段5f实现 */ });
            RemoveSelectedCommand = new RelayCommand(_ => { /* 阶段5f实现 */ });
            MoveUpCommand = new RelayCommand(_ => { /* 阶段5f实现 */ });
            MoveDownCommand = new RelayCommand(_ => { /* 阶段5f实现 */ });
            ClearAllCommand = new RelayCommand(_ => ReplayFiles.Clear());
            PlayCommand = new RelayCommand(_ => { IsPlaying = true; IsPaused = false; });
            PauseCommand = new RelayCommand(_ => { IsPaused = true; });
            StopCommand = new RelayCommand(_ => { IsPlaying = false; IsPaused = false; Progress = 0; });
            SetSpeedCommand = new RelayCommand(p =>
            {
                if (p is string s && double.TryParse(s, out var speed))
                    SpeedMultiplier = speed;
            });
        }
    }
}
