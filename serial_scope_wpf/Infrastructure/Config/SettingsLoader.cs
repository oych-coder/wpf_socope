using System;
using System.IO;
using System.Text.Json;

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
    }
}
