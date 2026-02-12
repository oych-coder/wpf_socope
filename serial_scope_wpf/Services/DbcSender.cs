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

        /// <summary>编码帧数据</summary>
        private byte[]? EncodeFrame(FrameDefinition frameDef, Dictionary<string, double> signalValues)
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
                    var minRaw = signalDef.Min / signalDef.Scale + signalDef.Offset;
                    var maxRaw = signalDef.Max / signalDef.Scale + signalDef.Offset;
                    rawValue = Math.Max(minRaw, Math.Min(maxRaw, rawValue));
                }
                else
                {
                    rawValue = Math.Max(0, Math.Min((1L << signalDef.Length) - 1, rawValue));
                }

                // 编码到位域
                EncodeBits(data, (long)rawValue, signalDef.StartBit, signalDef.Length, signalDef.Endianness == 1);
            }

            // 计算校验和（如果需要）
            if (frameDef.ChecksumType == "Checksum")
            {
                byte checksum = 0;
                for (int i = 0; i < data.Length - 1; i++)
                {
                    checksum += data[i];
                }
                data[data.Length - 1] = checksum;
            }

            return data;
        }

        /// <summary>编码位域</summary>
        private void EncodeBits(byte[] data, long value, int startBit, int length, bool isBigEndian)
        {
            for (int i = 0; i < length; i++)
            {
                int bitValue = (int)((value >> i) & 1);
                int byteIndex = (startBit + i) / 8;
                int bitIndex = (startBit + i) % 8;

                if (byteIndex >= data.Length)
                    break;

                if (bitValue == 1)
                {
                    data[byteIndex] |= (byte)(1 << bitIndex);
                }
                else
                {
                    data[byteIndex] &= (byte)~(1 << bitIndex);
                }
            }
        }
    }
}