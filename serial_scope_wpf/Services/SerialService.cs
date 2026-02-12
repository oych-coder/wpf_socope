using System.IO.Ports;
using System.Management;
using serial_scope_wpf.Models;
using serial_scope_wpf.Infrastructure.Logging;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 串口服务实现
    /// </summary>
    public sealed class SerialService : ISerialService, IDisposable
    {
        private SerialPort? _serialPort;
        private readonly object _lock = new();

        public event EventHandler<byte[]>? DataReceived;
        public event EventHandler<byte[]>? DataSent;
        public event EventHandler<bool>? ConnectionStatusChanged;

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
                AppLogger.Info($"SerialService.ConnectAsync: Attempting to connect to port {portName} with {baudRate} baud, {parity}, {dataBits} data bits, {stopBits} stop bits");

                // 将串口连接操作移到后台线程，避免阻塞UI线程
                return await Task.Run(() =>
                {
                    lock (_lock)
                    {
                        if (_serialPort != null)
                        {
                            AppLogger.Info($"SerialService.ConnectAsync: Disposing existing serial port connection");
                            _serialPort.Dispose();
                        }

                        _serialPort = new SerialPort(portName, baudRate, parity, dataBits, stopBits)
                        {
                            ReadTimeout = 1000,
                            WriteTimeout = 1000
                        };

                        _serialPort.DataReceived += SerialPort_DataReceived;
                        _serialPort.Open();

                        AppLogger.Info($"SerialService.ConnectAsync: Successfully connected to {portName}");
                        ConnectionStatusChanged?.Invoke(this, true);
                        return true;
                    }
                });
            }
            catch (Exception ex)
            {
                AppLogger.Error($"SerialService.ConnectAsync: Failed to connect to port {portName}", ex);
                return false;
            }
        }

        /// <summary>断开串口连接</summary>
        public async Task<bool> DisconnectAsync()
        {
            try
            {
                AppLogger.Info($"SerialService.DisconnectAsync: Attempting to disconnect from serial port");

                // 将串口断开操作移到后台线程，避免阻塞UI线程
                return await Task.Run(() =>
                {
                    lock (_lock)
                    {
                        if (_serialPort != null)
                        {
                            AppLogger.Info($"SerialService.DisconnectAsync: Disconnecting from port {_serialPort.PortName}");
                            _serialPort.DataReceived -= SerialPort_DataReceived;
                            _serialPort.Close();
                            _serialPort.Dispose();
                            _serialPort = null;

                            AppLogger.Info($"SerialService.DisconnectAsync: Successfully disconnected");
                            ConnectionStatusChanged?.Invoke(this, false);
                        }
                        else
                        {
                            AppLogger.Warn($"SerialService.DisconnectAsync: No active serial port connection to disconnect");
                        }
                        return true;
                    }
                });
            }
            catch (Exception ex)
            {
                AppLogger.Error($"SerialService.DisconnectAsync: Failed to disconnect from serial port", ex);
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
                            AppLogger.Warn($"SerialService.SendDataAsync: Serial port not connected. Port: {_serialPort?.PortName ?? "null"}, IsOpen: {_serialPort?.IsOpen ?? false}");
                            return false;
                        }

                        AppLogger.Info($"SerialService.SendDataAsync: Sending {data.Length} bytes: {BitConverter.ToString(data)}");
                        _serialPort.Write(data, 0, data.Length);
                        DataSent?.Invoke(this, data);
                        AppLogger.Info($"SerialService.SendDataAsync: Successfully sent {data.Length} bytes");
                        return true;
                    }
                });
            }
            catch (Exception ex)
            {
                AppLogger.Error($"SerialService.SendDataAsync: Failed to send data", ex);
                return false;
            }
        }

        /// <summary>发送字符串数据</summary>
        public async Task<bool> SendStringAsync(string data)
        {
            try
            {
                AppLogger.Info($"SerialService.SendStringAsync: Sending string data ({data.Length} chars): '{data}'");
                var bytes = System.Text.Encoding.ASCII.GetBytes(data);
                var result = await SendDataAsync(bytes);
                if (result)
                {
                    AppLogger.Info($"SerialService.SendStringAsync: Successfully sent string data");
                }
                else
                {
                    AppLogger.Warn($"SerialService.SendStringAsync: Failed to send string data");
                }
                return result;
            }
            catch (Exception ex)
            {
                AppLogger.Error($"SerialService.SendStringAsync: Exception occurred while sending string data", ex);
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
                lock (_lock)
                {
                    if (_serialPort == null || !_serialPort.IsOpen)
                    {
                        AppLogger.Warn($"SerialService.SerialPort_DataReceived: Serial port not available or not open");
                        return;
                    }

                    var bytesToRead = _serialPort.BytesToRead;
                    if (bytesToRead > 0)
                    {
                        var buffer = new byte[bytesToRead];
                        _serialPort.Read(buffer, 0, bytesToRead);
                        AppLogger.Info($"SerialService.SerialPort_DataReceived: Read {buffer.Length} bytes from {_serialPort.PortName}: {BitConverter.ToString(buffer)}");
                        DataReceived?.Invoke(this, buffer);
                    }
                    else
                    {
                        AppLogger.Warn($"SerialService.SerialPort_DataReceived: DataReceived event triggered but no bytes to read");
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error($"SerialService.SerialPort_DataReceived: Exception occurred while reading serial data", ex);
                // 忽略读取错误，但记录异常
            }
        }

        public void Dispose()
        {
            AppLogger.Info($"SerialService.Dispose: Disposing serial service");
            DisconnectAsync().Wait();
            AppLogger.Info($"SerialService.Dispose: Serial service disposed");
        }
    }
}