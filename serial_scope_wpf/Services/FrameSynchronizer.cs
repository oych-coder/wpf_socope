using System;
using System.Collections.Generic;
using System.Linq;
using serial_scope_wpf.Models;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 帧同步器 - 处理串口帧的边界检测和解析
    /// </summary>
    public class FrameSynchronizer
    {
        private readonly YamlFrameProtocol _protocol;
        private readonly List<byte> _buffer = new();
        private DateTime _lastFrameTime = DateTime.MinValue;

        public FrameSynchronizer(YamlFrameProtocol protocol)
        {
            _protocol = protocol ?? throw new ArgumentNullException(nameof(protocol));
        }

        /// <summary>
        /// 处理接收到的字节数据，返回解析出的完整帧
        /// </summary>
        public IEnumerable<byte[]> ProcessData(byte[] data)
        {
            var frames = new List<byte[]>();

            lock (_buffer)
            {
                // 添加新数据到缓冲区
                _buffer.AddRange(data);

                // 处理转义字符（如果有）
                if (_protocol.Format.EscapeChar.HasValue)
                {
                    UnescapeBuffer();
                }

                // 查找和提取完整帧
                while (TryExtractFrame(out var frame))
                {
                    if (frame != null && frame.Length > 0)
                    {
                        frames.Add(frame);
                    }
                }

                // 清理超时的旧数据
                CleanupTimeoutData();
            }

            return frames;
        }

        /// <summary>
        /// 尝试从缓冲区提取一个完整帧
        /// </summary>
        private bool TryExtractFrame(out byte[]? frame)
        {
            frame = null;

            if (_buffer.Count < GetMinFrameLength())
                return false;

            // 查找帧头
            var headerIndex = FindHeader();
            if (headerIndex < 0)
                return false;

            // 移除帧头前的无效数据
            if (headerIndex > 0)
            {
                _buffer.RemoveRange(0, headerIndex);
                headerIndex = 0;
            }

            // 计算帧长度
            var frameLength = CalculateFrameLength();
            if (frameLength <= 0 || headerIndex + frameLength > _buffer.Count)
                return false;

            // 提取帧数据
            frame = _buffer.GetRange(headerIndex, frameLength).ToArray();

            // 验证帧格式
            if (!ValidateFrame(frame))
            {
                // 帧格式无效，移除帧头，继续查找
                _buffer.RemoveAt(0);
                return false;
            }

            // 移除已处理的帧数据
            _buffer.RemoveRange(0, frameLength);

            // 更新最后帧时间
            _lastFrameTime = DateTime.Now;

            return true;
        }

        /// <summary>
        /// 查找帧头位置
        /// </summary>
        private int FindHeader()
        {
            if (_protocol.Format.Header == null || _protocol.Format.Header.Count == 0)
                return 0; // 无帧头，从头开始

            var header = _protocol.Format.Header.Select(h => (byte)h).ToArray();

            for (int i = 0; i <= _buffer.Count - header.Length; i++)
            {
                bool found = true;
                for (int j = 0; j < header.Length; j++)
                {
                    if (_buffer[i + j] != header[j])
                    {
                        found = false;
                        break;
                    }
                }
                if (found)
                    return i;
            }

            return -1;
        }

        /// <summary>
        /// 计算帧长度
        /// </summary>
        private int CalculateFrameLength()
        {
            var headerSize = _protocol.Format.Header?.Count ?? 0;
            var footerSize = _protocol.Format.Footer?.Count ?? 0;

            // 如果有长度字段
            if (_protocol.Format.LengthFieldOffset.HasValue && _protocol.Format.LengthFieldSize.HasValue)
            {
                var offset = headerSize + _protocol.Format.LengthFieldOffset.Value;
                var size = _protocol.Format.LengthFieldSize.Value;

                if (offset + size <= _buffer.Count)
                {
                    // 读取长度字段
                    int length = 0;
                    for (int i = 0; i < size; i++)
                    {
                        length |= _buffer[offset + i] << (i * 8);
                    }

                    // 如果有反码校验，验证长度字段
                    if (_protocol.Format.LengthFieldHasComplement)
                    {
                        if (offset + size * 2 > _buffer.Count)
                            return 0; // 缓冲区不足，无法验证反码

                        bool complementValid = true;
                        for (int i = 0; i < size; i++)
                        {
                            byte original = _buffer[offset + i];
                            byte complement = _buffer[offset + size + i];
                            if ((byte)~original != complement)
                            {
                                complementValid = false;
                                break;
                            }
                        }

                        if (!complementValid)
                            return 0; // 反码校验失败
                    }

                    // 计算总帧长度
                    // 帧头 + 长度字段 + 反码字段（如果有） + 数据 + 校验和 + 帧尾
                    int totalLength = headerSize + size;

                    if (_protocol.Format.LengthFieldHasComplement)
                        totalLength += size; // 反码字段

                    totalLength += length; // 数据长度（cmd + data）

                    if (!_protocol.Format.LengthIncludesChecksum)
                        totalLength += _protocol.Format.ChecksumSize ?? 2; // Modbus CRC16 是2字节

                    totalLength += footerSize;

                    return totalLength;
                }
            }

            // 如果没有长度字段，使用帧ID来确定长度
            if (_buffer.Count > headerSize)
            {
                var frameId = _buffer[headerSize];
                // 这里可以根据frameId查找对应的DLC，但暂时使用固定长度
                return headerSize + 1 + (_protocol.Format.ChecksumSize ?? 2) + footerSize; // 帧头 + 帧ID + 数据 + 校验和 + 帧尾
            }

            return 0;
        }

        /// <summary>
        /// 验证帧格式
        /// </summary>
        private bool ValidateFrame(byte[] frame)
        {
            var headerSize = _protocol.Format.Header?.Count ?? 0;
            var footerSize = _protocol.Format.Footer?.Count ?? 0;
            var checksumSize = _protocol.Format.ChecksumSize ?? 2; // Modbus CRC16 默认2字节

            // 检查帧尾（如果有）
            if (_protocol.Format.Footer != null && _protocol.Format.Footer.Count > 0)
            {
                var footerStart = frame.Length - _protocol.Format.Footer.Count;
                if (footerStart < 0)
                    return false;

                for (int i = 0; i < _protocol.Format.Footer.Count; i++)
                {
                    if (frame[footerStart + i] != _protocol.Format.Footer[i])
                        return false;
                }
            }

            // 验证反码校验（如果启用）
            if (_protocol.Format.LengthFieldHasComplement && _protocol.Format.LengthFieldSize.HasValue)
            {
                var lengthFieldOffset = headerSize + (_protocol.Format.LengthFieldOffset ?? 0);
                var lengthFieldSize = _protocol.Format.LengthFieldSize.Value;

                if (lengthFieldOffset + lengthFieldSize * 2 > frame.Length)
                    return false; // 帧长度不足

                for (int i = 0; i < lengthFieldSize; i++)
                {
                    byte original = frame[lengthFieldOffset + i];
                    byte complement = frame[lengthFieldOffset + lengthFieldSize + i];
                    if ((byte)~original != complement)
                        return false; // 反码校验失败
                }
            }

            // 验证校验和
            if (!string.IsNullOrEmpty(_protocol.Format.ChecksumType) && _protocol.Format.ChecksumType != "none")
            {
                var dataEnd = frame.Length - checksumSize - footerSize;
                if (dataEnd < headerSize)
                    return false; // 数据长度不足

                var dataToCheck = frame.Skip(headerSize).Take(dataEnd - headerSize).ToArray();
                var expectedChecksum = frame.Skip(dataEnd).Take(checksumSize).ToArray();

                byte[] calculatedChecksum;
                switch (_protocol.Format.ChecksumType.ToLower())
                {
                    case "modbus_crc16":
                        calculatedChecksum = CalculateModbusCrc16(dataToCheck);
                        break;
                    case "sum":
                        calculatedChecksum = CalculateSumChecksum(dataToCheck, checksumSize);
                        break;
                    default:
                        return true; // 未知校验类型，跳过验证
                }

                // 比较校验和（小端格式）
                for (int i = 0; i < checksumSize; i++)
                {
                    if (calculatedChecksum[i] != expectedChecksum[i])
                        return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 处理转义字符
        /// </summary>
        private void UnescapeBuffer()
        {
            if (!_protocol.Format.EscapeChar.HasValue || !_protocol.Format.EscapeMask.HasValue)
                return;

            var escapeChar = (byte)_protocol.Format.EscapeChar.Value;
            var escapeMask = (byte)_protocol.Format.EscapeMask.Value;

            for (int i = 0; i < _buffer.Count - 1; i++)
            {
                if (_buffer[i] == escapeChar)
                {
                    _buffer[i + 1] ^= escapeMask;
                    _buffer.RemoveAt(i);
                    i--; // 调整索引
                }
            }
        }

        /// <summary>
        /// 清理超时的旧数据
        /// </summary>
        private void CleanupTimeoutData()
        {
            if (_buffer.Count == 0)
                return;

            var timeout = TimeSpan.FromMilliseconds(_protocol.Timing.InterFrameTimeout);
            if (DateTime.Now - _lastFrameTime > timeout)
            {
                _buffer.Clear();
            }
        }

        /// <summary>
        /// 获取最小帧长度
        /// </summary>
        private int GetMinFrameLength()
        {
            var headerSize = _protocol.Format.Header?.Count ?? 0;
            var footerSize = _protocol.Format.Footer?.Count ?? 0;
            var checksumSize = _protocol.Format.ChecksumSize ?? 2; // Modbus CRC16 默认2字节
            var lengthFieldSize = _protocol.Format.LengthFieldSize ?? 0;
            var complementSize = _protocol.Format.LengthFieldHasComplement ? lengthFieldSize : 0;

            return headerSize + lengthFieldSize + complementSize + 1 + checksumSize + footerSize; // 帧头 + 长度字段 + 反码 + 最小数据 + 校验和 + 帧尾
        }

        /// <summary>
        /// 计算 Modbus CRC16 校验和
        /// </summary>
        private byte[] CalculateModbusCrc16(byte[] data)
        {
            ushort crc = 0xFFFF;
            for (int i = 0; i < data.Length; i++)
            {
                crc ^= data[i];
                for (int j = 0; j < 8; j++)
                {
                    if ((crc & 0x0001) != 0)
                    {
                        crc >>= 1;
                        crc ^= 0xA001;
                    }
                    else
                    {
                        crc >>= 1;
                    }
                }
            }

            // 返回小端格式的CRC16
            return new byte[] { (byte)(crc & 0xFF), (byte)(crc >> 8) };
        }

        /// <summary>
        /// 计算简单求和校验和
        /// </summary>
        private byte[] CalculateSumChecksum(byte[] data, int size)
        {
            uint sum = 0;
            foreach (var b in data)
            {
                sum += b;
            }

            var result = new byte[size];
            for (int i = 0; i < size; i++)
            {
                result[i] = (byte)(sum >> (i * 8));
            }

            return result;
        }
    }
}