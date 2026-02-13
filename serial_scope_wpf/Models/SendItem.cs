using System.ComponentModel;
using serial_scope_wpf.ViewModels.Base;

namespace serial_scope_wpf.Models
{
    /// <summary>
    /// 发送项数据模型
    /// </summary>
    public class SendItem : ObservableObject
    {
        private int _index;
        private SendStatus _status = SendStatus.Pending;
        private string _data = string.Empty;
        private SendType _type = SendType.HEX;
        private int _length;
        private int _count = 1;
        private int _interval = 0;
        private bool _isSelected;

        /// <summary>序号</summary>
        public int Index
        {
            get => _index;
            set => SetProperty(ref _index, value);
        }

        /// <summary>发送状态</summary>
        public SendStatus Status
        {
            get => _status;
            set
            {
                if (SetProperty(ref _status, value))
                {
                    OnPropertyChanged(nameof(StatusText));
                }
            }
        }

        /// <summary>数据内容</summary>
        public string Data
        {
            get => _data;
            set => SetProperty(ref _data, value);
        }

        /// <summary>数据类型</summary>
        public SendType Type
        {
            get => _type;
            set => SetProperty(ref _type, value);
        }

        /// <summary>数据长度</summary>
        public int Length
        {
            get => _length;
            set => SetProperty(ref _length, value);
        }

        /// <summary>发送次数</summary>
        public int Count
        {
            get => _count;
            set => SetProperty(ref _count, value);
        }

        /// <summary>发送间隔(ms)</summary>
        public int Interval
        {
            get => _interval;
            set => SetProperty(ref _interval, value);
        }

        /// <summary>是否选中</summary>
        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        /// <summary>获取类型显示文本</summary>
        public string TypeText => Type == SendType.ASCII ? "ASCII" : "HEX";

        /// <summary>获取状态显示文本</summary>
        public string StatusText
        {
            get
            {
                return Status switch
                {
                    SendStatus.Pending => "待发送",
                    SendStatus.Sending => "发送中",
                    SendStatus.Success => "成功",
                    SendStatus.Failed => "失败",
                    _ => "未知"
                };
            }
        }
    }

    /// <summary>
    /// 发送状态枚举
    /// </summary>
    public enum SendStatus
    {
        Pending,
        Sending,
        Success,
        Failed
    }

    /// <summary>
    /// 发送类型枚举
    /// </summary>
    public enum SendType
    {
        ASCII,
        HEX
    }
}