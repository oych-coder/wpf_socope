using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ProtocolTest
{
    /// <summary>
    /// 串口Log文件解析器
    /// </summary>
    public class SerialLogParser
    {
        // 帧格式定义
        private const string FRAME_HEADER = "55 AA";
        private readonly Regex _frameRegex = new Regex(@"(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}) - (TX|RX) (.+)");

        /// <summary>
        /// 解析Log文件
        /// </summary>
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
        /// 解析单行Log
        /// </summary>
        private SerialFrame? ParseLine(string line)
        {
            var match = _frameRegex.Match(line);
            if (!match.Success)
                return null;

            var timestamp = DateTime.Parse(match.Groups[1].Value);
            var direction = match.Groups[2].Value;
            var hexData = match.Groups[3].Value;

            // 解析十六进制数据
            var bytes = ParseHexData(hexData);
            if (bytes == null || bytes.Length < 4) // 至少需要帧头
                return null;

            // 验证帧头
            if (bytes[0] != 0x55 || bytes[1] != 0xAA)
                return null;

            var frame = new SerialFrame
            {
                Timestamp = timestamp,
                Direction = direction,
                RawData = bytes
            };

            // 尝试解析帧结构
            if (TryParseFrameStructure(frame))
            {
                return frame;
            }

            return null;
        }

        /// <summary>
        /// 解析十六进制字符串为字节数组
        /// </summary>
        private byte[]? ParseHexData(string hexData)
        {
            try
            {
                var parts = hexData.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var bytes = new List<byte>();

                foreach (var part in parts)
                {
                    if (byte.TryParse(part, System.Globalization.NumberStyles.HexNumber, null, out byte b))
                    {
                        bytes.Add(b);
                    }
                    else
                    {
                        return null; // 无效的十六进制数据
                    }
                }

                return bytes.ToArray();
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 尝试解析帧结构
        /// </summary>
        private bool TryParseFrameStructure(SerialFrame frame)
        {
            // 根据protocol.yaml的格式：header(2) + length(2) + ~length(2) + data + crc(2)
            return TryParseProtocolYamlFormat(frame);
        }

        /// <summary>
        /// 根据protocol.yaml解析帧格式
        /// 格式：header(2) + length(2) + ~length(2) + data + crc(2)
        /// </summary>
        private bool TryParseProtocolYamlFormat(SerialFrame frame)
        {
            var data = frame.RawData;
            if (data.Length < 8) return false;

            // 解析长度字段 (小端字节序)
            frame.Length = (ushort)((data[3] << 8) | data[2]);

            // 验证长度反码校验
            byte lengthL = data[2];
            byte lengthH = data[3];
            byte complementL = data[4];
            byte complementH = data[5];

            if (complementL != (byte)~lengthL || complementH != (byte)~lengthH)
                return false; // 反码校验失败

            // 计算各部分位置
            var headerSize = 2;
            var lengthFieldSize = 2;
            var complementSize = 2;
            var crcSize = 2;

            var dataStart = headerSize + lengthFieldSize + complementSize;
            var crcStart = dataStart + frame.Length;
            var expectedTotalLength = crcStart + crcSize;

            if (data.Length != expectedTotalLength)
                return false;

            // 提取数据内容
            frame.Data = new byte[frame.Length];
            Array.Copy(data, dataStart, frame.Data, 0, frame.Length);

            // 提取CRC (小端字节序)
            frame.Crc = (ushort)((data[crcStart + 1] << 8) | data[crcStart]);

            // 提取CMD (第一个数据字节)
            if (frame.Data.Length > 0)
            {
                frame.Cmd = frame.Data[0];
            }

            // 帧类型和ID设为0（在这个协议中没有明确定义）
            frame.FrameType = 0;
            frame.FrameId = 0;

            return true;
        }
    }

    /// <summary>
    /// 串口帧数据结构
    /// </summary>
    public class SerialFrame
    {
        public DateTime Timestamp { get; set; }
        public string Direction { get; set; } = string.Empty; // "TX" or "RX"
        public byte[] RawData { get; set; } = Array.Empty<byte>();
        public byte FrameType { get; set; }
        public byte FrameId { get; set; }
        public ushort Length { get; set; }
        public byte[] Data { get; set; } = Array.Empty<byte>();
        public byte Cmd { get; set; }
        public ushort Crc { get; set; }

        public override string ToString()
        {
            return $"{Timestamp:yyyy-MM-dd HH:mm:ss.fff} - {Direction} - Type:0x{FrameType:X2} Id:0x{FrameId:X2} Len:{Length} Cmd:0x{Cmd:X2} Data:{BitConverter.ToString(Data).Replace("-", " ")} CRC:0x{Crc:X4}";
        }
    }
}