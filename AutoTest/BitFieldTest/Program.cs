using System;
using System.Globalization;

namespace BitFieldTest
{
    class Program
    {
        static void Main(string[] args)
        {
            DebugLog.WriteLine("位域操作测试 - 验证起始位0和起始位64的信号是否相互影响");

            // 创建一个16字节的CAN FD消息（模拟）
            byte[] bytes = new byte[16];
            for (int i = 0; i < bytes.Length; i++)
            {
                bytes[i] = (byte)(i + 1); // 填充测试数据 01, 02, 03, ..., 10
            }

            DebugLog.WriteLine("初始字节数据:");
            PrintBytes(bytes);

            // 测试起始位0的信号（假设是Intel格式，长度8位）
            DebugLog.WriteLine("\n=== 测试起始位0的信号 ===");
            ulong value0 = ExtractUnsignedValue(bytes, 0, 8, false); // Intel格式
            DebugLog.WriteLine($"起始位0，长度8，Intel格式: {value0} (0x{value0:X2})");

            // 设置起始位0的信号为0
            DebugLog.WriteLine("将起始位0的信号设置为0...");
            SetUnsignedValue(bytes, 0, 8, false, 0);
            DebugLog.WriteLine("设置后字节数据:");
            PrintBytes(bytes);

            // 再次读取起始位0的值
            value0 = ExtractUnsignedValue(bytes, 0, 8, false);
            DebugLog.WriteLine($"起始位0，长度8，Intel格式: {value0} (0x{value0:X2})");

            // 测试起始位64的信号（假设是Intel格式，长度8位）
            DebugLog.WriteLine("\n=== 测试起始位64的信号 ===");
            ulong value64 = ExtractUnsignedValue(bytes, 64, 8, false); // Intel格式
            DebugLog.WriteLine($"起始位64，长度8，Intel格式: {value64} (0x{value64:X2})");

            // 问题：起始位64的值是否也被影响了？
            if (value64 == 0)
            {
                DebugLog.WriteLine("❌ BUG发现：起始位64的信号也被设置为0了！");
            }
            else
            {
                DebugLog.WriteLine("✅ 正常：起始位64的信号没有被影响");
            }

            // 测试Motorola格式
            DebugLog.WriteLine("\n=== 测试Motorola格式 ===");
            Array.Fill<byte>(bytes, 0xFF); // 重置为全FF
            DebugLog.WriteLine("重置为全FF后:");
            PrintBytes(bytes);

            // 测试起始位0的Motorola信号
            ulong motoValue0 = ExtractUnsignedValue(bytes, 0, 8, true); // Motorola格式
            DebugLog.WriteLine($"起始位0，长度8，Motorola格式: {motoValue0} (0x{motoValue0:X2})");

            // 设置起始位0的Motorola信号为0
            SetUnsignedValue(bytes, 0, 8, true, 0);
            DebugLog.WriteLine("设置后字节数据:");
            PrintBytes(bytes);

            // 测试起始位64的Motorola信号
            ulong motoValue64 = ExtractUnsignedValue(bytes, 64, 8, true);
            DebugLog.WriteLine($"起始位64，长度8，Motorola格式: {motoValue64} (0x{motoValue64:X2})");

            if (motoValue64 == 0)
            {
                DebugLog.WriteLine("❌ BUG发现：起始位64的Motorola信号也被设置为0了！");
            }
            else
            {
                DebugLog.WriteLine("✅ 正常：起始位64的Motorola信号没有被影响");
            }
        }

        static void PrintBytes(byte[] bytes)
        {
            for (int i = 0; i < bytes.Length; i++)
            {
                Console.Write($"{bytes[i]:X2} ");
                if ((i + 1) % 8 == 0) Console.Write("| ");
            }
            DebugLog.WriteLine();
        }

        // 从DbcSendViewModel复制的位域操作函数 - 修复版本
        private static ulong ExtractUnsignedValue(byte[] bytes, int startBit, int length, bool isMotorola)
        {
            if (length == 0) return 0;

            // 计算起始字节和位偏移
            int startByte = startBit / 8;
            int startBitInByte = startBit % 8;

            if (startByte >= bytes.Length) return 0;

            ulong result = 0;
            int bitsExtracted = 0;
            int currentByte = startByte;
            int currentBitInByte = startBitInByte;

            while (bitsExtracted < length && currentByte < bytes.Length)
            {
                int bitsToExtract = Math.Min(8 - currentBitInByte, length - bitsExtracted);

                // 提取当前字节中的位
                byte byteValue = bytes[currentByte];
                if (isMotorola)
                {
                    // Motorola: bit7是最高位
                    int shift = 7 - currentBitInByte;
                    byte extracted = (byte)((byteValue >> shift) & ((1 << bitsToExtract) - 1));
                    result = (result << bitsToExtract) | extracted;
                }
                else
                {
                    // Intel: bit0是最低位
                    byte extracted = (byte)((byteValue >> currentBitInByte) & ((1 << bitsToExtract) - 1));
                    result |= ((ulong)extracted << bitsExtracted);
                }

                bitsExtracted += bitsToExtract;
                currentByte++;
                currentBitInByte = 0;
            }

            return result;
        }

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
    }
}