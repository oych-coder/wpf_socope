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
            
            AppLogger.Info("Application.OnStartup: Loading application settings");
            Settings = SettingsLoader.Load(AppDomain.CurrentDomain.BaseDirectory);
            
            AppLogger.Info($"Application.OnStartup: Initializing logger with directory '{Settings.App.LogDirectory}' and max file size {Settings.App.MaxLogFileSizeMb}MB");
            AppLogger.Initialize(Settings.App.LogDirectory, Settings.App.MaxLogFileSizeMb);
            
            AppLogger.Info("Application started successfully");

            DispatcherUnhandledException += (_, args) =>
            {
                AppLogger.Error($"Application.DispatcherUnhandledException: UI线程异常 - {args.Exception.Message}", args.Exception);
                args.Handled = true;
            };

            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            {
                if (args.ExceptionObject is Exception ex)
                {
                    AppLogger.Error($"Application.UnhandledException: 未处理的应用程序异常 - {ex.Message}", ex);
                }
                else
                {
                    AppLogger.Error($"Application.UnhandledException: 未处理的异常对象 - {args.ExceptionObject?.ToString() ?? "Unknown"}", 
                        new Exception(args.ExceptionObject?.ToString() ?? "Unknown"));
                }
            };
        }

        protected override void OnExit(ExitEventArgs e)
        {
            AppLogger.Info($"Application.OnExit: Application exiting with code {e.ApplicationExitCode}");

            // 保存应用配置
            try
            {
                var mainWindow = MainWindow as Views.MainWindow;
                var mainViewModel = mainWindow?.DataContext as ViewModels.MainViewModel;
                mainViewModel?.GetType().GetMethod("SaveAppSettings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.Invoke(mainViewModel, null);
                AppLogger.Info("Application.OnExit: Application settings saved");
            }
            catch (Exception ex)
            {
                AppLogger.Error("Application.OnExit: Failed to save application settings", ex);
            }

            base.OnExit(e);
            AppLogger.Info("Application.OnExit: Application exited");
        }
    }

}
