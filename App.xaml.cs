using FreeIsland.Services;

namespace FreeIsland;

public partial class App : System.Windows.Application
{
    private MainWindow? _mainWindow;
    private TrayService? _trayService;

    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e);

        _mainWindow = new MainWindow();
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
            onExit: () => Dispatcher.Invoke(Shutdown));
    }

    protected override void OnExit(System.Windows.ExitEventArgs e)
    {
        _trayService?.Dispose();
        base.OnExit(e);
    }
}
