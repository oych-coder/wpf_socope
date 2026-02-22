using System;
using System.Diagnostics;
using System.IO;
using serial_scope_wpf.Helpers;

namespace serial_scope_wpf.Infrastructure.Logging
{
    public static class AppLogger
    {
        private static readonly object Sync = new object();
        private static string _logDirectory = string.Empty;
        private static string _logFilePath = string.Empty;
        private static int _maxFileSizeMb = 10;

        public static void Initialize(string logDirectory, int maxFileSizeMb)
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _logDirectory = Path.Combine(baseDir, logDirectory);
            Directory.CreateDirectory(_logDirectory);
            _maxFileSizeMb = Math.Max(1, maxFileSizeMb);
            UpdateLogFilePath();
        }

        public static void Info(string message)
        {
            Write("INFO", message);
        }

        public static void Warn(string message)
        {
            Write("WARN", message);
        }

        public static void Error(string message, Exception? ex = null)
        {
            var full = ex == null ? message : $"{message} | {ex}";
            Write("ERROR", full);
        }

        private static void Write(string level, string message)
        {
            // if (string.IsNullOrWhiteSpace(_logFilePath))
            // {
            //     return;
            // }

            // var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}";
            // lock (Sync)
            // {
            //     RotateIfNeeded();
            //     File.AppendAllLines(_logFilePath, new[] { line });
            // }

            // // 使用统一的调试日志开关控制输出到 VS Output
            // DebugLog.WriteLine(line);
        }

        private static void UpdateLogFilePath()
        {
            var fileName = $"app_{DateTime.Now:yyyyMMdd_HHmmss}.log";
            _logFilePath = Path.Combine(_logDirectory, fileName);
        }

        private static void RotateIfNeeded()
        {
            // UpdateLogFilePath();
            // if (!File.Exists(_logFilePath))
            // {
            //     return;
            // }

            // var info = new FileInfo(_logFilePath);
            // if (info.Length < _maxFileSizeMb * 1024L * 1024L)
            // {
            //     return;
            // }

            // var index = 1;
            // string rotated;
            // do
            // {
            //     rotated = Path.Combine(_logDirectory, $"app_{DateTime.Now:yyyyMMdd_HHmmss}.log");
            //     index++;
            // }
            // while (File.Exists(rotated));

            // File.Move(_logFilePath, rotated);
        }
    }
}
