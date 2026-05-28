using serial_scope_wpf.Helpers;
using serial_scope_wpf.Models;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Ports;
using System.Management;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 协议模式枚举：决定串口数据的分帧和解析方式
    /// </summary>
    public enum ProtocolMode
    {
        /// <summary>Hex 二进制帧模式（55 AA 帧头 + 长度 + CRC）</summary>
        Hex,
        /// <summary>AT 文本指令模式（\r\n 行结束符分帧）</summary>
        AT
    }

    /// <summary>
    /// 串口服务实现
    /// </summary>
    public sealed class SerialService : ISerialService, IDisposable
    {
        private const int AutoResponseDelayMs = 10; // 自动响应最小延时
    private const int IdleFrameGapMs = 20; // 空闲超过20ms视为一帧结束
        private SerialPort? _serialPort;
        private readonly object _lock = new();
        private readonly ConcurrentQueue<AutoResponseItem> _autoResponseQueue = new();
        private readonly SemaphoreSlim _autoResponseSignal = new(0, int.MaxValue);
        private readonly CancellationTokenSource _autoResponseCts = new();
        private readonly Task _autoResponseTask;
        private readonly List<byte> _receiveBuffer = new();
        private const int MaxReceiveBufferBytes = 2048; // 2KB防止异常堆积
        private CancellationTokenSource? _idleFrameCts;
        private Task? _idleFrameTask;
        private long _lastReceiveTicks;

        private const byte FrameHeader0 = 0x55;
        private const byte FrameHeader1 = 0xAA;
        private const int FrameHeaderLength = 2;
        private const int FrameLengthFieldSize = 2;
        private const int FrameLengthComplementSize = 2;
        private const int FrameCrcSize = 2;

        // ── AT 模式专用字段 ──
        /// <summary>当前协议模式（Hex 或 AT），由外部设置</summary>
        public ProtocolMode CurrentProtocolMode { get; set; } = ProtocolMode.Hex;
        // AT 模式行缓冲区（累积文本直到遇到 \r\n）
        private readonly System.Text.StringBuilder _atLineBuffer = new();
        private const int MaxAtLineBufferChars = 4096; // AT 行缓冲区最大字符数，防止异常堆积
        // AT 上报/响应匹配：+CMD_NAME:params 或 +CMD_NAME（无参数）
        private static readonly System.Text.RegularExpressions.Regex _atResponseRegex =
            new System.Text.RegularExpressions.Regex(@"^\+([A-Za-z_][A-Za-z0-9_]*)(?::(.*))?$");

        public event EventHandler<SerialFrame>? DataReceived;
        public event EventHandler<SerialFrame>? DataSent;
        public event EventHandler<bool>? ConnectionStatusChanged;
        /// <summary>串口错误事件（端口拔出、通信异常等）</summary>
        public event EventHandler<string>? ErrorOccurred;

        /// <summary>
        /// 是否启用自动响应（双串口监听模式下应禁用，默认启用）
        /// </summary>
        public bool EnableAutoResponse { get; set; } = true;

        public SerialService()
        {
            _autoResponseTask = Task.Run(ProcessAutoResponseQueueAsync);
        }

        /// <summary>获取可用串口列表（包含描述信息）</summary>
        public SerialPortInfo[] GetAvailablePorts()
        {
            var portNames = SerialPort.GetPortNames();
            var portInfos = new List<SerialPortInfo>();

            try
            {
                // 使用WMI获取串口详细信息
                using var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_PnPEntity WHERE Name LIKE '%(COM%'");
                var portEntities = searcher.Get();

                foreach (var portName in portNames)
                {
                    string description = portName; // 默认使用端口名

                    // 查找对应的WMI实体
                    foreach (ManagementObject entity in portEntities)
                    {
                        var name = entity["Name"]?.ToString();
                        if (name != null && name.Contains($"({portName})"))
                        {
                            // 提取描述信息，如 "USB Serial Port (COM3)" -> "USB Serial Port"
                            var desc = name.Replace($" ({portName})", "").Replace($"({portName})", "").Trim();
                            if (!string.IsNullOrEmpty(desc))
                            {
                                description = $"{portName} - {desc}";
                            }
                            break;
                        }
                    }

                    portInfos.Add(new SerialPortInfo
                    {
                        PortName = portName,
                        DisplayName = description
                    });
                }
            }
            catch (Exception)
            {
                // 如果WMI查询失败，回退到简单端口名列表
                foreach (var portName in portNames)
                {
                    portInfos.Add(new SerialPortInfo
                    {
                        PortName = portName,
                        DisplayName = portName
                    });
                }
            }

            return portInfos.ToArray();
        }

        /// <summary>连接串口</summary>
        public async Task<bool> ConnectAsync(string portName, int baudRate = 115200, Parity parity = Parity.None, int dataBits = 8, StopBits stopBits = StopBits.One)
        {
            try
            {
                DebugLog.WriteLine($"SerialService.ConnectAsync: Attempting to connect to port {portName} with {baudRate} baud, {parity}, {dataBits} data bits, {stopBits} stop bits");

                // 将串口连接操作移到后台线程，避免阻塞UI线程
                return await Task.Run(() =>
                {
                    lock (_lock)
                    {
                        // 预检测：串口是否存在于系统中（避免 Open 时抛异常导致调试器中断）
                        var availablePorts = SerialPort.GetPortNames();
                        if (!availablePorts.Contains(portName, StringComparer.OrdinalIgnoreCase))
                        {
                            DebugLog.WriteLine($"SerialService.ConnectAsync: Port {portName} not found in system");
                            ErrorOccurred?.Invoke(this, $"串口 {portName} 不存在或已拔出");
                            ConnectionStatusChanged?.Invoke(this, false);
                            return false;
                        }

                        if (_serialPort != null)
                        {
                            DebugLog.WriteLine("SerialService.ConnectAsync: Disposing existing serial port connection");
                            _serialPort.Dispose();
                        }

                        _serialPort = new SerialPort(portName, baudRate, parity, dataBits, stopBits)
                        {
                            ReadTimeout = 1000,
                            WriteTimeout = 1000
                        };

                        _serialPort.DataReceived += SerialPort_DataReceived;

                        // 尝试打开串口，捕获被占用等异常（避免调试器 First Chance Exception 中断）
                        try
                        {
                            _serialPort.Open();
                        }
                        catch (UnauthorizedAccessException)
                        {
                            DebugLog.WriteLine($"SerialService.ConnectAsync: Port {portName} is occupied by another process");
                            _serialPort.DataReceived -= SerialPort_DataReceived;
                            _serialPort.Dispose();
                            _serialPort = null;
                            ErrorOccurred?.Invoke(this, $"串口 {portName} 被占用，无法打开");
                            ConnectionStatusChanged?.Invoke(this, false);
                            return false;
                        }
                        catch (IOException)
                        {
                            DebugLog.WriteLine($"SerialService.ConnectAsync: Port {portName} IO error (may have been unplugged)");
                            _serialPort.DataReceived -= SerialPort_DataReceived;
                            _serialPort.Dispose();
                            _serialPort = null;
                            ErrorOccurred?.Invoke(this, $"串口 {portName} 不存在或已拔出");
                            ConnectionStatusChanged?.Invoke(this, false);
                            return false;
                        }

                        // 启动空闲分帧监控（5ms无数据视为一帧结束）
                        StartIdleFrameMonitor();

                        DebugLog.WriteLine($"SerialService.ConnectAsync: Successfully connected to {portName}");
                        ConnectionStatusChanged?.Invoke(this, true);
                        return true;
                    }
                });
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"SerialService.ConnectAsync: Failed to connect to port {portName} | {ex}");
                return false;
            }
        }

        /// <summary>断开串口连接</summary>
        public async Task<bool> DisconnectAsync()
        {
            try
            {
                DebugLog.WriteLine("SerialService.DisconnectAsync: Attempting to disconnect from serial port");

                // 将串口断开操作移到后台线程，避免阻塞UI线程
                return await Task.Run(() =>
                {
                    lock (_lock)
                    {
                        if (_serialPort != null)
                        {
                            DebugLog.WriteLine($"SerialService.DisconnectAsync: Disconnecting from port {_serialPort.PortName}");
                            _serialPort.DataReceived -= SerialPort_DataReceived;
                            _serialPort.Close();
                            _serialPort.Dispose();
                            _serialPort = null;

                            // 停止空闲分帧监控并清理缓存
                            StopIdleFrameMonitor();
                            _receiveBuffer.Clear();
                            _atLineBuffer.Clear();
                            _lastReceiveTicks = 0;

                            DebugLog.WriteLine("SerialService.DisconnectAsync: Successfully disconnected");
                            ConnectionStatusChanged?.Invoke(this, false);
                        }
                        else
                        {
                            DebugLog.WriteLine("SerialService.DisconnectAsync: No active serial port connection to disconnect");
                        }
                        return true;
                    }
                });
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"SerialService.DisconnectAsync: Failed to disconnect from serial port | {ex}");
                return false;
            }
        }

        /// <summary>发送数据</summary>
        public async Task<bool> SendDataAsync(byte[] data)
        {
            try
            {
                // 将串口写操作移到后台线程，避免阻塞UI线程
                return await Task.Run(() =>
                {
                    lock (_lock)
                    {
                        if (_serialPort == null || !_serialPort.IsOpen)
                        {
                            DebugLog.WriteLine($"SerialService.SendDataAsync: Serial port not connected. Port: {_serialPort?.PortName ?? "null"}, IsOpen: {_serialPort?.IsOpen ?? false}");
                            return false;
                        }

                        DebugLog.WriteLine($"SerialService.SendDataAsync: Sending {data.Length} bytes: {BitConverter.ToString(data)}");
                        _serialPort.Write(data, 0, data.Length);
                        // 仅在数据满足协议帧格式时才抛出事件，避免fallback无效数据
                        var sentFrame = BuildSerialFrame(data, "Tx");
                        if (sentFrame != null)
                        {
                            DataSent?.Invoke(this, sentFrame);
                        }
                        DebugLog.WriteLine($"SerialService.SendDataAsync: Successfully sent {data.Length} bytes");
                        return true;
                    }
                });
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"SerialService.SendDataAsync: Failed to send data | {ex}");
                return false;
            }
        }

        /// <summary>立即发送数据（同步写串口，用于快速响应）</summary>
        public bool SendDataImmediate(byte[] data)
        {
            try
            {
                lock (_lock)
                {
                    if (_serialPort == null || !_serialPort.IsOpen)
                    {
                        DebugLog.WriteLine($"SerialService.SendDataImmediate: Serial port not connected. Port: {_serialPort?.PortName ?? "null"}, IsOpen: {_serialPort?.IsOpen ?? false}");
                        return false;
                    }

                    _serialPort.Write(data, 0, data.Length);
                    var sentFrame = BuildSerialFrame(data, "Tx");
                    if (sentFrame != null)
                    {
                        DataSent?.Invoke(this, sentFrame);
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"SerialService.SendDataImmediate: Failed to send data | {ex}");
                return false;
            }
        }

        /// <summary>发送字符串数据</summary>
        public async Task<bool> SendStringAsync(string data)
        {
            try
            {
                DebugLog.WriteLine($"SerialService.SendStringAsync: Sending string data ({data.Length} chars): '{data}'");
                var bytes = System.Text.Encoding.ASCII.GetBytes(data);
                var result = await SendDataAsync(bytes);
                if (result)
                {
                    DebugLog.WriteLine("SerialService.SendStringAsync: Successfully sent string data");
                }
                else
                {
                    DebugLog.WriteLine("SerialService.SendStringAsync: Failed to send string data");
                }
                return result;
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"SerialService.SendStringAsync: Exception occurred while sending string data | {ex}");
                return false;
            }
        }

        /// <summary>获取连接状态</summary>
        public bool IsConnected
        {
            get
            {
                lock (_lock)
                {
                    return _serialPort?.IsOpen ?? false;
                }
            }
        }

        /// <summary>串口数据接收事件处理</summary>
        private void SerialPort_DataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            try
            {
                // 根据协议模式分发到不同的处理路径
                if (CurrentProtocolMode == ProtocolMode.AT)
                {
                    HandleAtDataReceived();
                }
                else
                {
                    HandleHexDataReceived();
                }
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"SerialService.SerialPort_DataReceived: Exception occurred while reading serial data | {ex}");

                // 致命错误（端口拔出、权限丢失等）：自动断开并通知上层
                if (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
                {
                    HandleFatalSerialError(ex);
                }
            }
        }

        /// <summary>
        /// AT 模式数据接收处理：按 \r\n 行结束符分帧，每完整行生成一个 SerialFrame
        /// </summary>
        private void HandleAtDataReceived()
        {
            List<SerialFrame>? completedFrames = null;

            lock (_lock)
            {
                if (_serialPort == null || !_serialPort.IsOpen) return;

                var bytesToRead = _serialPort.BytesToRead;
                if (bytesToRead <= 0) return;

                var buffer = new byte[bytesToRead];
                _serialPort.Read(buffer, 0, bytesToRead);

                // 将接收到的字节追加到 AT 行缓冲区
                var text = System.Text.Encoding.UTF8.GetString(buffer);
                _atLineBuffer.Append(text);

                // 防溢出：超过最大字符数时清空
                if (_atLineBuffer.Length > MaxAtLineBufferChars)
                {
                    DebugLog.WriteLine("SerialService.HandleAtDataReceived: AT line buffer overflow, clearing");
                    _atLineBuffer.Clear();
                    return;
                }

                // 提取所有完整行（以 \r\n 或 \n 结尾）
                completedFrames = ExtractAtLines();
            }

            // 在锁外触发事件
            if (completedFrames != null)
            {
                foreach (var frame in completedFrames)
                {
                    DataReceived?.Invoke(this, frame);
                }
            }
        }

        /// <summary>
        /// 从 AT 行缓冲区中提取所有完整行，转为 SerialFrame
        /// 跳过 "OK" / "ERROR" 等纯状态行，只处理 +CMD:params 格式的上报/响应
        /// </summary>
        private List<SerialFrame>? ExtractAtLines()
        {
            List<SerialFrame>? frames = null;
            var bufStr = _atLineBuffer.ToString();

            int searchStart = 0;
            while (true)
            {
                // 查找行结束符 \r\n 或 \n
                int lineEnd = bufStr.IndexOf('\n', searchStart);
                if (lineEnd < 0) break;

                // 提取一行（去掉 \r\n）
                var line = bufStr.Substring(searchStart, lineEnd - searchStart).TrimEnd('\r');
                searchStart = lineEnd + 1;

                // 跳过空行和纯状态行
                var trimmedLine = line.Trim();
                if (string.IsNullOrEmpty(trimmedLine)) continue;
                if (trimmedLine == "OK" || trimmedLine == "ERROR" || trimmedLine == "FAIL" ||
                    trimmedLine == "SEND OK" || trimmedLine == "SEND FAIL" || trimmedLine == "ready")
                    continue;

                // 尝试解析 AT 响应/上报行
                var frame = BuildAtSerialFrame(trimmedLine);
                if (frame != null)
                {
                    frames ??= new List<SerialFrame>();
                    frames.Add(frame);
                }
            }

            // 移除已处理的部分，保留未完成的行
            if (searchStart > 0)
            {
                _atLineBuffer.Remove(0, searchStart);
            }

            return frames;
        }

        /// <summary>
        /// 将 AT 文本行解析为 SerialFrame
        /// 支持 +CMD_NAME:params 格式（上报/响应）
        /// 不生成帧的行会被忽略（如 AT+CMD 发送指令、纯数据行等）
        /// </summary>
        private static SerialFrame? BuildAtSerialFrame(string line)
        {
            // 匹配 +CMD_NAME:params
            var match = _atResponseRegex.Match(line);
            if (!match.Success) return null;

            string cmdName = match.Groups[1].Value;
            string? paramsPart = match.Groups[2].Success ? match.Groups[2].Value : null;

            // 解析参数
            string[] atParams;
            if (string.IsNullOrEmpty(paramsPart))
            {
                atParams = Array.Empty<string>();
            }
            else
            {
                atParams = SplitAtParams(paramsPart);
            }

            var rawBytes = System.Text.Encoding.UTF8.GetBytes(line);

            return new SerialFrame
            {
                Timestamp = DateTime.Now,
                Direction = "Rx",
                RawData = rawBytes,
                CmdName = cmdName,
                AtParams = atParams,
                AtRawLine = line,
                Data = rawBytes,
                Length = (ushort)rawBytes.Length,
                Cmd = 0
            };
        }

        /// <summary>
        /// 智能分割 AT 参数：按逗号分隔，尊重双引号包裹
        /// </summary>
        private static string[] SplitAtParams(string paramsPart)
        {
            var result = new List<string>();
            bool inQuote = false;
            int start = 0;

            for (int i = 0; i < paramsPart.Length; i++)
            {
                char c = paramsPart[i];
                if (c == '"') inQuote = !inQuote;
                else if (c == ',' && !inQuote)
                {
                    result.Add(StripQuotes(paramsPart.Substring(start, i - start)));
                    start = i + 1;
                }
            }
            if (start <= paramsPart.Length)
                result.Add(StripQuotes(paramsPart.Substring(start)));

            return result.ToArray();
        }

        /// <summary>去除参数两端的双引号</summary>
        private static string StripQuotes(string s)
        {
            s = s.Trim();
            if (s.Length >= 2 && s[0] == '"' && s[^1] == '"')
                return s[1..^1];
            return s;
        }

        /// <summary>
        /// Hex 模式数据接收处理（原有逻辑，重构提取为独立方法）
        /// </summary>
        private void HandleHexDataReceived()
        {
            try
            {
                List<byte[]>? completedFrames = null;
                lock (_lock)
                {
                    if (_serialPort == null || !_serialPort.IsOpen)
                    {
                        DebugLog.WriteLine("SerialService.SerialPort_DataReceived: Serial port not available or not open");
                        return;
                    }

                    var bytesToRead = _serialPort.BytesToRead;
                    if (bytesToRead > 0)
                    {
                        var buffer = new byte[bytesToRead];
                        _serialPort.Read(buffer, 0, bytesToRead);
                        // DebugLog.WriteLine($"SerialService.SerialPort_DataReceived: Read {buffer.Length} bytes from {_serialPort.PortName}: {BitConverter.ToString(buffer)}");
                        _receiveBuffer.AddRange(buffer);
                        _lastReceiveTicks = DateTime.UtcNow.Ticks;
                        if (_receiveBuffer.Count > MaxReceiveBufferBytes)
                        {
                            DebugLog.WriteLine("SerialService.SerialPort_DataReceived: Receive buffer overflow, clearing buffer");
                            _receiveBuffer.Clear();
                            return;
                        }

                        // 新增：收到数据后立即尝试组包
                        completedFrames = ExtractCompleteFrames(_receiveBuffer);
                    }
                    else
                    {
                        // DebugLog.WriteLine($"SerialService.SerialPort_DataReceived: DataReceived event triggered but no bytes to read");
                    }
                }

                if (completedFrames != null && completedFrames.Count > 0)
                {
                    foreach (var frameBytes in completedFrames)
                    {
                        var frame = BuildSerialFrame(frameBytes, "Rx");
                        if (frame != null)
                        {
                            // 收到指定指令后立即响应（0x45/0x16）
                            TrySendAutoResponse(frame);
                            DataReceived?.Invoke(this, frame);
                        }
                        else
                        {
                            DebugLog.WriteLine("SerialService.SerialPort_DataReceived: Parsed frame did not match protocol, discarded");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"SerialService.HandleHexDataReceived: Exception occurred while reading serial data | {ex}");

                // 致命错误（端口拔出、权限丢失等）：自动断开并通知上层
                if (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
                {
                    HandleFatalSerialError(ex);
                }
            }
        }

        /// <summary>
        /// 致命串口错误处理：后台线程安全断开，通知上层
        /// </summary>
        private void HandleFatalSerialError(Exception ex)
        {
            var portName = "(unknown)";
            try { portName = _serialPort?.PortName ?? portName; } catch { }

            // 后台线程安全断开，不阻塞当前回调
            Task.Run(() =>
            {
                try
                {
                    lock (_lock)
                    {
                        if (_serialPort != null)
                        {
                            _serialPort.DataReceived -= SerialPort_DataReceived;
                            try { _serialPort.Close(); } catch { }
                            try { _serialPort.Dispose(); } catch { }
                            _serialPort = null;
                            StopIdleFrameMonitor();
                            _receiveBuffer.Clear();
                            _atLineBuffer.Clear();
                            _lastReceiveTicks = 0;
                        }
                    }
                    ConnectionStatusChanged?.Invoke(this, false);
                }
                catch (Exception cleanupEx)
                {
                    DebugLog.WriteLine($"SerialService: Cleanup after fatal error failed | {cleanupEx.Message}");
                }
            });

            ErrorOccurred?.Invoke(this, $"串口 {portName} 通信异常已断开（{ex.GetType().Name}）");
        }

        /// <summary>
        /// 启动空闲分帧监控任务（5ms无新数据则输出一帧）
        /// </summary>
        private void StartIdleFrameMonitor()
        {
            StopIdleFrameMonitor();
            _idleFrameCts = new CancellationTokenSource();
            _idleFrameTask = Task.Run(() => IdleFrameMonitorAsync(_idleFrameCts.Token));
        }

        /// <summary>
        /// 停止空闲分帧监控任务
        /// </summary>
        private void StopIdleFrameMonitor()
        {
            if (_idleFrameCts == null)
            {
                return;
            }

            _idleFrameCts.Cancel();
            _idleFrameCts.Dispose();
            _idleFrameCts = null;
            _idleFrameTask = null;
        }

        /// <summary>
        /// 监控空闲间隔并输出帧（无新字节超过20ms即结束当前帧）
        /// </summary>
        private async Task IdleFrameMonitorAsync(CancellationToken token)
        {
            var idleThreshold = TimeSpan.FromMilliseconds(IdleFrameGapMs);
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(1, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                List<byte[]>? completedFrames = null;
                bool shouldDropRemainder = false;
                lock (_lock)
                {
                    if (_serialPort == null || !_serialPort.IsOpen)
                    {
                        continue;
                    }

                    if (_receiveBuffer.Count == 0 || _lastReceiveTicks == 0)
                    {
                        continue;
                    }

                    var lastReceive = new DateTime(_lastReceiveTicks, DateTimeKind.Utc);
                    if (DateTime.UtcNow - lastReceive < idleThreshold)
                    {
                        continue;
                    }

                    // 空闲达到阈值，最后尝试组包
                    completedFrames = ExtractCompleteFrames(_receiveBuffer);
                    // 若仍有残余未成包数据，超过20ms后丢弃
                    if (_receiveBuffer.Count > 0)
                    {
                        shouldDropRemainder = true;
                        _receiveBuffer.Clear();
                    }
                }

                if (completedFrames != null && completedFrames.Count > 0)
                {
                    foreach (var frameBytes in completedFrames)
                    {
                        var frame = BuildSerialFrame(frameBytes, "Rx");
                        if (frame != null)
                        {
                            // 收到指定指令后立即响应（0x45/0x16）
                            TrySendAutoResponse(frame);
                            DataReceived?.Invoke(this, frame);
                        }
                        else
                        {
                            DebugLog.WriteLine("SerialService.IdleFrameMonitor: Parsed frame did not match protocol, discarded");
                        }
                    }
                }

                if (shouldDropRemainder)
                {
                    DebugLog.WriteLine("SerialService.IdleFrameMonitor: Residual bytes not forming a frame after 20ms, discarded");
                }
            }
        }

        private static SerialFrame? BuildSerialFrame(byte[] data, string direction)
        {
            if (data.Length < 8) return null;
            if (data[0] != FrameHeader0 || data[1] != FrameHeader1) return null;

            var length = (ushort)((data[3] << 8) | data[2]);
            byte complementL = data[4];
            byte complementH = data[5];
            if (complementL != (byte)~data[2] || complementH != (byte)~data[3]) return null;

            var dataStart = 6;
            var crcStart = dataStart + length;
            var expectedTotalLength = crcStart + 2;
            if (data.Length != expectedTotalLength) return null;

            var frameData = new byte[length];
            Array.Copy(data, dataStart, frameData, 0, length);

            return new SerialFrame
            {
                Timestamp = DateTime.Now,
                Direction = direction,
                RawData = data,
                Data = frameData,
                Cmd = frameData.Length > 0 ? frameData[0] : (byte)0,
                Length = length,
                Crc = (ushort)((data[crcStart + 1] << 8) | data[crcStart])
            };
        }

        /// <summary>
        /// 收到指定指令后立即响应（0x45/0x16）
        /// </summary>
        private void TrySendAutoResponse(SerialFrame frame)
        {
            // 双串口监听模式下禁用自动响应
            if (!EnableAutoResponse) return;

            try
            {
                if (frame.Data == null || frame.Data.Length == 0)
                {
                    return;
                }

                if (frame.Cmd == 0x45)
                {
                    // 响应命令高bit7为1 => 0xC5，状态固定00，链接编号与收到的07 00一致
                    byte linkLow = frame.Data.Length > 2 ? frame.Data[1] : (byte)0x00;
                    byte linkHigh = frame.Data.Length > 2 ? frame.Data[2] : (byte)0x00;
                    var data = new byte[] { 0xC5, 0x00, linkLow, linkHigh };
                    var response = BuildProtocolFrame(data);
                    EnqueueAutoResponse(response, frame.Timestamp);
                }
                else if (frame.Cmd == 0x16)
                {
                    // 响应命令 0x96，状态固定 00
                    var data = new byte[] { 0x96, 0x00 };
                    var response = BuildProtocolFrame(data);
                    EnqueueAutoResponse(response, frame.Timestamp);
                }
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"SerialService.TrySendAutoResponse: Failed to send auto response | {ex}");
            }
        }

        /// <summary>
        /// 入队自动响应（每帧至少延时10ms再发送）
        /// </summary>
        private void EnqueueAutoResponse(byte[] response, DateTime receivedTime)
        {
            var dueUtc = receivedTime.Kind == DateTimeKind.Utc
                ? receivedTime.AddMilliseconds(AutoResponseDelayMs)
                : receivedTime.ToUniversalTime().AddMilliseconds(AutoResponseDelayMs);

            _autoResponseQueue.Enqueue(new AutoResponseItem
            {
                Response = response,
                DueUtc = dueUtc
            });
            _autoResponseSignal.Release();
        }

        private async Task ProcessAutoResponseQueueAsync()
        {
            var token = _autoResponseCts.Token;
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await _autoResponseSignal.WaitAsync(token).ConfigureAwait(false);

                    while (_autoResponseQueue.TryDequeue(out var item))
                    {
                        var nowUtc = DateTime.UtcNow;
                        if (item.DueUtc > nowUtc)
                        {
                            var delay = item.DueUtc - nowUtc;
                            await Task.Delay(delay, token).ConfigureAwait(false);
                        }

                        SendDataImmediate(item.Response);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    DebugLog.WriteLine($"SerialService.ProcessAutoResponseQueueAsync: Error | {ex}");
                }
            }
        }

        private sealed class AutoResponseItem
        {
            public byte[] Response { get; set; } = Array.Empty<byte>();
            public DateTime DueUtc { get; set; }
        }

        /// <summary>
        /// 生成协议帧（55 AA + 长度 + 反码 + 数据 + CRC16/Modbus）
        /// </summary>
        private static byte[] BuildProtocolFrame(byte[] data)
        {
            ushort length = (ushort)(data?.Length ?? 0);
            byte lengthL = (byte)(length & 0xFF);
            byte lengthH = (byte)((length >> 8) & 0xFF);
            byte compL = (byte)~lengthL;
            byte compH = (byte)~lengthH;

            ushort crc = ComputeCrc16Modbus(data ?? Array.Empty<byte>());
            byte crcL = (byte)(crc & 0xFF);
            byte crcH = (byte)((crc >> 8) & 0xFF);

            var frame = new byte[2 + 2 + 2 + length + 2];
            int idx = 0;
            frame[idx++] = 0x55;
            frame[idx++] = 0xAA;
            frame[idx++] = lengthL;
            frame[idx++] = lengthH;
            frame[idx++] = compL;
            frame[idx++] = compH;
            if (length > 0 && data != null)
            {
                Array.Copy(data, 0, frame, idx, length);
                idx += length;
            }
            frame[idx++] = crcL;
            frame[idx++] = crcH;
            return frame;
        }

        /// <summary>
        /// CRC16/Modbus 计算（低字节在前）
        /// </summary>
        private static ushort ComputeCrc16Modbus(byte[] data)
        {
            ushort crc = 0xFFFF;
            for (int i = 0; i < data.Length; i++)
            {
                crc ^= data[i];
                for (int j = 0; j < 8; j++)
                {
                    bool lsb = (crc & 0x0001) != 0;
                    crc >>= 1;
                    if (lsb)
                    {
                        crc ^= 0xA001;
                    }
                }
            }
            return crc;
        }

        /// <summary>
        /// 从接收缓冲中提取完整帧（校验长度与反码），不完整或错误帧直接丢弃
        /// </summary>
        private List<byte[]> ExtractCompleteFrames(List<byte> buffer)
        {
            var frames = new List<byte[]>();
            int index = 0;

            while (buffer.Count - index >= FrameHeaderLength)
            {
                if (buffer[index] != FrameHeader0 || buffer[index + 1] != FrameHeader1)
                {
                    index++;
                    continue;
                }

                int headerIndex = index;
                int minFrameSize = FrameHeaderLength + FrameLengthFieldSize + FrameLengthComplementSize + FrameCrcSize;
                if (buffer.Count - headerIndex < minFrameSize)
                {
                    break; // 等待更多数据
                }

                byte lengthL = buffer[headerIndex + 2];
                byte lengthH = buffer[headerIndex + 3];
                byte complementL = buffer[headerIndex + 4];
                byte complementH = buffer[headerIndex + 5];
                if (complementL != (byte)~lengthL || complementH != (byte)~lengthH)
                {
                    // 反码校验失败，跳过当前头字节继续找
                    index++;
                    continue;
                }

                int payloadLength = (lengthH << 8) | lengthL;
                int frameLength = FrameHeaderLength + FrameLengthFieldSize + FrameLengthComplementSize + payloadLength + FrameCrcSize;
                if (frameLength <= 0)
                {
                    index++;
                    continue;
                }

                if (buffer.Count - headerIndex < frameLength)
                {
                    break; // 等待更多数据
                }

                var frameBytes = buffer.GetRange(headerIndex, frameLength).ToArray();
                frames.Add(frameBytes);
                index = headerIndex + frameLength;
            }

            if (index > 0)
            {
                buffer.RemoveRange(0, index);
            }

            return frames;
        }

        public void Dispose()
        {
            DebugLog.WriteLine("SerialService.Dispose: Disposing serial service");
            _autoResponseCts.Cancel();
            _autoResponseCts.Dispose();
            _autoResponseSignal.Dispose();
            StopIdleFrameMonitor();
            DisconnectAsync().Wait();
            DebugLog.WriteLine("SerialService.Dispose: Serial service disposed");
        }
    }
}