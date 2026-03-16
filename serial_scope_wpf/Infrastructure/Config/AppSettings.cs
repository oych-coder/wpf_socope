namespace serial_scope_wpf.Infrastructure.Config
{
    public sealed class AppSettings
    {
        public AppConfig App { get; set; } = new AppConfig();
        public SerialConfig Serial { get; set; } = new SerialConfig();
        public ReplayConfig Replay { get; set; } = new ReplayConfig();
        public DbcConfig Dbc { get; set; } = new DbcConfig();
        public PlotConfig Plot { get; set; } = new PlotConfig();
    }

    public sealed class AppConfig
    {
        public string LogDirectory { get; set; } = "Logs";
        public string LogLevel { get; set; } = "Info";
        public int MaxLogFileSizeMb { get; set; } = 10;
    }

    public sealed class SerialConfig
    {
        public string Port { get; set; } = "COM3";
        public int BaudRate { get; set; } = 115200;
    }

    public sealed class ReplayConfig
    {
        public string DefaultSpeed { get; set; } = "800x";
        /// <summary>默认回放速度倍率（用于批量回放）</summary>
        public double DefaultSpeedMultiplier { get; set; } = 800;
        /// <summary>默认回放步长（毫秒，>0 为批量窗口）</summary>
        public int DefaultStepMilliseconds { get; set; } = 200;
        /// <summary>UI 每批处理的帧数上限（批量回放用）</summary>
        public int DefaultUiBatchSize { get; set; } = 20000;
        /// <summary>UI 每批处理的时间预算（毫秒）</summary>
        public int DefaultUiDrainBudgetMs { get; set; } = 20;
        /// <summary>UI 批处理触发间隔（毫秒）</summary>
        public int DefaultUiDrainIntervalMs { get; set; } = 4;
        public bool AutoStart { get; set; }
        public int GapFastForwardThresholdMs { get; set; } = 2000;
    }

    public sealed class DbcConfig
    {
        public string DbcFilePath { get; set; } = "";
        public string ConfigDirectory { get; set; } = "";
    }

    public sealed class PlotConfig
    {
        /// <summary>每通道RingBuffer容量（点数）</summary>
        public int BufferCapacity { get; set; } = 500_000;
        /// <summary>是否启用LOD缓存（降采样缓存）</summary>
        public bool EnableLodBuffers { get; set; } = true;
    }
}
