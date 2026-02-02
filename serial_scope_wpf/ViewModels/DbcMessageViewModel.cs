using serial_scope_wpf.Models;

namespace serial_scope_wpf.ViewModels
{
    public sealed class DbcMessageViewModel
    {
        private readonly DbcMessage _model;

        public DbcMessageViewModel(DbcMessage model)
        {
            _model = model;
        }

        public string Name => _model.Name;
        public string IdHex => _model.IdHex;
        public string Dlc => _model.Dlc;
        public string Comment => _model.Comment;
    }
}
