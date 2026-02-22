using System.Windows;
using serial_scope_wpf.Infrastructure.Config;
using serial_scope_wpf.Helpers;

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
            
            DebugLog.WriteLine("Application.OnStartup: Loading application settings");
            Settings = SettingsLoader.Load(AppDomain.CurrentDomain.BaseDirectory);

            DebugLog.WriteLine("Application started successfully");

            DispatcherUnhandledException += (_, args) =>
            {
                DebugLog.WriteLine($"Application.DispatcherUnhandledException: UI线程异常 - {args.Exception}");
                args.Handled = true;
            };

            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            {
                if (args.ExceptionObject is Exception ex)
                {
                    DebugLog.WriteLine($"Application.UnhandledException: 未处理的应用程序异常 - {ex}");
                }
                else
                {
                    DebugLog.WriteLine($"Application.UnhandledException: 未处理的异常对象 - {args.ExceptionObject?.ToString() ?? "Unknown"}");
                }
            };
        }

        protected override void OnExit(ExitEventArgs e)
        {
            DebugLog.WriteLine($"Application.OnExit: Application exiting with code {e.ApplicationExitCode}");

            // 保存应用配置
            try
            {
                var mainWindow = MainWindow as Views.MainWindow;
                var mainViewModel = mainWindow?.DataContext as ViewModels.MainViewModel;
                mainViewModel?.GetType().GetMethod("SaveAppSettings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.Invoke(mainViewModel, null);
                DebugLog.WriteLine("Application.OnExit: Application settings saved");
            }
            catch (Exception ex)
            {
                DebugLog.WriteLine($"Application.OnExit: Failed to save application settings - {ex}");
            }

            base.OnExit(e);
            DebugLog.WriteLine("Application.OnExit: Application exited");
        }
    }

}
