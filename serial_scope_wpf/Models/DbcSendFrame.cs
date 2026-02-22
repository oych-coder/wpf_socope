namespace serial_scope_wpf.Models
{
    public sealed class DbcSendFrame
    {
        public bool IsSelected { get; set; }
        public string MessageName { get; set; } = string.Empty;
        public string IdHex { get; set; } = string.Empty;
        public string PeriodMs { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string SentCount { get; set; } = string.Empty;
        public string Dlc { get; set; } = string.Empty;

        // 动态字节数组，根据DLC动态调整
        private string[] _bytes = new string[64];

        // 初始化，默认所有字节为 "00"
        public DbcSendFrame()
        {
            for (int i = 0; i < _bytes.Length; i++)
            {
                _bytes[i] = "00";
            }
        }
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

        public string B9 { get => Bytes.Length > 8 ? Bytes[8] : ""; set { if (Bytes.Length > 8) Bytes[8] = value; } }
        public string B10 { get => Bytes.Length > 9 ? Bytes[9] : ""; set { if (Bytes.Length > 9) Bytes[9] = value; } }
        public string B11 { get => Bytes.Length > 10 ? Bytes[10] : ""; set { if (Bytes.Length > 10) Bytes[10] = value; } }
        public string B12 { get => Bytes.Length > 11 ? Bytes[11] : ""; set { if (Bytes.Length > 11) Bytes[11] = value; } }
        public string B13 { get => Bytes.Length > 12 ? Bytes[12] : ""; set { if (Bytes.Length > 12) Bytes[12] = value; } }
        public string B14 { get => Bytes.Length > 13 ? Bytes[13] : ""; set { if (Bytes.Length > 13) Bytes[13] = value; } }
        public string B15 { get => Bytes.Length > 14 ? Bytes[14] : ""; set { if (Bytes.Length > 14) Bytes[14] = value; } }
        public string B16 { get => Bytes.Length > 15 ? Bytes[15] : ""; set { if (Bytes.Length > 15) Bytes[15] = value; } }
        public string B17 { get => Bytes.Length > 16 ? Bytes[16] : ""; set { if (Bytes.Length > 16) Bytes[16] = value; } }
        public string B18 { get => Bytes.Length > 17 ? Bytes[17] : ""; set { if (Bytes.Length > 17) Bytes[17] = value; } }
        public string B19 { get => Bytes.Length > 18 ? Bytes[18] : ""; set { if (Bytes.Length > 18) Bytes[18] = value; } }
        public string B20 { get => Bytes.Length > 19 ? Bytes[19] : ""; set { if (Bytes.Length > 19) Bytes[19] = value; } }
        public string B21 { get => Bytes.Length > 20 ? Bytes[20] : ""; set { if (Bytes.Length > 20) Bytes[20] = value; } }
        public string B22 { get => Bytes.Length > 21 ? Bytes[21] : ""; set { if (Bytes.Length > 21) Bytes[21] = value; } }
        public string B23 { get => Bytes.Length > 22 ? Bytes[22] : ""; set { if (Bytes.Length > 22) Bytes[22] = value; } }
        public string B24 { get => Bytes.Length > 23 ? Bytes[23] : ""; set { if (Bytes.Length > 23) Bytes[23] = value; } }
        public string B25 { get => Bytes.Length > 24 ? Bytes[24] : ""; set { if (Bytes.Length > 24) Bytes[24] = value; } }
        public string B26 { get => Bytes.Length > 25 ? Bytes[25] : ""; set { if (Bytes.Length > 25) Bytes[25] = value; } }
        public string B27 { get => Bytes.Length > 26 ? Bytes[26] : ""; set { if (Bytes.Length > 26) Bytes[26] = value; } }
        public string B28 { get => Bytes.Length > 27 ? Bytes[27] : ""; set { if (Bytes.Length > 27) Bytes[27] = value; } }
        public string B29 { get => Bytes.Length > 28 ? Bytes[28] : ""; set { if (Bytes.Length > 28) Bytes[28] = value; } }
        public string B30 { get => Bytes.Length > 29 ? Bytes[29] : ""; set { if (Bytes.Length > 29) Bytes[29] = value; } }
        public string B31 { get => Bytes.Length > 30 ? Bytes[30] : ""; set { if (Bytes.Length > 30) Bytes[30] = value; } }
        public string B32 { get => Bytes.Length > 31 ? Bytes[31] : ""; set { if (Bytes.Length > 31) Bytes[31] = value; } }
        public string B33 { get => Bytes.Length > 32 ? Bytes[32] : ""; set { if (Bytes.Length > 32) Bytes[32] = value; } }
        public string B34 { get => Bytes.Length > 33 ? Bytes[33] : ""; set { if (Bytes.Length > 33) Bytes[33] = value; } }
        public string B35 { get => Bytes.Length > 34 ? Bytes[34] : ""; set { if (Bytes.Length > 34) Bytes[34] = value; } }
        public string B36 { get => Bytes.Length > 35 ? Bytes[35] : ""; set { if (Bytes.Length > 35) Bytes[35] = value; } }
        public string B37 { get => Bytes.Length > 36 ? Bytes[36] : ""; set { if (Bytes.Length > 36) Bytes[36] = value; } }
        public string B38 { get => Bytes.Length > 37 ? Bytes[37] : ""; set { if (Bytes.Length > 37) Bytes[37] = value; } }
        public string B39 { get => Bytes.Length > 38 ? Bytes[38] : ""; set { if (Bytes.Length > 38) Bytes[38] = value; } }
        public string B40 { get => Bytes.Length > 39 ? Bytes[39] : ""; set { if (Bytes.Length > 39) Bytes[39] = value; } }
        public string B41 { get => Bytes.Length > 40 ? Bytes[40] : ""; set { if (Bytes.Length > 40) Bytes[40] = value; } }
        public string B42 { get => Bytes.Length > 41 ? Bytes[41] : ""; set { if (Bytes.Length > 41) Bytes[41] = value; } }
        public string B43 { get => Bytes.Length > 42 ? Bytes[42] : ""; set { if (Bytes.Length > 42) Bytes[42] = value; } }
        public string B44 { get => Bytes.Length > 43 ? Bytes[43] : ""; set { if (Bytes.Length > 43) Bytes[43] = value; } }
        public string B45 { get => Bytes.Length > 44 ? Bytes[44] : ""; set { if (Bytes.Length > 44) Bytes[44] = value; } }
        public string B46 { get => Bytes.Length > 45 ? Bytes[45] : ""; set { if (Bytes.Length > 45) Bytes[45] = value; } }
        public string B47 { get => Bytes.Length > 46 ? Bytes[46] : ""; set { if (Bytes.Length > 46) Bytes[46] = value; } }
        public string B48 { get => Bytes.Length > 47 ? Bytes[47] : ""; set { if (Bytes.Length > 47) Bytes[47] = value; } }
        public string B49 { get => Bytes.Length > 48 ? Bytes[48] : ""; set { if (Bytes.Length > 48) Bytes[48] = value; } }
        public string B50 { get => Bytes.Length > 49 ? Bytes[49] : ""; set { if (Bytes.Length > 49) Bytes[49] = value; } }
        public string B51 { get => Bytes.Length > 50 ? Bytes[50] : ""; set { if (Bytes.Length > 50) Bytes[50] = value; } }
        public string B52 { get => Bytes.Length > 51 ? Bytes[51] : ""; set { if (Bytes.Length > 51) Bytes[51] = value; } }
        public string B53 { get => Bytes.Length > 52 ? Bytes[52] : ""; set { if (Bytes.Length > 52) Bytes[52] = value; } }
        public string B54 { get => Bytes.Length > 53 ? Bytes[53] : ""; set { if (Bytes.Length > 53) Bytes[53] = value; } }
        public string B55 { get => Bytes.Length > 54 ? Bytes[54] : ""; set { if (Bytes.Length > 54) Bytes[54] = value; } }
        public string B56 { get => Bytes.Length > 55 ? Bytes[55] : ""; set { if (Bytes.Length > 55) Bytes[55] = value; } }
        public string B57 { get => Bytes.Length > 56 ? Bytes[56] : ""; set { if (Bytes.Length > 56) Bytes[56] = value; } }
        public string B58 { get => Bytes.Length > 57 ? Bytes[57] : ""; set { if (Bytes.Length > 57) Bytes[57] = value; } }
        public string B59 { get => Bytes.Length > 58 ? Bytes[58] : ""; set { if (Bytes.Length > 58) Bytes[58] = value; } }
        public string B60 { get => Bytes.Length > 59 ? Bytes[59] : ""; set { if (Bytes.Length > 59) Bytes[59] = value; } }
        public string B61 { get => Bytes.Length > 60 ? Bytes[60] : ""; set { if (Bytes.Length > 60) Bytes[60] = value; } }
        public string B62 { get => Bytes.Length > 61 ? Bytes[61] : ""; set { if (Bytes.Length > 61) Bytes[61] = value; } }
        public string B63 { get => Bytes.Length > 62 ? Bytes[62] : ""; set { if (Bytes.Length > 62) Bytes[62] = value; } }
        public string B64 { get => Bytes.Length > 63 ? Bytes[63] : ""; set { if (Bytes.Length > 63) Bytes[63] = value; } }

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
                    // 如果源数据为空则初始化为 "00"
                    newBytes[i] = string.IsNullOrEmpty(Bytes[i]) ? "00" : Bytes[i];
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
