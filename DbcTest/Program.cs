using System;
using System.IO;
using serial_scope_wpf.Services;

namespace DbcTest
{
    class Program
    {
        static void Main(string[] args)
        {
            Console.WriteLine("DBC文件解析测试");
            Console.WriteLine("================");

            var dbcFilePath = @"d:\Project\DIY_Project\02_serialOscilloscope\serial_scope\serial_scope_wpf\External\protocol.dbc";

            if (!File.Exists(dbcFilePath))
            {
                Console.WriteLine($"DBC文件不存在: {dbcFilePath}");
                return;
            }

            try
            {
                var dbcParser = new DbcParser();
                var frames = dbcParser.ParseDbcFile(dbcFilePath);

                Console.WriteLine($"成功解析DBC文件: {dbcFilePath}");
                Console.WriteLine($"找到 {frames.Count} 个帧定义:");
                Console.WriteLine();

                foreach (var kvp in frames)
                {
                    var frame = kvp.Value;
                    Console.WriteLine($"帧名: {frame.Name}");
                    Console.WriteLine($"  ID: 0x{frame.IdHex} ({frame.Id})");
                    Console.WriteLine($"  DLC: {frame.Dlc}");
                    Console.WriteLine($"  信号数量: {frame.Signals.Count}");
                    Console.WriteLine($"  描述: {frame.Comment}");

                    if (frame.Signals.Count > 0)
                    {
                        Console.WriteLine("  信号列表:");
                        foreach (var signal in frame.Signals)
                        {
                            Console.WriteLine($"    - {signal.Name}: {signal.StartBit}|{signal.Length}@{signal.Endianness} ({signal.Scale},{signal.Offset}) [{signal.Min}|{signal.Max}] {signal.Unit}");
                        }
                    }
                    Console.WriteLine();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"解析DBC文件时出错: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
            }
        }
    }
}