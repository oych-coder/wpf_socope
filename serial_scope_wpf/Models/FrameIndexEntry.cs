namespace serial_scope_wpf.Models
{
    /// <summary>
    /// 帧索引项（内存常驻，轻量）
    /// 每项约 24 字节，100 万帧仅占 ~24MB。
    /// 支持二分查找时间 + 快速过滤帧ID。
    /// </summary>
    public struct FrameIndexEntry
    {
        /// <summary>帧在日志文件中的字节偏移（供 MMF 随机定位）</summary>
        public long FileOffset;

        /// <summary>相对时间（秒），用于二分查找时间轴跳转</summary>
        public double TimeSeconds;

        /// <summary>帧ID哈希（低16位），用于快速预过滤，避免字符串比较</summary>
        public ushort FrameIdHash;

        /// <summary>方向标志：0 = RX，1 = TX</summary>
        public byte Direction;

        /// <summary>记录的字节长度（含头尾），用于读取时确定范围</summary>
        public byte RecordLength;

        /// <summary>计算帧ID字符串的快速哈希（不区分大小写，去 0x 前缀）</summary>
        public static ushort HashFrameId(string frameId)
        {
            if (string.IsNullOrEmpty(frameId)) return 0;
            var span = frameId.AsSpan().Trim();
            // 去掉 0x / 0X 前缀
            if (span.Length > 2 && span[0] == '0' && (span[1] == 'x' || span[1] == 'X'))
                span = span.Slice(2);
            uint h = 2166136261u;
            foreach (char c in span)
            {
                h ^= (byte)char.ToLowerInvariant(c);
                h *= 16777619u;
            }
            return (ushort)(h & 0xFFFF);
        }
    }
}
