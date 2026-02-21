using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 简化的串口日志解析器（从 ProtocolTest 迁移的最小实现）
    /// 供回放服务使用：ParseLogFile 返回 SerialFrame 列表
    /// </summary>
    public class SerialLogParser
    {
        private readonly Regex _frameRegex = new Regex(@"(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}) - (TX|RX) (.+)");

        public List<SerialFrame> ParseLogFile(string filePath)
        {
            var frames = new List<SerialFrame>();

            foreach (var line in File.ReadLines(filePath))
            {
                var frame = ParseLine(line);
                if (frame != null)
                {
                    frames.Add(frame);
                }
            }

            return frames;
        }

        /// <summary>
        /// 解析单行日志（用于分段回放）
        /// </summary>
        public bool TryParseLine(string line, out SerialFrame? frame)
        {
            frame = ParseLine(line);
            return frame != null;
        }

        private SerialFrame? ParseLine(string line)
        {
            var match = _frameRegex.Match(line);
            if (!match.Success)
                return null;

            var timestamp = DateTime.Parse(match.Groups[1].Value);
            var direction = match.Groups[2].Value;
            var hexData = match.Groups[3].Value;

            var bytes = ParseHexData(hexData);
            if (bytes == null || bytes.Length < 4) return null;
            if (bytes[0] != 0x55 || bytes[1] != 0xAA) return null;

            var frame = new SerialFrame
            {
                Timestamp = timestamp,
                Direction = direction,
                RawData = bytes
            };

            if (!TryParseProtocolYamlFormat(frame)) return null;
            return frame;
        }

        private byte[]? ParseHexData(string hexData)
        {
            try
            {
                var parts = hexData.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var bytes = new List<byte>();
                foreach (var part in parts)
                {
                    if (byte.TryParse(part, System.Globalization.NumberStyles.HexNumber, null, out byte b))
                        bytes.Add(b);
                    else
                        return null;
                }
                return bytes.ToArray();
            }
            catch { return null; }
        }

        private bool TryParseProtocolYamlFormat(SerialFrame frame)
        {
            var data = frame.RawData;
            if (data.Length < 8) return false;

            frame.Length = (ushort)((data[3] << 8) | data[2]);

            byte lengthL = data[2];
            byte lengthH = data[3];
            byte complementL = data[4];
            byte complementH = data[5];

            if (complementL != (byte)~lengthL || complementH != (byte)~lengthH)
                return false;

            var dataStart = 2 + 2 + 2;
            var crcStart = dataStart + frame.Length;
            var expectedTotalLength = crcStart + 2;
            if (data.Length != expectedTotalLength) return false;

            frame.Data = new byte[frame.Length];
            Array.Copy(data, dataStart, frame.Data, 0, frame.Length);
            frame.Crc = (ushort)((data[crcStart + 1] << 8) | data[crcStart]);
            if (frame.Data.Length > 0) frame.Cmd = frame.Data[0];

            frame.FrameType = 0;
            frame.FrameId = 0;
            return true;
        }
    }

    public class SerialFrame
    {
        public DateTime Timestamp { get; set; }
        public string Direction { get; set; } = string.Empty;
        public byte[] RawData { get; set; } = Array.Empty<byte>();
        public byte FrameType { get; set; }
        public byte FrameId { get; set; }
        public ushort Length { get; set; }
        public byte[] Data { get; set; } = Array.Empty<byte>();
        public byte Cmd { get; set; }
        public ushort Crc { get; set; }

        public override string ToString()
        {
            return $"{Timestamp:yyyy-MM-dd HH:mm:ss.fff} - {Direction} - Cmd:0x{Cmd:X2} Len:{Length} Data:{BitConverter.ToString(Data).Replace("-"," ")}";
        }
    }
}
