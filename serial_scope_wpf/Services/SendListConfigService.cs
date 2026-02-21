using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using serial_scope_wpf.Infrastructure.Logging;
using serial_scope_wpf.Models;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 发送列表配置服务实现
    /// </summary>
    public sealed class SendListConfigService : ISendListConfigService
    {
        private readonly string _configFilePath;
        private readonly SemaphoreSlim _ioLock = new(1, 1);

        public SendListConfigService()
        {
            _configFilePath = ResolveConfigFilePath();
        }

        public string ConfigFilePath => _configFilePath;

        public async Task<IReadOnlyList<DbcSendFrameConfig>> LoadDbcSendFramesAsync()
        {
            var root = await LoadRootAsync().ConfigureAwait(false);
            return root?.DbcSendFrames ?? new List<DbcSendFrameConfig>();
        }

        public async Task<IReadOnlyList<RawSendItemConfig>> LoadRawSendItemsAsync()
        {
            var root = await LoadRootAsync().ConfigureAwait(false);
            return root?.RawSendItems ?? new List<RawSendItemConfig>();
        }

        public async Task SaveDbcSendFramesAsync(IEnumerable<DbcSendFrameConfig> frames)
        {
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                var root = await LoadRootInternalAsync().ConfigureAwait(false) ?? new SendListConfigRoot();
                root.DbcSendFrames = new List<DbcSendFrameConfig>(frames);
                await SaveRootInternalAsync(root).ConfigureAwait(false);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        public async Task SaveRawSendItemsAsync(IEnumerable<RawSendItemConfig> items)
        {
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                var root = await LoadRootInternalAsync().ConfigureAwait(false) ?? new SendListConfigRoot();
                root.RawSendItems = new List<RawSendItemConfig>(items);
                await SaveRootInternalAsync(root).ConfigureAwait(false);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private async Task<SendListConfigRoot?> LoadRootAsync()
        {
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                return await LoadRootInternalAsync().ConfigureAwait(false);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private async Task<SendListConfigRoot?> LoadRootInternalAsync()
        {
            try
            {
                if (!File.Exists(_configFilePath))
                {
                    return new SendListConfigRoot();
                }

                var json = await File.ReadAllTextAsync(_configFilePath).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return new SendListConfigRoot();
                }

                var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                return JsonSerializer.Deserialize<SendListConfigRoot>(json, opts) ?? new SendListConfigRoot();
            }
            catch (Exception ex)
            {
                AppLogger.Error("SendListConfigService.LoadRootInternalAsync: Failed to load config", ex);
                return new SendListConfigRoot();
            }
        }

        private async Task SaveRootInternalAsync(SendListConfigRoot root)
        {
            try
            {
                var dir = Path.GetDirectoryName(_configFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var opts = new JsonSerializerOptions
                {
                    WriteIndented = true,
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                };
                var json = JsonSerializer.Serialize(root, opts);
                await File.WriteAllTextAsync(_configFilePath, json).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                AppLogger.Error("SendListConfigService.SaveRootInternalAsync: Failed to save config", ex);
            }
        }

        private static string ResolveConfigFilePath()
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            var externalAtExe = Path.Combine(baseDir, "External");
            if (Directory.Exists(externalAtExe))
            {
                return Path.Combine(externalAtExe, "send_list_config.json");
            }

            var candidate = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(baseDir)));
            var root = string.IsNullOrEmpty(candidate) ? AppDomain.CurrentDomain.BaseDirectory : candidate;
            return Path.Combine(root, "External", "send_list_config.json");
        }
    }
}
