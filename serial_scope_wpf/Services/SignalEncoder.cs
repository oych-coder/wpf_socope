using serial_scope_wpf.Models;
using System;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 信号编码器实现
    /// 负责信号值的编码和解码操作
    /// </summary>
    public sealed class SignalEncoder : ISignalEncoder
    {
        /// <summary>
        /// 将物理值转换为原始值
        /// 公式：原始值 = (物理值 - Offset) / Scale
        /// </summary>
        public long PhysicalToRaw(double physicalValue, SignalDefinition signal)
        {
            // 应用反变换公式
            var rawValue = (physicalValue - signal.Offset) / signal.Scale;

            // 处理有符号数
            if (signal.IsSigned)
            {
                // 对于有符号数，需要考虑范围
                var maxValue = (1L << signal.Length) - 1;
                var minValue = -(1L << (signal.Length - 1));

                // 确保值在有效范围内
                rawValue = Math.Max(minValue, Math.Min(maxValue, rawValue));
            }
            else
            {
                // 无符号数
                var maxValue = (1L << signal.Length) - 1;
                rawValue = Math.Max(0, Math.Min(maxValue, rawValue));
            }

            return (long)Math.Round(rawValue);
        }

        /// <summary>
        /// 将原始值转换为物理值
        /// 公式：物理值 = 原始值 * Scale + Offset
        /// </summary>
        public double RawToPhysical(long rawValue, SignalDefinition signal)
        {
            // 处理有符号数的扩展
            if (signal.IsSigned && (rawValue & (1L << (signal.Length - 1))) != 0)
            {
                // 符号扩展：将高位设置为1
                rawValue |= ~((1L << signal.Length) - 1);
            }

            return rawValue * signal.Scale + signal.Offset;
        }

        /// <summary>
        /// 将信号值编码到字节数组中
        /// </summary>
        public void EncodeSignal(byte[] data, SignalDefinition signal, double physicalValue)
        {
            var rawValue = PhysicalToRaw(physicalValue, signal);
            EncodeRawValue(data, signal, rawValue);
        }

        /// <summary>
        /// 从字节数组中解码信号值
        /// </summary>
        public double DecodeSignal(byte[] data, SignalDefinition signal)
        {
            var rawValue = DecodeRawValue(data, signal);
            return RawToPhysical(rawValue, signal);
        }

        /// <summary>
        /// 验证信号值的有效性
        /// </summary>
        public bool ValidateSignalValue(double physicalValue, SignalDefinition signal)
        {
            return physicalValue >= signal.Min && physicalValue <= signal.Max;
        }

        /// <summary>
        /// 将原始值编码到字节数组中（核心位操作）
        /// </summary>
        private void EncodeRawValue(byte[] data, SignalDefinition signal, long rawValue)
        {
            var bitPos = signal.StartBit;
            var remainingBits = signal.Length;

            // 处理Intel格式（小端）和Motorola格式（大端）
            if (signal.Endianness == 0) // Intel格式（小端）
            {
                while (remainingBits > 0)
                {
                    var byteIndex = bitPos / 8;
                    var bitInByte = bitPos % 8;
                    var bitsToWrite = Math.Min(remainingBits, 8 - bitInByte);

                    // 创建位掩码
                    var mask = (byte)((1 << bitsToWrite) - 1);
                    var valueBits = (byte)((rawValue & mask) << bitInByte);

                    // 清除原有位并设置新值
                    data[byteIndex] = (byte)((data[byteIndex] & ~(mask << bitInByte)) | valueBits);

                    rawValue >>= bitsToWrite;
                    bitPos += bitsToWrite;
                    remainingBits -= bitsToWrite;
                }
            }
            else // Motorola格式（大端）
            {
                // Motorola格式的位序是反的
                var totalBits = signal.Length;
                for (var i = 0; i < totalBits; i++)
                {
                    var sourceBit = totalBits - 1 - i;
                    var targetBit = signal.StartBit + i;

                    var sourceByte = sourceBit / 8;
                    var sourceBitInByte = sourceBit % 8;
                    var targetByte = targetBit / 8;
                    var targetBitInByte = targetBit % 8;

                    // 提取源位
                    var bitValue = (rawValue >> sourceBitInByte) & 1;

                    // 设置目标位
                    if (bitValue != 0)
                    {
                        data[targetByte] |= (byte)(1 << targetBitInByte);
                    }
                    else
                    {
                        data[targetByte] &= (byte)~(1 << targetBitInByte);
                    }
                }
            }
        }

        /// <summary>
        /// 从字节数组中解码原始值（核心位操作）
        /// </summary>
        private long DecodeRawValue(byte[] data, SignalDefinition signal)
        {
            long result = 0;
            var bitPos = signal.StartBit;
            var remainingBits = signal.Length;

            if (signal.Endianness == 0) // Intel格式（小端）
            {
                var bitOffset = 0;
                while (remainingBits > 0)
                {
                    var byteIndex = bitPos / 8;
                    var bitInByte = bitPos % 8;
                    var bitsToRead = Math.Min(remainingBits, 8 - bitInByte);

                    // 提取位
                    var mask = (byte)((1 << bitsToRead) - 1);
                    var valueBits = (data[byteIndex] >> bitInByte) & mask;

                    result |= (long)valueBits << bitOffset;

                    bitOffset += bitsToRead;
                    bitPos += bitsToRead;
                    remainingBits -= bitsToRead;
                }
            }
            else // Motorola格式（大端）
            {
                // Motorola格式的位序是反的
                var totalBits = signal.Length;
                for (var i = 0; i < totalBits; i++)
                {
                    var sourceBit = signal.StartBit + i;
                    var targetBit = totalBits - 1 - i;

                    var byteIndex = sourceBit / 8;
                    var bitInByte = sourceBit % 8;

                    var bitValue = (data[byteIndex] >> bitInByte) & 1;
                    if (bitValue != 0)
                    {
                        result |= 1L << targetBit;
                    }
                }
            }

            return result;
        }
    }
}