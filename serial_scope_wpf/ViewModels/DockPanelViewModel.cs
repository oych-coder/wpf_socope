using System.Windows;
using serial_scope_wpf.Models;
using serial_scope_wpf.ViewModels.Base;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// 可停靠面板 ViewModel
    /// 每个面板拥有独立的状态（停靠/最小化/最大化/关闭/浮动）
    /// 包含标题栏操作命令（最小化、还原、最大化、关闭）
    /// </summary>
    public sealed class DockPanelViewModel : ObservableObject
    {
        // ── 面板基本属性 ──
        private string _title = string.Empty;
        private string _icon = string.Empty;
        private PanelState _state = PanelState.Docked;
        private bool _isActive;

        // ── 浮动窗口位置/大小 ──
        private double _floatLeft = 100;
        private double _floatTop = 100;
        private double _floatWidth = 600;
        private double _floatHeight = 400;

        // ── 还原前的状态记忆 ──
        private PanelState _stateBeforeMaximize = PanelState.Docked;

        /// <summary>面板唯一标识</summary>
        public string PanelId { get; }

        /// <summary>面板标题</summary>
        public string Title
        {
            get => _title;
            set => SetProperty(ref _title, value);
        }

        /// <summary>面板图标（Segoe MDL2 Assets 字符）</summary>
        public string Icon
        {
            get => _icon;
            set => SetProperty(ref _icon, value);
        }

        /// <summary>面板当前状态</summary>
        public PanelState State
        {
            get => _state;
            set
            {
                if (SetProperty(ref _state, value))
                {
                    OnPropertyChanged(nameof(IsDocked));
                    OnPropertyChanged(nameof(IsMinimized));
                    OnPropertyChanged(nameof(IsMaximized));
                    OnPropertyChanged(nameof(IsClosed));
                    OnPropertyChanged(nameof(IsFloat));
                    OnPropertyChanged(nameof(IsVisible));
                    OnPropertyChanged(nameof(DockedVisibility));
                }
            }
        }

        /// <summary>面板是否处于活动/聚焦状态</summary>
        public bool IsActive
        {
            get => _isActive;
            set => SetProperty(ref _isActive, value);
        }

        // ── 状态便捷属性 ──
        public bool IsDocked => _state == PanelState.Docked;
        public bool IsMinimized => _state == PanelState.Minimized;
        public bool IsMaximized => _state == PanelState.Maximized;
        public bool IsClosed => _state == PanelState.Closed;
        public bool IsFloat => _state == PanelState.Float;
        public bool IsVisible => _state != PanelState.Closed;
        public Visibility DockedVisibility => (_state == PanelState.Docked || _state == PanelState.Maximized) ? Visibility.Visible : Visibility.Collapsed;

        // ── 浮动位置/大小 ──
        public double FloatLeft
        {
            get => _floatLeft;
            set => SetProperty(ref _floatLeft, value);
        }

        public double FloatTop
        {
            get => _floatTop;
            set => SetProperty(ref _floatTop, value);
        }

        public double FloatWidth
        {
            get => _floatWidth;
            set => SetProperty(ref _floatWidth, value);
        }

        public double FloatHeight
        {
            get => _floatHeight;
            set => SetProperty(ref _floatHeight, value);
        }

        // ── 面板内容 ViewModel（泛化为 object，由外部注入） ──
        private object? _content;
        public object? Content
        {
            get => _content;
            set => SetProperty(ref _content, value);
        }

        // ── 命令 ──
        public RelayCommand MinimizeCommand { get; }
        public RelayCommand RestoreCommand { get; }
        public RelayCommand MaximizeCommand { get; }
        public RelayCommand CloseCommand { get; }
        public RelayCommand FloatCommand { get; }
        public RelayCommand DockCommand { get; }
        public RelayCommand ToggleMaxRestoreCommand { get; }

        public DockPanelViewModel(string panelId, string title, string icon)
        {
            PanelId = panelId;
            Title = title;
            Icon = icon;

            MinimizeCommand = new RelayCommand(_ => Minimize());
            RestoreCommand = new RelayCommand(_ => Restore());
            MaximizeCommand = new RelayCommand(_ => Maximize());
            CloseCommand = new RelayCommand(_ => Close());
            FloatCommand = new RelayCommand(_ => Float());
            DockCommand = new RelayCommand(_ => Dock());
            ToggleMaxRestoreCommand = new RelayCommand(_ => ToggleMaxRestore());
        }

        /// <summary>最小化面板</summary>
        private void Minimize()
        {
            if (State != PanelState.Minimized)
            {
                _stateBeforeMaximize = State;
                State = PanelState.Minimized;
            }
        }

        /// <summary>还原面板到停靠状态</summary>
        private void Restore()
        {
            State = PanelState.Docked;
        }

        /// <summary>最大化面板（占据整个内容区）</summary>
        private void Maximize()
        {
            if (State != PanelState.Maximized)
            {
                _stateBeforeMaximize = State;
                State = PanelState.Maximized;
            }
        }

        /// <summary>关闭面板</summary>
        private void Close()
        {
            State = PanelState.Closed;
        }

        /// <summary>浮动面板（弹出独立窗口）</summary>
        private void Float()
        {
            State = PanelState.Float;
        }

        /// <summary>停靠面板（从浮动回到内容区）</summary>
        private void Dock()
        {
            State = PanelState.Docked;
        }

        /// <summary>切换最大化/还原</summary>
        private void ToggleMaxRestore()
        {
            if (State == PanelState.Maximized)
            {
                State = _stateBeforeMaximize == PanelState.Maximized ? PanelState.Docked : _stateBeforeMaximize;
            }
            else
            {
                _stateBeforeMaximize = State;
                State = PanelState.Maximized;
            }
        }
    }
}
