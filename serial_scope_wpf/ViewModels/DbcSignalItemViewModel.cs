using serial_scope_wpf.Models;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// DBC 发送信号项 ViewModel
    /// 支持两种值输入模式（CheckBox 切换）：
    /// - 手动输入：用户直接输入数值
    /// - 下拉选择：从接收端已解码信号列表中选择，实时读取当前值
    /// </summary>
    public sealed class DbcSignalItemViewModel : INotifyPropertyChanged
    {
        private readonly DbcSignalItem _model;
        private ISignalValueProvider? _signalValueProvider;

        /// <summary>是否使用下拉选择模式（true=下拉选择，false=手动输入）</summary>
        private bool _useDropdown;
        public bool UseDropdown
        {
            get => _useDropdown;
            set
            {
                if (_useDropdown != value)
                {
                    _useDropdown = value;
                    OnPropertyChanged(nameof(UseDropdown));

                    // 切换到下拉模式时，刷新信号列表并应用记忆的选择
                    if (_useDropdown)
                    {
                        RefreshDropdownOptions();
                        if (!string.IsNullOrEmpty(_selectedSignalSource))
                        {
                            ApplySignalSourceValue();
                        }
                    }
                }
            }
        }

        /// <summary>下拉选项列表（接收端信号名称列表）</summary>
        public ObservableCollection<string> DropdownOptions { get; } = new();

        /// <summary>
        /// 下拉选中的信号源名称（记忆功能：切换帧后再切回来仍保留上次选择）
        /// </summary>
        private string _selectedSignalSource = string.Empty;
        public string SelectedSignalSource
        {
            get => _selectedSignalSource;
            set
            {
                // 忽略 ComboBox 因列表刷新导致的 null 回写，保留记忆
                if (string.IsNullOrEmpty(value) && !string.IsNullOrEmpty(_selectedSignalSource))
                    return;

                if (_selectedSignalSource != value)
                {
                    _selectedSignalSource = value ?? string.Empty;
                    OnPropertyChanged(nameof(SelectedSignalSource));

                    // 选择新信号源后，立即读取其当前值并填入 ActualValue
                    if (_useDropdown && !string.IsNullOrEmpty(_selectedSignalSource))
                    {
                        ApplySignalSourceValue();
                    }
                }
            }
        }

        public DbcSignalItemViewModel(DbcSignalItem model)
        {
            _model = model;
        }

        /// <summary>
        /// 设置信号值提供者（用于下拉选择模式读取接收端信号值）
        /// </summary>
        public void SetSignalValueProvider(ISignalValueProvider? provider)
        {
            _signalValueProvider = provider;
        }

        /// <summary>
        /// 刷新下拉选项列表（仅 0x16/0xA7 信号，增量更新，不破坏已选中项）
        /// </summary>
        public void RefreshDropdownOptions()
        {
            if (_signalValueProvider == null) return;

            var latest = _signalValueProvider.GetDropdownSignalNames();
            var latestSet = new HashSet<string>(latest);
            var currentSet = new HashSet<string>(DropdownOptions);

            // 删除已不存在的信号（但保留当前选中的，防止闪烁）
            for (int i = DropdownOptions.Count - 1; i >= 0; i--)
            {
                if (!latestSet.Contains(DropdownOptions[i]) && DropdownOptions[i] != _selectedSignalSource)
                {
                    DropdownOptions.RemoveAt(i);
                }
            }

            // 添加新出现的信号
            foreach (var name in latest)
            {
                if (!currentSet.Contains(name))
                {
                    DropdownOptions.Add(name);
                }
            }
        }

        /// <summary>
        /// 从选中的信号源读取当前值并应用到 ActualValue（实时更新调用）
        /// </summary>
        public void ApplySignalSourceValue()
        {
            if (_signalValueProvider == null || string.IsNullOrEmpty(_selectedSignalSource))
                return;

            var val = _signalValueProvider.GetSignalValue(_selectedSignalSource);
            // 调试日志：记录handle信号的同步过程
            if (_selectedSignalSource.Contains("blm_handle"))
            {
                Helpers.DebugLog.WriteLine($"[ApplySignalSource] signal={Name}, source={_selectedSignalSource}, providerVal={val ?? "NULL"}, currentActual={_model.ActualValue}, changed={val != null && _model.ActualValue != val}");
            }
            if (val != null && _model.ActualValue != val)
            {
                _model.ActualValue = val;
                OnPropertyChanged(nameof(ActualValue));
                // 触发值变化事件（同步原始值和帧字节）
                ActualValueChanged?.Invoke(this, val);
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        // 自定义事件，当RawHex改变时触发
        public event EventHandler<string>? RawHexChanged;

        // 自定义事件，当ActualValue改变时触发
        public event EventHandler<string>? ActualValueChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public string Name
        {
            get => _model.Name;
            set => _model.Name = value;
        }

        public string RawHex
        {
            get => _model.RawHex;
            set
            {
                if (_model.RawHex != value)
                {
                    _model.RawHex = value;
                    OnPropertyChanged(nameof(RawHex));
                    RawHexChanged?.Invoke(this, value);
                }
            }
        }

        public string ActualValue
        {
            get => _model.ActualValue;
            set
            {
                if (_model.ActualValue != value)
                {
                    _model.ActualValue = value ?? "0";
                    OnPropertyChanged(nameof(ActualValue));
                    ActualValueChanged?.Invoke(this, _model.ActualValue);
                }
            }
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
