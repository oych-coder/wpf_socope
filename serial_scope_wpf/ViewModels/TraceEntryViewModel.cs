using serial_scope_wpf.Models;

namespace serial_scope_wpf.ViewModels
{
    public sealed class TraceEntryViewModel
    {
        private readonly TraceEntry _model;

        public TraceEntryViewModel(TraceEntry model)
        {
            _model = model;
        }

        public int Index => _model.Index;
        public string TimeStamp => _model.TimeStamp;
        public string Channel => _model.Channel;
        public string FrameId => _model.FrameId;
        public string Direction => _model.Direction;
        public string Length => _model.Length;
        public string Data => _model.Data;
    }
}
