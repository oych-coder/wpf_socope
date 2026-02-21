// See https://aka.ms/new-console-template for more information
using System;
using System.IO.Ports;

class Program
{
    static void Main()
    {
        DebugLog.WriteLine("串口发送测试程序 - 发送到COM15");

        using (var serialPort = new SerialPort("COM15", 115200, Parity.None, 8, StopBits.One))
        {
            try
            {
                serialPort.Open();
                DebugLog.WriteLine("串口COM15已打开");

                // 发送测试数据
                byte[] testData = new byte[] { 0xAA, 0x55, 0x01, 0x02, 0x03 };
                serialPort.Write(testData, 0, testData.Length);
                DebugLog.WriteLine($"已发送数据: {BitConverter.ToString(testData)}");

                // 等待一下
                System.Threading.Thread.Sleep(1000);

                DebugLog.WriteLine("测试完成");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"错误: {ex.Message}");
            }
        }
    }
}
