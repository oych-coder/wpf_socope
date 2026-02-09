using System.Windows;
using serial_scope_wpf.Infrastructure.Config;
using serial_scope_wpf.Infrastructure.Logging;

namespace serial_scope_wpf
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        public static AppSettings Settings { get; private set; } = new AppSettings();

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            Settings = SettingsLoader.Load(AppDomain.CurrentDomain.BaseDirectory);
            AppLogger.Initialize(Settings.App.LogDirectory, Settings.App.MaxLogFileSizeMb);
            AppLogger.Info("Application started");

            DispatcherUnhandledException += (_, args) =>
            {
                AppLogger.Error("DispatcherUnhandledException", args.Exception);
                args.Handled = true;
            };

            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            {
                if (args.ExceptionObject is Exception ex)
                {
                    AppLogger.Error("UnhandledException", ex);
                }
                else
                {
                    AppLogger.Error("UnhandledException", new Exception(args.ExceptionObject?.ToString() ?? "Unknown"));
                }
            };
        }

        protected override void OnExit(ExitEventArgs e)
        {
            AppLogger.Info("Application exit");
            base.OnExit(e);
        }
    }

}
