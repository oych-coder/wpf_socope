using System;
using System.IO;
using System.Text.Json;
using serial_scope_wpf.Helpers;

namespace serial_scope_wpf.Infrastructure.Config
{
    public static class SettingsLoader
    {
        public static AppSettings Load(string baseDirectory)
        {
            var path = Path.Combine(baseDirectory, "appsettings.json");
            if (!File.Exists(path))
            {
                return new AppSettings();
            }

            try
            {
                var json = File.ReadAllText(path);
                var settings = JsonSerializer.Deserialize<AppSettings>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                return settings ?? new AppSettings();
            }
            catch
            {
                return new AppSettings();
            }
        }

        public static void Save(string baseDirectory, AppSettings settings)
        {
            var path = Path.Combine(baseDirectory, "appsettings.json");

            try
            {
                var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions
                {
                    WriteIndented = true
                });

                File.WriteAllText(path, json);
            }
            catch (Exception ex)
            {
                // 记录错误但不抛出异常，避免影响应用运行
                DebugLog.WriteLine($"保存配置文件失败: {ex.Message}");
            }
        }
    }
}
