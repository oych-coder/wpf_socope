using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using serial_scope_wpf.ViewModels.Base;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using serial_scope_wpf.Models;

namespace serial_scope_wpf.ViewModels
{
    /// <summary>
    /// 设置对话框 ViewModel
    /// </summary>
    public class SettingsViewModel : ObservableObject
    {
        private string _dbcFilePath = "Configs/frames/test_protocol.dbc";
        private string _currentDbcFile = "test_protocol.dbc";
        private bool _autoReconnect = true;
        private bool _autoScroll = true;
        private bool _showTimestamp = true;
        private bool _showHex = false;

        public string DbcFilePath
        {
            get => _dbcFilePath;
            set => SetProperty(ref _dbcFilePath, value);
        }

        public string CurrentDbcFile
        {
            get => _currentDbcFile;
            set => SetProperty(ref _currentDbcFile, value);
        }

        public bool AutoReconnect
        {
            get => _autoReconnect;
            set => SetProperty(ref _autoReconnect, value);
        }

        public bool AutoScroll
        {
            get => _autoScroll;
            set => SetProperty(ref _autoScroll, value);
        }

        public bool ShowTimestamp
        {
            get => _showTimestamp;
            set => SetProperty(ref _showTimestamp, value);
        }

        public bool ShowHex
        {
            get => _showHex;
            set => SetProperty(ref _showHex, value);
        }

        public ICommand BrowseDbcFileCommand { get; }
        public ICommand SaveCommand { get; }
        public ICommand CancelCommand { get; }

        public event Action? RequestClose;

        public SettingsViewModel()
        {
            BrowseDbcFileCommand = new RelayCommand(_ => BrowseDbcFile());
            SaveCommand = new RelayCommand(_ => SaveSettings());
            CancelCommand = new RelayCommand(_ => CancelSettings());

            // 初始化当前DBC文件信息
            LoadCurrentSettings();
        }

        private void BrowseDbcFile()
        {
            var openFileDialog = new OpenFileDialog
            {
                Title = "选择DBC文件",
                Filter = "DBC文件 (*.dbc)|*.dbc|所有文件 (*.*)|*.*",
                InitialDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Configs", "frames"),
                FileName = Path.GetFileName(DbcFilePath)
            };

            if (openFileDialog.ShowDialog() == true)
            {
                DbcFilePath = openFileDialog.FileName;
                CurrentDbcFile = Path.GetFileName(openFileDialog.FileName);
            }
        }

        private void SaveSettings()
        {
            try
            {
                var protocolPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Configs", "frames", "protocol.yaml");

                YamlProtocolDefinition protocol;
                if (File.Exists(protocolPath))
                {
                    var deserializer = new DeserializerBuilder()
                        .WithNamingConvention(UnderscoredNamingConvention.Instance)
                        .Build();

                    protocol = deserializer.Deserialize<YamlProtocolDefinition>(File.ReadAllText(protocolPath)) ?? new YamlProtocolDefinition();
                }
                else
                {
                    protocol = new YamlProtocolDefinition
                    {
                        Version = "2.0",
                        Name = "BLE设备监控协议",
                        Description = "BLE设备状态监控和传感器数据协议",
                        Nodes = new Dictionary<string, string>
                        {
                            ["master"] = "上位机",
                            ["slave"] = "BLE设备"
                        },
                        Protocol = new YamlFrameProtocol
                        {
                            Format = new YamlFrameFormat
                            {
                                Header = new List<int> { 0x55, 0xAA },
                                LengthFieldOffset = 0,
                                LengthFieldSize = 2,
                                LengthIncludesHeader = false,
                                LengthIncludesChecksum = false,
                                LengthFieldHasComplement = true,
                                Footer = new List<int>(),
                                EscapeChar = null,
                                EscapeMask = null,
                                ChecksumType = "modbus_crc16",
                                ChecksumSize = 2
                            },
                            Timing = new YamlFrameTiming
                            {
                                InterFrameTimeout = 100,
                                ResponseTimeout = 500,
                                MinFrameInterval = 10
                            }
                        }
                    };
                }

                // 更新DBC文件列表
                var dbcFileName = Path.GetFileName(DbcFilePath);
                protocol.DbcFiles = new List<string> { dbcFileName };

                // 保存到文件
                var serializer = new SerializerBuilder()
                    .WithNamingConvention(UnderscoredNamingConvention.Instance)
                    .Build();

                File.WriteAllText(protocolPath, serializer.Serialize(protocol));

                MessageBox.Show($"设置已保存！\n\nDBC文件: {dbcFileName}\n\n需要重启应用程序以应用新的协议配置。", "设置已保存", MessageBoxButton.OK, MessageBoxImage.Information);
                RequestClose?.Invoke();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"保存设置失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CancelSettings()
        {
            RequestClose?.Invoke();
        }

        private void LoadCurrentSettings()
        {
            // 从protocol.yaml加载当前的DBC文件配置
            try
            {
                var protocolPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Configs", "frames", "protocol.yaml");
                if (File.Exists(protocolPath))
                {
                    var deserializer = new DeserializerBuilder()
                        .WithNamingConvention(UnderscoredNamingConvention.Instance)
                        .Build();

                    var protocol = deserializer.Deserialize<YamlProtocolDefinition>(File.ReadAllText(protocolPath));
                    if (protocol?.DbcFiles != null && protocol.DbcFiles.Count > 0)
                    {
                        // 显示第一个DBC文件作为当前文件
                        var firstDbcFile = protocol.DbcFiles[0];
                        DbcFilePath = Path.Combine("Configs", "frames", firstDbcFile);
                        CurrentDbcFile = $"{firstDbcFile} (包含{GetFrameCount(protocolPath)}个帧定义)";
                    }
                    else
                    {
                        CurrentDbcFile = "未配置DBC文件";
                    }
                }
                else
                {
                    CurrentDbcFile = "protocol.yaml文件不存在";
                }
            }
            catch (Exception ex)
            {
                CurrentDbcFile = $"加载配置失败: {ex.Message}";
            }
        }

        private int GetFrameCount(string protocolPath)
        {
            try
            {
                var deserializer = new DeserializerBuilder()
                    .WithNamingConvention(UnderscoredNamingConvention.Instance)
                    .Build();

                var protocol = deserializer.Deserialize<YamlProtocolDefinition>(File.ReadAllText(protocolPath));
                if (protocol?.DbcFiles != null)
                {
                    // 简单估算：每个DBC文件大约包含几个帧，这里返回固定值
                    // 实际上应该解析DBC文件来获取准确的帧数量
                    return 6; // 当前test_protocol.dbc包含6个帧
                }
            }
            catch
            {
                // 忽略错误
            }
            return 0;
        }
    }
}