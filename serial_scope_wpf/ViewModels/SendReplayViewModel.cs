using serial_scope_wpf.ViewModels.Base;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// 发送/回放页面 ViewModel
    /// 整合 DBC发送、普通发送、回放三个功能，通过Tab切换选择
    /// </summary>
    public sealed class SendReplayViewModel : ObservableObject
    {
        private int _selectedTabIndex;
        private bool _isSendEnabled = true;
        private bool _isReplayEnabled = false;

        // ── 子 ViewModel ──
        public DbcSendViewModel DbcSendViewModel { get; }
        public RawSendViewModel RawSendViewModel { get; }
        public ReplayViewModel ReplayViewModel { get; }

        /// <summary>当前选中的Tab索引 (0=DBC发送, 1=普通发送, 2=回放)</summary>
        public int SelectedTabIndex
        {
            get => _selectedTabIndex;
            set => SetProperty(ref _selectedTabIndex, value);
        }

        /// <summary>
        /// 发送功能是否可用（日志回放/双串口模式下为 false，隐藏 DBC发送和普通发送 Tab）
        /// </summary>
        public bool IsSendEnabled
        {
            get => _isSendEnabled;
            set => SetProperty(ref _isSendEnabled, value);
        }

        /// <summary>
        /// 回放功能是否可用（单串口模式下为 false，隐藏回放 Tab）
        /// </summary>
        public bool IsReplayEnabled
        {
            get => _isReplayEnabled;
            set => SetProperty(ref _isReplayEnabled, value);
        }

        public SendReplayViewModel(
            DbcSendViewModel dbcSendViewModel,
            RawSendViewModel rawSendViewModel,
            ReplayViewModel replayViewModel)
        {
            DbcSendViewModel = dbcSendViewModel ?? throw new ArgumentNullException(nameof(dbcSendViewModel));
            RawSendViewModel = rawSendViewModel ?? throw new ArgumentNullException(nameof(rawSendViewModel));
            ReplayViewModel = replayViewModel ?? throw new ArgumentNullException(nameof(replayViewModel));

            // 默认选择DBC发送Tab
            SelectedTabIndex = 0;
        }

        /// <summary>切换到DBC发送Tab</summary>
        public void SwitchToDbcSend() => SelectedTabIndex = 0;

        /// <summary>切换到普通发送Tab</summary>
        public void SwitchToRawSend() => SelectedTabIndex = 1;

        /// <summary>切换到回放Tab</summary>
        public void SwitchToReplay() => SelectedTabIndex = 2;

        /// <summary>
        /// 停止所有发送（DBC循环发送 + 普通发送），供模式切换时调用
        /// </summary>
        public void StopAllSending()
        {
            DbcSendViewModel.StopAllSending();
            RawSendViewModel.StopAllSending();
        }

        /// <summary>重新加载DBC消息</summary>
        public void ReloadDbcMessages()
        {
            DbcSendViewModel.ReloadDbcMessages();
        }
    }
}