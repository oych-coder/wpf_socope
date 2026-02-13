namespace serial_scope_wpf.Models
{
    public sealed class DbcSendFrame
    {
        public bool IsSelected { get; set; }
        public string MessageName { get; set; } = string.Empty;
        public string IdHex { get; set; } = string.Empty;
        public string CanType { get; set; } = string.Empty;
        public string SendCount { get; set; } = string.Empty;
        public string PeriodMs { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string SentCount { get; set; } = string.Empty;
        public string Dlc { get; set; } = string.Empty;

        // 动态字节数组，根据DLC动态调整
        private string[] _bytes = new string[64];
        public string[] Bytes
        {
            get => _bytes;
            set => _bytes = value;
        }

        // 为兼容性保留的属性
        public string B1 { get => Bytes.Length > 0 ? Bytes[0] : ""; set { if (Bytes.Length > 0) Bytes[0] = value; } }
        public string B2 { get => Bytes.Length > 1 ? Bytes[1] : ""; set { if (Bytes.Length > 1) Bytes[1] = value; } }
        public string B3 { get => Bytes.Length > 2 ? Bytes[2] : ""; set { if (Bytes.Length > 2) Bytes[2] = value; } }
        public string B4 { get => Bytes.Length > 3 ? Bytes[3] : ""; set { if (Bytes.Length > 3) Bytes[3] = value; } }
        public string B5 { get => Bytes.Length > 4 ? Bytes[4] : ""; set { if (Bytes.Length > 4) Bytes[4] = value; } }
        public string B6 { get => Bytes.Length > 5 ? Bytes[5] : ""; set { if (Bytes.Length > 5) Bytes[5] = value; } }
        public string B7 { get => Bytes.Length > 6 ? Bytes[6] : ""; set { if (Bytes.Length > 6) Bytes[6] = value; } }
        public string B8 { get => Bytes.Length > 7 ? Bytes[7] : ""; set { if (Bytes.Length > 7) Bytes[7] = value; } }

        /// <summary>
        /// 根据DLC设置字节数组长度
        /// </summary>
        public void SetDlcLength(int dlc)
        {
            if (dlc > 0 && dlc <= 64)
            {
                var newBytes = new string[dlc];
                // 复制现有数据
                for (int i = 0; i < Math.Min(dlc, Bytes.Length); i++)
                {
                    newBytes[i] = Bytes[i];
                }
                // 初始化新字节为"00"
                for (int i = Math.Min(dlc, Bytes.Length); i < dlc; i++)
                {
                    newBytes[i] = "00";
                }
                Bytes = newBytes;
            }
        }
    }
}
