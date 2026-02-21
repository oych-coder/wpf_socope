using System;
using System.Collections.Generic;

namespace SerialProtocolTest
{
    /// <summary>
    /// 简化的信号定义
    /// </summary>
    public class SignalDefinition
    {
        public string Name { get; set; } = string.Empty;
        public int StartBit { get; set; }
        public int Length { get; set; }
        public int Endianness { get; set; } // 0=Intel, 1=Motorola
        public double Scale { get; set; } = 1;
        public double Offset { get; set; } = 0;
        public bool IsSigned { get; set; }
        public double Min { get; set; }
        public double Max { get; set; }
    }

    /// <summary>
    /// 简化的帧定义
    /// </summary>
    public class FrameDefinition
    {
        public uint Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int Dlc { get; set; }
        public List<SignalDefinition> Signals { get; set; } = new();
    }

    /// <summary>
    /// 串口协议打包测试
    /// </summary>
    public static class SerialProtocolTest
    {
        /// <summary>
        /// 运行串口协议打包测试
        /// </summary>
        public static void RunTest()
        {
            DebugLog.WriteLine("串口协议打包测试...");

            // 创建一个模拟的FrameDefinition
            var frameDef = new FrameDefinition
            {
                Id = 0x03,
                Name = "BLE_Status",
                Dlc = 6,
                Signals = new List<SignalDefinition>
                {
                    new SignalDefinition
                    {
                        Name = "Connected",
                        StartBit = 0,
                        Length = 1,
                        Endianness = 0, // Intel
                        Scale = 1,
                        Offset = 0,
                        IsSigned = false
                    },
                    new SignalDefinition
                    {
                        Name = "RSSI",
                        StartBit = 8,
                        Length = 8,
                        Endianness = 0, // Intel
                        Scale = 1,
                        Offset = 0,
                        IsSigned = true,
                        Min = -127,
                        Max = 0
                    }
                }
            };

            // 信号值
            var signalValues = new Dictionary<string, double>
            {
                ["Connected"] = 1,
                ["RSSI"] = -50
            };

            // 编码DBC数据
            var dbcData = EncodeDbcData(frameDef, signalValues);
            DebugLog.WriteLine($"DBC数据: {BitConverter.ToString(dbcData)}");

            // 包装成串口协议
            var serialFrame = WrapInSerialProtocol(dbcData);
            DebugLog.WriteLine($"串口帧: {BitConverter.ToString(serialFrame)}");

            // 验证帧格式
            ValidateSerialFrame(serialFrame, dbcData);
        }

        /// <summary>编码DBC数据</summary>
        private static byte[] EncodeDbcData(FrameDefinition frameDef, Dictionary<string, double> signalValues)
        {
            var data = new byte[frameDef.Dlc + 1]; // +1 for frame ID
            data[0] = (byte)frameDef.Id;

            foreach (var signalDef in frameDef.Signals)
            {
                if (!signalValues.TryGetValue(signalDef.Name, out var physicalValue))
                    continue;

                // 反向计算原始值
                var rawValue = (physicalValue - signalDef.Offset) / signalDef.Scale;

                // 确保在有效范围内
                if (signalDef.IsSigned)
                {
                    rawValue = Math.Max(signalDef.Min, Math.Min(signalDef.Max, rawValue));
                }
                else
                {
                    rawValue = Math.Max(0, Math.Min((1L << signalDef.Length) - 1, rawValue));
                }

                // 编码到位域
                SetUnsignedValue(data, signalDef.StartBit, signalDef.Length, signalDef.Endianness == 1, (ulong)rawValue);
            }

            return data;
        }

        /// <summary>将DBC数据包装成串口协议格式</summary>
        private static byte[] WrapInSerialProtocol(byte[] dbcData)
        {
            // 串口协议格式: 55 AA length_L length_H ~length_L ~length_H data... crc16_L crc16_H

            // 计算数据长度（不包含帧头、长度字段、校验和）
            int dataLength = dbcData.Length;
            byte lengthL = (byte)(dataLength & 0xFF);
            byte lengthH = (byte)(dataLength >> 8);

            // 长度字段反码
            byte lengthComplementL = (byte)~lengthL;
            byte lengthComplementH = (byte)~lengthH;

            // 计算CRC16校验和（对data部分）
            byte[] crc16 = CalculateModbusCrc16(dbcData);

            // 构建完整帧
            var frame = new List<byte>
            {
                0x55, 0xAA,                    // 帧头
                lengthL, lengthH,              // 长度字段（小端）
                lengthComplementL, lengthComplementH  // 长度反码
            };

            frame.AddRange(dbcData);           // DBC数据
            frame.AddRange(crc16);             // CRC16校验和

            return frame.ToArray();
        }

        /// <summary>验证串口帧格式</summary>
        private static void ValidateSerialFrame(byte[] frame, byte[] expectedDbcData)
        {
            DebugLog.WriteLine("\n帧格式验证:");

            // 检查帧头
            if (frame[0] == 0x55 && frame[1] == 0xAA)
                DebugLog.WriteLine("✓ 帧头正确: 55 AA");
            else
                DebugLog.WriteLine("✗ 帧头错误");

            // 检查长度字段
            int lengthL = frame[2];
            int lengthH = frame[3];
            int dataLength = lengthL | (lengthH << 8);
            DebugLog.WriteLine($"数据长度: {dataLength}");

            // 检查长度反码
            int complementL = frame[4];
            int complementH = frame[5];
            if (complementL == (byte)~lengthL && complementH == (byte)~lengthH)
                DebugLog.WriteLine("✓ 长度反码正确");
            else
                DebugLog.WriteLine("✗ 长度反码错误");

            // 提取DBC数据
            int dataStart = 6; // 帧头(2) + 长度字段(2) + 长度反码(2)
            int dataEnd = dataStart + dataLength;
            var actualDbcData = new byte[dataLength];
            Array.Copy(frame, dataStart, actualDbcData, 0, dataLength);

            DebugLog.WriteLine($"DBC数据: {BitConverter.ToString(actualDbcData)}");

            // 检查CRC16
            int crcStart = dataEnd;
            byte[] actualCrc = { frame[crcStart], frame[crcStart + 1] };
            byte[] expectedCrc = CalculateModbusCrc16(expectedDbcData);

            if (actualCrc[0] == expectedCrc[0] && actualCrc[1] == expectedCrc[1])
                DebugLog.WriteLine("✓ CRC16校验正确");
            else
                DebugLog.WriteLine($"✗ CRC16校验错误，期望: {expectedCrc[0]:X2} {expectedCrc[1]:X2}，实际: {actualCrc[0]:X2} {actualCrc[1]:X2}");
        }

        /// <summary>将无符号值写入位域</summary>
        private static void SetUnsignedValue(byte[] bytes, int startBit, int length, bool isMotorola, ulong rawUnsigned)
        {
            // 计算起始字节和位偏移
            int startByte = startBit / 8;
            int startBitInByte = startBit % 8;

            if (startByte >= bytes.Length) return;

            int bitsSet = 0;
            int currentByte = startByte;
            int currentBitInByte = startBitInByte;

            while (bitsSet < length && currentByte < bytes.Length)
            {
                int bitsToSet = Math.Min(8 - currentBitInByte, length - bitsSet);

                // 创建掩码来清除目标位
                byte mask = (byte)~(((1 << bitsToSet) - 1) << currentBitInByte);
                bytes[currentByte] &= mask;

                // 设置新值
                byte valueToSet = (byte)((rawUnsigned >> bitsSet) & ((1UL << bitsToSet) - 1));
                if (isMotorola)
                {
                    // Motorola: bit7是最高位
                    int shift = 7 - currentBitInByte;
                    bytes[currentByte] |= (byte)(valueToSet << shift);
                }
                else
                {
                    // Intel: bit0是最低位
                    bytes[currentByte] |= (byte)(valueToSet << currentBitInByte);
                }

                bitsSet += bitsToSet;
                currentByte++;
                currentBitInByte = 0;
            }
        }

        /// <summary>计算Modbus CRC16校验和</summary>
        private static byte[] CalculateModbusCrc16(byte[] data)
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
    }

    class Program
    {
        static void Main(string[] args)
        {
            SerialProtocolTest.RunTest();
        }
    }
}