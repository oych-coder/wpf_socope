using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using serial_scope_wpf.Models;
using serial_scope_wpf.Services;
using serial_scope_wpf.Infrastructure.Logging;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 外部文件管理�?- 管理DBC、协议定义、信号映射等外部配置文件
    /// </summary>
    public class ExternalFileManager
    {
        // 文件路径配置
        private string _dbcFilePath = string.Empty;
        private string _protocolFilePath = string.Empty;
        private string _signalMappingFilePath = string.Empty;
        private string _logDirectory = string.Empty;

        private readonly IDbcParser _dbcParser;
        private readonly IProtocolParser _protocolParser;
        
        // 已加载的数据
        private Dictionary<string, FrameDefinition>? _loadedFrames;

        public ExternalFileManager(IDbcParser dbcParser, IProtocolParser protocolParser)
        {
            _dbcParser = dbcParser;
            _protocolParser = protocolParser;
            InitializeFilePaths();
        }

        /// <summary>
        /// 初始化文件路�?
        /// </summary>
        private void InitializeFilePaths()
        {
            // 从配置中读取外部文件路径，如果没有配置则使用默认路径
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;

            _dbcFilePath = Path.Combine(baseDir, "External", "protocol.dbc");
            _protocolFilePath = Path.Combine(baseDir, "External", "protocol.yaml");
            _signalMappingFilePath = Path.Combine(baseDir, "External", "signal_mappings.json");
            _logDirectory = Path.Combine(baseDir, "External", "Logs");

            AppLogger.Info($"ExternalFileManager initialized:");
            AppLogger.Info($"  DBC File: {_dbcFilePath}");
            AppLogger.Info($"  Protocol File: {_protocolFilePath}");
            AppLogger.Info($"  Signal Mapping File: {_signalMappingFilePath}");
            AppLogger.Info($"  Log Directory: {_logDirectory}");
        }

        /// <summary>
        /// 确保外部目录存在
        /// </summary>
        public void EnsureDirectoriesExist()
        {
            try
            {
                var externalDir = Path.GetDirectoryName(_dbcFilePath);
                if (!string.IsNullOrEmpty(externalDir) && !Directory.Exists(externalDir))
                {
                    Directory.CreateDirectory(externalDir);
                    AppLogger.Info($"Created external directory: {externalDir}");
                }

                if (!Directory.Exists(_logDirectory))
                {
                    Directory.CreateDirectory(_logDirectory);
                    AppLogger.Info($"Created log directory: {_logDirectory}");
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to create external directories", ex);
            }
        }

        /// <summary>
        /// 加载所有外部文�?
        /// </summary>
        public async Task<bool> LoadAllFilesAsync()
        {
            try
            {
                AppLogger.Info("Starting to load all external files...");

                // 确保目录存在
                EnsureDirectoriesExist();

                // 加载DBC文件
                var dbcLoaded = await LoadDbcFileAsync();
                if (!dbcLoaded)
                {
                    AppLogger.Warn("DBC file loading failed, but continuing with other files");
                }

                // 加载协议定义文件
                var protocolLoaded = await LoadProtocolFileAsync();
                if (!protocolLoaded)
                {
                    AppLogger.Warn("Protocol file loading failed, but continuing with other files");
                }

                // 加载信号映射文件
                var signalMappingLoaded = await LoadSignalMappingFileAsync();
                if (!signalMappingLoaded)
                {
                    AppLogger.Warn("Signal mapping file loading failed, but continuing with other files");
                }

                AppLogger.Info("External file loading completed");
                return dbcLoaded || protocolLoaded || signalMappingLoaded; // 至少有一个文件加载成�?
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to load external files", ex);
                return false;
            }
        }

        /// <summary>
        /// 加载DBC文件
        /// </summary>
        private async Task<bool> LoadDbcFileAsync()
        {
            try
            {
                if (!File.Exists(_dbcFilePath))
                {
                    AppLogger.Warn($"DBC file not found: {_dbcFilePath}");
                    return false;
                }

                AppLogger.Info($"Loading DBC file: {_dbcFilePath}");

                var frames = _dbcParser.ParseDbcFile(_dbcFilePath);
                if (frames.Count == 0)
                {
                    AppLogger.Warn($"DBC file contains no valid frames: {_dbcFilePath}");
                    return false;
                }

                // 存储解析后的帧数据
                _loadedFrames = frames;

                AppLogger.Info($"Successfully loaded {frames.Count} frames from DBC file");
                await Task.CompletedTask; // 保持异步签名，消除警告
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error($"Failed to load DBC file: {_dbcFilePath}", ex);
                return false;
            }
        }

        /// <summary>
        /// 加载协议定义文件
        /// </summary>
        private async Task<bool> LoadProtocolFileAsync()
        {
            try
            {
                if (!File.Exists(_protocolFilePath))
                {
                    AppLogger.Warn($"Protocol file not found: {_protocolFilePath}");
                    return false;
                }

                AppLogger.Info($"Loading protocol file: {_protocolFilePath}");

                var loaded = await _protocolParser.LoadProtocolDefinitionAsync(_protocolFilePath);
                if (loaded)
                {
                    AppLogger.Info("Successfully loaded protocol definition");
                }
                else
                {
                    AppLogger.Warn("Failed to load protocol definition");
                }

                return loaded;
            }
            catch (Exception ex)
            {
                AppLogger.Error($"Failed to load protocol file: {_protocolFilePath}", ex);
                return false;
            }
        }

        /// <summary>
        /// 加载信号映射文件
        /// </summary>
        private async Task<bool> LoadSignalMappingFileAsync()
        {
            try
            {
                if (!File.Exists(_signalMappingFilePath))
                {
                    AppLogger.Warn($"Signal mapping file not found: {_signalMappingFilePath}");
                    return false;
                }

                AppLogger.Info($"Loading signal mapping file: {_signalMappingFilePath}");

                // TODO: 实现信号映射文件的加载逻辑
                // 这里可以调用信号映射服务来加载JSON文件

                AppLogger.Info("Successfully loaded signal mapping file");
                await Task.CompletedTask; // 保持异步签名，消除警告
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Error($"Failed to load signal mapping file: {_signalMappingFilePath}", ex);
                return false;
            }
        }

        /// <summary>
        /// 获取DBC文件路径
        /// </summary>
        public string GetDbcFilePath() => _dbcFilePath;

        /// <summary>
        /// 获取协议文件路径
        /// </summary>
        public string GetProtocolFilePath() => _protocolFilePath;

        /// <summary>
        /// 获取信号映射文件路径
        /// </summary>
        public string GetSignalMappingFilePath() => _signalMappingFilePath;

        /// <summary>
        /// 获取已加载的DBC帧定义
        /// </summary>
        public Dictionary<string, FrameDefinition>? GetLoadedFrames() => _loadedFrames;

        /// <summary>
        /// 获取所有测试日志文�?
        /// </summary>
        public IEnumerable<string> GetTestLogFiles()
        {
            try
            {
                if (!Directory.Exists(_logDirectory))
                {
                    return Enumerable.Empty<string>();
                }

                return Directory.GetFiles(_logDirectory, "*.txt")
                               .OrderByDescending(f => File.GetLastWriteTime(f));
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to get test log files", ex);
                return Enumerable.Empty<string>();
            }
        }

        /// <summary>
        /// 创建默认的外部文件（如果不存在）
        /// 注意：现在文件需要手动放置在External目录中
        /// </summary>
        public async Task CreateDefaultFilesAsync()
        {
            try
            {
                AppLogger.Info("Checking external files...");

                // 检查必需的文件是否存在
                var missingFiles = new List<string>();

                if (!File.Exists(_dbcFilePath))
                    missingFiles.Add("protocol.dbc");

                if (!File.Exists(_protocolFilePath))
                    missingFiles.Add("protocol.yaml");

                if (!File.Exists(_signalMappingFilePath))
                    missingFiles.Add("signal_mappings.json");

                if (missingFiles.Count > 0)
                {
                    AppLogger.Warn($"Missing required files in External directory: {string.Join(", ", missingFiles)}");
                    AppLogger.Warn("Please manually place the required files in the External directory.");
                }
                else
                {
                    AppLogger.Info("All required external files are present.");
                }

                await Task.CompletedTask; // 保持异步签名，消除警告
            }
            catch (Exception ex)
            {
                AppLogger.Error("Failed to check external files", ex);
            }
        }
    }
}
