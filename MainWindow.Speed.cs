using System.Windows;
using FreeIsland.Services;

namespace FreeIsland;

public partial class MainWindow
{
    private CancellationTokenSource? _speedTestCts;
    private bool _speedTestRunning;

    private async void SpeedActionBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_speedTestRunning)
        {
            _speedTestCts?.Cancel();
            SpeedActionBtn.IsEnabled = false;
            SpeedStatusText.Text = "Stopping...";
            return;
        }

        _speedTestRunning = true;
        _speedTestCts?.Dispose();
        _speedTestCts = new CancellationTokenSource();

        SpeedActionBtn.Content = "Stop";
        SpeedPingText.Text = "--";
        SpeedDownloadText.Text = "--";
        SpeedUploadText.Text = "--";
        SpeedProgressFill.Width = 0;
        SpeedStatusText.Text = "Starting test...";

        var progress = new Progress<SpeedTestProgress>(UpdateSpeedTestUi);
        try
        {
            await _speedTestService.RunAsync(progress, _speedTestCts.Token);
        }
        finally
        {
            _speedTestRunning = false;
            SpeedActionBtn.IsEnabled = true;
            SpeedActionBtn.Content = "Run Again";
        }
    }

    private void UpdateSpeedTestUi(SpeedTestProgress state)
    {
        if (state.PingMs is { } ping)
            SpeedPingText.Text = ping < 10 ? $"{ping:F1}" : $"{ping:F0}";

        if (state.DownloadMbps is { } down)
            SpeedDownloadText.Text = down >= 100 ? $"{down:F0}" : $"{down:F1}";

        if (state.UploadMbps is { } up)
            SpeedUploadText.Text = up >= 100 ? $"{up:F0}" : $"{up:F1}";

        double trackWidth = SpeedProgressTrack.ActualWidth;
        if (trackWidth > 0)
        {
            SpeedProgressFill.Width = Math.Clamp(state.Progress, 0, 1) * trackWidth;
        }

        SpeedStatusText.Text = state.Phase == SpeedTestPhase.Completed
            ? $"Completed at {DateTime.Now:HH:mm} · Cloudflare edge"
            : state.StatusText;
    }

    private void DisposeSpeedTest()
    {
        _speedTestCts?.Cancel();
        _speedTestCts?.Dispose();
        _speedTestCts = null;
        _speedTestService.Dispose();
    }
}
