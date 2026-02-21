using System;
using System.Diagnostics;

namespace serial_scope_wpf.Helpers
{
    /// <summary>
    /// 轻量级调试日志输出工具
    /// - 通过编译符号 SERIALSCOPE_DEBUG_LOG 控制是否输出
    /// - 未定义宏时，调用会在编译期被移除，零运行时开销
    /// </summary>
    public static class DebugLog
    {
        /// <summary>
        /// 调试日志输出（需要定义 SERIALSCOPE_DEBUG_LOG 宏才生效）
        /// </summary>
        [Conditional("SERIALSCOPE_DEBUG_LOG")]
        public static void WriteLine(string message)
        {
            //DebugLog.WriteLine(message);
            Debug.WriteLine(message);
        }
    }
}
