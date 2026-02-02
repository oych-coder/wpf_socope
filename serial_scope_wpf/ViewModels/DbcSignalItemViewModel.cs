using serial_scope_wpf.Models;

namespace serial_scope_wpf.ViewModels
{
    public sealed class DbcSignalItemViewModel
    {
        private readonly DbcSignalItem _model;

        public DbcSignalItemViewModel(DbcSignalItem model)
        {
            _model = model;
        }

        public string Name
        {
            get => _model.Name;
            set => _model.Name = value;
        }

        public string RawHex
        {
            get => _model.RawHex;
            set => _model.RawHex = value;
        }

        public string ActualValue
        {
            get => _model.ActualValue;
            set => _model.ActualValue = value;
        }

        public string ValueDesc
        {
            get => _model.ValueDesc;
            set => _model.ValueDesc = value;
        }

        public string Unit
        {
            get => _model.Unit;
            set => _model.Unit = value;
        }

        public string Scale
        {
            get => _model.Scale;
            set => _model.Scale = value;
        }

        public string Offset
        {
            get => _model.Offset;
            set => _model.Offset = value;
        }

        public string StartBit
        {
            get => _model.StartBit;
            set => _model.StartBit = value;
        }
    }
}
