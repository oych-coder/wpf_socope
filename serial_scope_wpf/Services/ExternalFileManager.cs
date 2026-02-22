using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using serial_scope_wpf.Models;
using serial_scope_wpf.Services;
using serial_scope_wpf.Helpers;

namespace serial_scope_wpf.Services
{
    /// <summary>
    /// 外部文件管理器 - 管理DBC、协议定义、信号映射等外部配置文件
    /// </summary>
    public class ExternalFileManager
    {
        // 文件路径配置
        private string _dbcFilePath = string.Empty;
        private string _protocolFilePath = string.Empty;
        private string _signalMappingFilePath = string.Empty;
        private string _logDirectory = string.Empty;
        private string _configDirectory = string.Empty; // 当前配置目录

        private readonly IDbcParser _dbcParser;
        private readonly IProtocolParser _protocolParser;
        private SignalMappingService? _signalMappingService;
        
        // 已加载的数据
        private Dictionary<string, FrameDefinition>? _loadedFrames;

        public ExternalFileManager(IDbcParser dbcParser, IProtocolParser protocolParser)
        {
            _dbcParser = dbcParser;
            _protocolParser = protocolParser;
            InitializeFilePaths();
        }

        /// <summary>
        /// 绑定信号映射服务，用于在配置重载时同步刷新映射数据
        /// </summary>
        public void SetSignalMappingService(SignalMappingService signalMappingService)
        {
            _signalMappingService = signalMappingService;
        }

        /// <summary>
        /// 初始化文件路径
        /// </summary>
        private void InitializeFilePaths()
        {
            // 如果没有设置配置目录，使用默认路径
            if (string.IsNullOrEmpty(_configDirectory))
            {
                var baseDir = ResolveProjectRootDirectory();
                _configDirectory = Path.Combine(baseDir, "External");
            }

            // 智能发现配置文件
            DiscoverConfigFiles();

            DebugLog.WriteLine("ExternalFileManager initialized:");
            DebugLog.WriteLine($"  Config Directory: {_configDirectory}");
            DebugLog.WriteLine($"  DBC File: {_dbcFilePath}");
            DebugLog.WriteLine($"  Protocol File: {_protocolFilePath}");
            DebugLog.WriteLine($"  Signal Mapping File: {_signalMappingFilePath}");
            DebugLog.WriteLine($"  Log Directory: {_logDirectory}");
        }

        /// <summary>
        /// 智能发现配置文件
        /// </summary>
        private void DiscoverConfigFiles()
        {
            try
            {
                // 1. 寻找DBC文件
                var dbcFiles = Directory.GetFiles(_configDirectory, "*.dbc");
                _dbcFilePath = dbcFiles.Length > 0 ? dbcFiles[0] : Path.Combine(_configDirectory, "protocol.dbc");

                // 2. 寻找协议文件 (yaml)
                var yamlFiles = Directory.GetFiles(_configDirectory, "*.yaml");
                if (yamlFiles.Length > 0)
                {
                    _protocolFilePath = yamlFiles[0];
                }
                else
                {
                    // 尝试查找protocol.yaml
                    var defaultProtocolPath = Path.Combine(_configDirectory, "protocol.yaml");
                    _protocolFilePath = File.Exists(defaultProtocolPath) ? defaultProtocolPath : string.Empty;
                }

                // 3. 寻找信号映射文件 (json)
                var jsonFiles = Directory.GetFiles(_configDirectory, "*.json");
                if (jsonFiles.Length > 0)
                {
                    _signalMappingFilePath = jsonFiles[0];
                }
                else
                {
                    // 尝试查找signal_mappings.json
                    var defaultMappingPath = Path.Combine(_configDirectory, "signal_mappings.json");
                    _signalMappingFilePath = File.Exists(defaultMappingPath) ? defaultMappingPath : string.Empty;
                }

                // 4. 设置日志目录
                _logDirectory = Path.Combine(_configDirectory, "replayLogs");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"Failed to discover config files in {_configDirectory} | {ex}");
                // 发生错误时使用默认路径
                FallbackToDefaultPaths();
            }
        }

        /// <summary>
        /// 回退到默认路径
        /// </summary>
        private void FallbackToDefaultPaths()
        {
            var baseDir = ResolveProjectRootDirectory();
            _dbcFilePath = Path.Combine(baseDir, "External", "protocol.dbc");
            _protocolFilePath = Path.Combine(baseDir, "External", "protocol.yaml");
            _signalMappingFilePath = Path.Combine(baseDir, "External", "signal_mappings.json");
            _logDirectory = Path.Combine(baseDir, "External", "replayLogs");
        }

        private static string ResolveProjectRootDirectory()
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            var externalAtExe = Path.Combine(baseDir, "External");
            if (Directory.Exists(externalAtExe))
            {
                return baseDir;
            }

            var candidate = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(baseDir)));
            return string.IsNullOrEmpty(candidate) ? AppDomain.CurrentDomain.BaseDirectory : candidate;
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
                    DebugLog.WriteLine($"Created external directory: {externalDir}");
                }

                if (!Directory.Exists(_logDirectory))
                {
                    Directory.CreateDirectory(_logDirectory);
                    DebugLog.WriteLine($"Created log directory: {_logDirectory}");
                }
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"Failed to create external directories | {ex}");
            }
        }

        /// <summary>
        /// 加载所有外部文�?
        /// </summary>
        public async Task<bool> LoadAllFilesAsync()
        {
            try
            {
                DebugLog.WriteLine("Starting to load all external files...");

                // 确保目录存在
                EnsureDirectoriesExist();

                // 加载DBC文件
                var dbcLoaded = await LoadDbcFileAsync();
                if (!dbcLoaded)
                {
                    DebugLog.WriteLine("DBC file loading failed, but continuing with other files");
                }

                // 加载协议定义文件
                var protocolLoaded = await LoadProtocolFileAsync();
                if (!protocolLoaded)
                {
                    DebugLog.WriteLine("Protocol file loading failed, but continuing with other files");
                }

                // 加载信号映射文件
                var signalMappingLoaded = await LoadSignalMappingFileAsync();
                if (!signalMappingLoaded)
                {
                    DebugLog.WriteLine("Signal mapping file loading failed, but continuing with other files");
                }

                DebugLog.WriteLine("External file loading completed");
                return dbcLoaded || protocolLoaded || signalMappingLoaded; // 至少有一个文件加载成�?
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"Failed to load external files | {ex}");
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
                    DebugLog.WriteLine($"DBC file not found: {_dbcFilePath}");
                    return false;
                }

                DebugLog.WriteLine($"Loading DBC file: {_dbcFilePath}");

                var frames = _dbcParser.ParseDbcFile(_dbcFilePath);
                if (frames.Count == 0)
                {
                    DebugLog.WriteLine($"DBC file contains no valid frames: {_dbcFilePath}");
                    return false;
                }

                // 存储解析后的帧数据
                _loadedFrames = frames;

                DebugLog.WriteLine($"Successfully loaded {frames.Count} frames from DBC file");
                await Task.CompletedTask; // 保持异步签名，消除警告
                return true;
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"Failed to load DBC file: {_dbcFilePath} | {ex}");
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
                    DebugLog.WriteLine($"Protocol file not found: {_protocolFilePath}");
                    return false;
                }

                DebugLog.WriteLine($"Loading protocol file: {_protocolFilePath}");

                var loaded = await _protocolParser.LoadProtocolDefinitionAsync(_protocolFilePath);
                if (loaded)
                {
                    DebugLog.WriteLine("Successfully loaded protocol definition");
                }
                else
                {
                    DebugLog.WriteLine("Failed to load protocol definition");
                }

                return loaded;
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"Failed to load protocol file: {_protocolFilePath} | {ex}");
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
                    DebugLog.WriteLine($"Signal mapping file not found: {_signalMappingFilePath}");
                    return false;
                }

                DebugLog.WriteLine($"Loading signal mapping file: {_signalMappingFilePath}");

                if (_signalMappingService != null)
                {
                    var loaded = _signalMappingService.Reload(_signalMappingFilePath);
                    if (!loaded)
                    {
                        DebugLog.WriteLine($"Signal mapping service failed to reload: {_signalMappingFilePath}");
                        return false;
                    }
                }
                else
                {
                    DebugLog.WriteLine("SignalMappingService is not bound, only path validation executed.");
                }

                DebugLog.WriteLine("Successfully loaded signal mapping file");
                await Task.CompletedTask; // 保持异步签名，消除警告
                return true;
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"Failed to load signal mapping file: {_signalMappingFilePath} | {ex}");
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
                DebugLog.WriteLine($"Failed to get test log files | {ex}");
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
                DebugLog.WriteLine("Checking external files...");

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
                    DebugLog.WriteLine($"Missing required files in External directory: {string.Join(", ", missingFiles)}");
                    DebugLog.WriteLine("Please manually place the required files in the External directory.");
                }
                else
                {
                    DebugLog.WriteLine("All required external files are present.");
                }

                await Task.CompletedTask; // 保持异步签名，消除警告
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"Failed to check external files | {ex}");
            }
        }

        /// <summary>
        /// 设置配置目录
        /// </summary>
        public void SetConfigDirectory(string directoryPath)
        {
            if (string.IsNullOrEmpty(directoryPath) || !Directory.Exists(directoryPath))
            {
                DebugLog.WriteLine($"Invalid config directory: {directoryPath}");
                return;
            }

            _configDirectory = directoryPath;
            DebugLog.WriteLine($"Config directory set to: {_configDirectory}");

            // 重新发现配置文件
            DiscoverConfigFiles();
        }

        /// <summary>
        /// 重新加载所有文件
        /// </summary>
        public async Task<bool> ReloadAllFilesAsync()
        {
            try
            {
                DebugLog.WriteLine("开始重新加载所有外部文件...");

                // 清除已加载的数据
                _loadedFrames?.Clear();
                DebugLog.WriteLine("已清除旧的加载数据");

                // 重新加载所有文件
                var result = await LoadAllFilesAsync();
                if (result)
                {
                    var frameCount = _loadedFrames?.Count ?? 0;
                    DebugLog.WriteLine($"成功重新加载所有外部文件，共加载 {frameCount} 个DBC帧");
                }
                else
                {
                    DebugLog.WriteLine("某些文件重新加载失败");
                }

                return result;
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"Failed to reload external files | {ex}");
                return false;
            }
        }

        /// <summary>
        /// 获取当前配置目录
        /// </summary>
        public string GetCurrentConfigDirectory()
        {
            return _configDirectory;
        }

        /// <summary>
        /// 获取配置状态信息
        /// </summary>
        public (bool DbcExists, bool ProtocolExists, bool MappingExists, bool LogsDirExists) GetConfigStatus()
        {
            return (
                File.Exists(_dbcFilePath),
                File.Exists(_protocolFilePath),
                File.Exists(_signalMappingFilePath),
                Directory.Exists(_logDirectory)
            );
        }
    }
}
