using serial_scope_wpf.Models;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// DBC发送器实现
    /// </summary>
    public sealed class DbcSender : IDbcSender
    {
        private readonly ISerialService _serialService;
        private readonly Dictionary<uint, CancellationTokenSource> _periodicTasks = new();

        public DbcSender(ISerialService serialService)
        {
            _serialService = serialService;
        }

        /// <summary>发送DBC帧</summary>
        public async Task<bool> SendFrameAsync(FrameDefinition frameDef, Dictionary<string, double> signalValues)
        {
            try
            {
                var data = EncodeFrame(frameDef, signalValues);
                if (data == null)
                    return false;

                return await _serialService.SendDataAsync(data);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>启动周期性发送</summary>
        public async Task<bool> StartPeriodicSendAsync(FrameDefinition frameDef, Dictionary<string, double> signalValues, int periodMs)
        {
            // 如果已经存在，停止之前的任务
            await StopPeriodicSendAsync(frameDef);

            var cts = new CancellationTokenSource();
            _periodicTasks[frameDef.Id] = cts;

            _ = Task.Run(async () =>
            {
                while (!cts.Token.IsCancellationRequested)
                {
                    try
                    {
                        await SendFrameAsync(frameDef, signalValues);
                        await Task.Delay(periodMs, cts.Token);
                    }
                    catch (TaskCanceledException)
                    {
                        break;
                    }
                    catch (Exception)
                    {
                        // 发送失败，继续尝试
                        await Task.Delay(1000, cts.Token);
                    }
                }
            }, cts.Token);

            return true;
        }

        /// <summary>停止周期性发送</summary>
        public async Task<bool> StopPeriodicSendAsync(FrameDefinition frameDef)
        {
            if (_periodicTasks.TryGetValue(frameDef.Id, out var cts))
            {
                cts.Cancel();
                _periodicTasks.Remove(frameDef.Id);
                return await Task.FromResult(true);
            }
            return await Task.FromResult(false);
        }

        /// <summary>获取所有活跃的周期性发送任务</summary>
        public IEnumerable<(FrameDefinition Frame, Dictionary<string, double> Values, int Period)> GetActivePeriodicSends()
        {
            // 注意：这里没有保存Values和Period，实际实现中需要扩展
            foreach (var kvp in _periodicTasks)
            {
                // 这里需要从某个地方获取Frame定义和参数
                // 暂时返回空实现
                yield return (null!, new Dictionary<string, double>(), 0);
            }
        }

        /// <summary>编码帧数据并包装成串口协议格式</summary>
        private byte[]? EncodeFrame(FrameDefinition frameDef, Dictionary<string, double> signalValues)
        {
            // 1. 编码DBC数据（帧ID + 数据）
            var dbcData = new byte[frameDef.Dlc + 1]; // +1 for frame ID
            dbcData[0] = (byte)frameDef.Id;

            foreach (var signalDef in frameDef.Signals)
            {
                if (!signalValues.TryGetValue(signalDef.Name, out var physicalValue))
                    continue;

                // 反向计算原始值
                var rawValue = (physicalValue - signalDef.Offset) / signalDef.Scale;

                // 确保在有效范围内
                if (signalDef.IsSigned)
                {
                    var minRaw = signalDef.Min / signalDef.Scale + signalDef.Offset;
                    var maxRaw = signalDef.Max / signalDef.Scale + signalDef.Offset;
                    rawValue = Math.Max(minRaw, Math.Min(maxRaw, rawValue));
                }
                else
                {
                    rawValue = Math.Max(0, Math.Min((1L << signalDef.Length) - 1, rawValue));
                }

                // 编码到位域（StartBit +8 偏移，跳过 dbcData[0] 的帧ID字节）
                SetUnsignedValue(dbcData, signalDef.StartBit + 8, signalDef.Length, signalDef.Endianness == 1, (ulong)rawValue);
            }

            // 2. 包装成串口协议格式
            return WrapInSerialProtocol(dbcData);
        }

        /// <summary>将DBC数据包装成串口协议格式</summary>
        private byte[] WrapInSerialProtocol(byte[] dbcData)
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

        /// <summary>计算Modbus CRC16校验和</summary>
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
    }
}