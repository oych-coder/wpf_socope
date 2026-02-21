using System;

class SignalConversionTest
{
    static void Main()
    {
        DebugLog.WriteLine("=== 信号转换测试 ===");

        try
        {
            // 测试8位有符号信号的转换逻辑
            int signalLength = 8;
            int physicalValue = -50;

            // 模拟OnSignalActualValueChanged中的逻辑
            int rawValue = physicalValue; // 假设scale=1, offset=0

            // 对于有符号数
            int maxValue = (1 << signalLength) - 1;  // 255
            int minValue = -(1 << (signalLength - 1)); // -128

            DebugLog.WriteLine($"原始rawValue: {rawValue}");
            DebugLog.WriteLine($"maxValue: {maxValue}, minValue: {minValue}");

            // 确保在范围内
            if (rawValue > maxValue) rawValue = maxValue;
            if (rawValue < minValue) rawValue = minValue;

            DebugLog.WriteLine($"范围检查后rawValue: {rawValue}");

            // 转换为无符号表示
            rawValue &= ((1 << signalLength) - 1);
            DebugLog.WriteLine($"无符号转换后rawValue: {rawValue}");

            // 显示十六进制
            string rawHex = rawValue.ToString("X2");
            DebugLog.WriteLine($"RawHex: {rawHex}");

            // 测试反向转换（OnSignalRawHexChanged中的逻辑）
            DebugLog.WriteLine("\n--- 反向转换测试 ---");
            int parsedValue = Convert.ToInt32(rawHex, 16);
            DebugLog.WriteLine($"从Hex解析的值: {parsedValue}");

            // 检查是否需要符号扩展
            if ((parsedValue & (1 << (signalLength - 1))) != 0)
            {
                parsedValue |= ~((1 << signalLength) - 1);
                DebugLog.WriteLine($"符号扩展后: {parsedValue}");
            }

            DebugLog.WriteLine($"最终物理值: {parsedValue}");

            DebugLog.WriteLine("✓ 信号转换测试完成");
        }
        catch (Exception ex)
        {
            DebugLog.WriteLine($"信号转换测试出错: {ex.Message}");
            DebugLog.WriteLine(ex.StackTrace);
        }

        DebugLog.WriteLine("\n按任意键退出...");
        Console.ReadKey();
    }
}