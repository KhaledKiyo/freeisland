using FreeIsland.Services;

namespace FreeIsland;

public partial class App : System.Windows.Application
{
    private const string InstanceMutexName = "Local\\FreeIsland.SingleInstance";
    private MainWindow? _mainWindow;
    private ApplicationServices? _services;
    private TrayService? _trayService;
    private Mutex? _instanceMutex;
    private bool _ownsInstanceMutex;

    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);

        _instanceMutex = new Mutex(initiallyOwned: true, InstanceMutexName, out bool createdNew);
        _ownsInstanceMutex = createdNew;
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            AppLog.Write("Unhandled UI dispatcher exception", args.Exception);
            args.Handled = true;
            Shutdown(-1);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            AppLog.Write($"Unhandled process exception (terminating={args.IsTerminating})", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            AppLog.Write("Unobserved task exception", args.Exception);
            args.SetObserved();
        };

        _services = new ApplicationServices();
        _mainWindow = new MainWindow(_services);
        _mainWindow.Show();

        _trayService = new TrayService(
            onToggleVisibility: () => Dispatcher.Invoke(() =>
            {
                if (_mainWindow is null) return;
                if (_mainWindow.IsVisible)
                    _mainWindow.Hide();
                else
                    _mainWindow.Show();
            }),
            onResetPosition: () => Dispatcher.Invoke(() => _mainWindow?.CenterAtTop()),
            onSettings: () => Dispatcher.Invoke(() => _mainWindow?.OpenSettingsWindow()),
            onExit: () => Dispatcher.Invoke(Shutdown));
    }

    protected override void OnExit(System.Windows.ExitEventArgs e)
    {
        _trayService?.Dispose();
        _services?.Dispose();
        if (_ownsInstanceMutex) _instanceMutex?.ReleaseMutex();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }
}
