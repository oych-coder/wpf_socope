using serial_scope_wpf.Models;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// 发送历史记录 ViewModel
    /// </summary>
    public sealed class RawSendHistoryViewModel
    {
        private readonly RawSendHistory _model;

        public RawSendHistoryViewModel(RawSendHistory model)
        {
            _model = model;
        }

        public int Index => _model.Index;
        public string TimeStamp => _model.TimeStamp;
        public string Content => _model.Content;
        public int Length => _model.Length;
    }
}
