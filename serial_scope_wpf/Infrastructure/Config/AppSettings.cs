namespace serial_scope_wpf.Infrastructure.Config
{
    public sealed class AppSettings
    {
        public AppConfig App { get; set; } = new AppConfig();
        public SerialConfig Serial { get; set; } = new SerialConfig();
        public ReplayConfig Replay { get; set; } = new ReplayConfig();
        public DbcConfig Dbc { get; set; } = new DbcConfig();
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
        public string DefaultSpeed { get; set; } = "1x";
        public bool AutoStart { get; set; }
        public int GapFastForwardThresholdMs { get; set; } = 2000;
    }

    public sealed class DbcConfig
    {
        public string DbcFilePath { get; set; } = "";
        public string ConfigDirectory { get; set; } = "";
    }
}
