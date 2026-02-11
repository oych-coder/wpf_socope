using System.IO.Ports;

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
        public event EventHandler<bool>? ConnectionStatusChanged;

        /// <summary>获取可用串口列表</summary>
        public string[] GetAvailablePorts()
        {
            return SerialPort.GetPortNames();
        }

        /// <summary>连接串口</summary>
        public async Task<bool> ConnectAsync(string portName, int baudRate = 115200, Parity parity = Parity.None, int dataBits = 8, StopBits stopBits = StopBits.One)
        {
            try
            {
                lock (_lock)
                {
                    if (_serialPort != null)
                    {
                        _serialPort.Dispose();
                    }

                    _serialPort = new SerialPort(portName, baudRate, parity, dataBits, stopBits)
                    {
                        ReadTimeout = 1000,
                        WriteTimeout = 1000
                    };

                    _serialPort.DataReceived += SerialPort_DataReceived;
                    _serialPort.Open();

                    ConnectionStatusChanged?.Invoke(this, true);
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>断开串口连接</summary>
        public async Task<bool> DisconnectAsync()
        {
            try
            {
                lock (_lock)
                {
                    if (_serialPort != null)
                    {
                        _serialPort.DataReceived -= SerialPort_DataReceived;
                        _serialPort.Close();
                        _serialPort.Dispose();
                        _serialPort = null;

                        ConnectionStatusChanged?.Invoke(this, false);
                    }
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>发送数据</summary>
        public async Task<bool> SendDataAsync(byte[] data)
        {
            try
            {
                lock (_lock)
                {
                    if (_serialPort == null || !_serialPort.IsOpen)
                        return false;

                    _serialPort.Write(data, 0, data.Length);
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>发送字符串数据</summary>
        public async Task<bool> SendStringAsync(string data)
        {
            try
            {
                var bytes = System.Text.Encoding.ASCII.GetBytes(data);
                return await SendDataAsync(bytes);
            }
            catch (Exception)
            {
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
                        return;

                    var bytesToRead = _serialPort.BytesToRead;
                    if (bytesToRead > 0)
                    {
                        var buffer = new byte[bytesToRead];
                        _serialPort.Read(buffer, 0, bytesToRead);
                        DataReceived?.Invoke(this, buffer);
                    }
                }
            }
            catch (Exception)
            {
                // 忽略读取错误
            }
        }

        public void Dispose()
        {
            DisconnectAsync().Wait();
        }
    }
}