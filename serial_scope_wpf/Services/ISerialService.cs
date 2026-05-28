using serial_scope_wpf.Models;
using System.IO.Ports;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 串口服务接口
    /// </summary>
    public interface ISerialService
    {
        /// <summary>
        /// 获取可用串口列表
        /// </summary>
        SerialPortInfo[] GetAvailablePorts();

        /// <summary>
        /// 连接串口
        /// </summary>
        Task<bool> ConnectAsync(string portName, int baudRate = 115200, Parity parity = Parity.None, int dataBits = 8, StopBits stopBits = StopBits.One);

        /// <summary>
        /// 断开串口连接
        /// </summary>
        Task<bool> DisconnectAsync();

        /// <summary>
        /// 发送数据
        /// </summary>
        Task<bool> SendDataAsync(byte[] data);

        /// <summary>
        /// 立即发送数据（同步写串口，用于快速响应）
        /// </summary>
        bool SendDataImmediate(byte[] data);

        /// <summary>
        /// 发送字符串数据
        /// </summary>
        Task<bool> SendStringAsync(string data);

        /// <summary>
        /// 获取连接状态
        /// </summary>
        bool IsConnected { get; }

        /// <summary>
        /// 是否启用自动响应（双串口监听模式下应禁用，默认启用）
        /// </summary>
        bool EnableAutoResponse { get; set; }

        /// <summary>
        /// 当前协议模式（Hex 二进制帧 或 AT 文本指令），影响数据分帧方式
        /// </summary>
        ProtocolMode CurrentProtocolMode { get; set; }

        /// <summary>
        /// 数据接收事件
        /// </summary>
        event EventHandler<SerialFrame>? DataReceived;

        /// <summary>
        /// 数据发送事件
        /// </summary>
        event EventHandler<SerialFrame>? DataSent;

        /// <summary>
        /// 连接状态改变事件
        /// </summary>
        event EventHandler<bool>? ConnectionStatusChanged;

        /// <summary>
        /// 串口错误事件（端口拔出、通信异常等）
        /// 参数为错误描述字符串
        /// </summary>
        event EventHandler<string>? ErrorOccurred;
    }
}