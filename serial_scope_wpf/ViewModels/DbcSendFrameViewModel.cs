using serial_scope_wpf.Models;

namespace serial_scope_wpf.ViewModels
{
    public sealed class DbcSendFrameViewModel
    {
        private readonly DbcSendFrame _model;

        public DbcSendFrameViewModel(DbcSendFrame model)
        {
            _model = model;
        }

        public bool IsSelected
        {
            get => _model.IsSelected;
            set => _model.IsSelected = value;
        }

        public string MessageName
        {
            get => _model.MessageName;
            set => _model.MessageName = value;
        }

        public string IdHex
        {
            get => _model.IdHex;
            set => _model.IdHex = value;
        }

        public string CanType
        {
            get => _model.CanType;
            set => _model.CanType = value;
        }

        public string SendCount
        {
            get => _model.SendCount;
            set => _model.SendCount = value;
        }

        public string PeriodMs
        {
            get => _model.PeriodMs;
            set => _model.PeriodMs = value;
        }

        public string Status
        {
            get => _model.Status;
            set => _model.Status = value;
        }

        public string SentCount
        {
            get => _model.SentCount;
            set => _model.SentCount = value;
        }

        public string Dlc
        {
            get => _model.Dlc;
            set => _model.Dlc = value;
        }

        public string B1
        {
            get => _model.B1;
            set => _model.B1 = value;
        }

        public string B2
        {
            get => _model.B2;
            set => _model.B2 = value;
        }

        public string B3
        {
            get => _model.B3;
            set => _model.B3 = value;
        }

        public string B4
        {
            get => _model.B4;
            set => _model.B4 = value;
        }

        public string B5
        {
            get => _model.B5;
            set => _model.B5 = value;
        }

        public string B6
        {
            get => _model.B6;
            set => _model.B6 = value;
        }

        public string B7
        {
            get => _model.B7;
            set => _model.B7 = value;
        }

        public string B8
        {
            get => _model.B8;
            set => _model.B8 = value;
        }
    }
}
