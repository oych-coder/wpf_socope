using System;
using System.Diagnostics;

namespace serial_scope_wpf.Helpers
{
    /// <summary>
    /// 轻量级调试日志输出工具
    /// </summary>
    public static class DebugLog
    {
        /// <summary>
        /// 调试日志输出
        /// </summary>
        public static void WriteLine(string message)
        {
                Debug.WriteLine(message);
        }
    }
}
