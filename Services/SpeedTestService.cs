using System.Diagnostics;
using System.Net.Http;

namespace FreeIsland.Services;

public enum SpeedTestPhase
{
    Idle,
    Ping,
    Download,
    Upload,
    Completed,
    Cancelled,
    Error
}

public sealed record SpeedTestProgress(
    SpeedTestPhase Phase,
    double Progress,
    double? PingMs,
    double? DownloadMbps,
    double? UploadMbps,
    string StatusText);

public sealed class SpeedTestService : ISpeedTestRunner
{
    private const string DownloadUrl = "https://speed.cloudflare.com/__down?bytes=20000000";
    private const string UploadUrl = "https://speed.cloudflare.com/__up";
    private const string PingUrl = "https://speed.cloudflare.com/__down?bytes=0";

    private readonly HttpClient _http;

    public SpeedTestService()
    {
        _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
        var version = typeof(SpeedTestService).Assembly.GetName().Version
            ?? throw new InvalidOperationException("The FreeIsland assembly version is unavailable.");
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(
            $"FreeIsland/{version.Major}.{version.Minor}.{version.Build}");
    }

    public async Task<SpeedTestProgress> RunAsync(
        IProgress<SpeedTestProgress>? progress,
        CancellationToken cancellationToken)
    {
        double? pingMs = null;
        double? downloadMbps = null;
        double? uploadMbps = null;

        try
        {
            // 1. Ping (warm-up + 4 samples, take median)
            progress?.Report(new SpeedTestProgress(
                SpeedTestPhase.Ping, 0.05, null, null, null, "Measuring latency..."));

            pingMs = await MeasurePingAsync(cancellationToken).ConfigureAwait(false);
            progress?.Report(new SpeedTestProgress(
                SpeedTestPhase.Ping, 0.15, pingMs, null, null, $"Ping {pingMs:F0} ms"));

            // 2. Download (time-boxed ~5.5s across 2 parallel streams)
            downloadMbps = await MeasureDownloadAsync(
                mbps =>
                {
                    progress?.Report(new SpeedTestProgress(
                        SpeedTestPhase.Download,
                        0.15 + mbps.Progress * 0.45,
                        pingMs,
                        mbps.CurrentMbps,
                        null,
                        $"Downloading {mbps.CurrentMbps:F1} Mbps"));
                },
                cancellationToken).ConfigureAwait(false);

            // 3. Upload (time-boxed ~5s)
            uploadMbps = await MeasureUploadAsync(
                mbps =>
                {
                    progress?.Report(new SpeedTestProgress(
                        SpeedTestPhase.Upload,
                        0.60 + mbps.Progress * 0.40,
                        pingMs,
                        downloadMbps,
                        mbps.CurrentMbps,
                        $"Uploading {mbps.CurrentMbps:F1} Mbps"));
                },
                cancellationToken).ConfigureAwait(false);

            var done = new SpeedTestProgress(
                SpeedTestPhase.Completed,
                1.0,
                pingMs,
                downloadMbps,
                uploadMbps,
                "Test complete");
            progress?.Report(done);
            return done;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            var cancelled = new SpeedTestProgress(
                SpeedTestPhase.Cancelled,
                0,
                pingMs,
                downloadMbps,
                uploadMbps,
                "Cancelled");
            progress?.Report(cancelled);
            return cancelled;
        }
        catch (Exception ex)
        {
            var error = new SpeedTestProgress(
                SpeedTestPhase.Error,
                0,
                pingMs,
                downloadMbps,
                uploadMbps,
                $"Failed: {ShortErrorMessage(ex)}");
            progress?.Report(error);
            return error;
        }
    }

    private async Task<double> MeasurePingAsync(CancellationToken ct)
    {
        // Warm up TLS/DNS connection first
        using (var warmup = await _http.GetAsync(PingUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
        {
            warmup.EnsureSuccessStatusCode();
        }

        var samples = new List<double>(4);
        for (int i = 0; i < 4; i++)
        {
            ct.ThrowIfCancellationRequested();
            var sw = Stopwatch.StartNew();
            using var resp = await _http.GetAsync(PingUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            sw.Stop();
            samples.Add(sw.Elapsed.TotalMilliseconds);
        }

        samples.Sort();
        return (samples[1] + samples[2]) / 2.0;
    }

    private async Task<double> MeasureDownloadAsync(
        Action<(double CurrentMbps, double Progress)> onSample,
        CancellationToken ct)
    {
        const double maxSeconds = 5.5;
        using var windowCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        windowCts.CancelAfter(TimeSpan.FromSeconds(maxSeconds));

        long totalBytes = 0;
        var sw = Stopwatch.StartNew();

        var workers = new[]
        {
            DownloadStreamAsync(windowCts.Token),
            DownloadStreamAsync(windowCts.Token)
        };

        async Task DownloadStreamAsync(CancellationToken token)
        {
            var buffer = new byte[65536];
            try
            {
                using var resp = await _http.GetAsync(DownloadUrl, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                resp.EnsureSuccessStatusCode();
                await using var stream = await resp.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                while (!token.IsCancellationRequested)
                {
                    int read = await stream.ReadAsync(buffer, token).ConfigureAwait(false);
                    if (read <= 0) break;
                    Interlocked.Add(ref totalBytes, read);
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // Time window elapsed cleanly
            }
        }

        var allWorkers = Task.WhenAll(workers);
        while (!allWorkers.IsCompleted)
        {
            await Task.Delay(120, ct).ConfigureAwait(false);
            double elapsed = Math.Max(0.05, sw.Elapsed.TotalSeconds);
            long bytes = Interlocked.Read(ref totalBytes);
            double mbps = BytesToMbps(bytes, elapsed);
            onSample((mbps, Math.Clamp(elapsed / maxSeconds, 0, 1)));
        }

        await allWorkers.ConfigureAwait(false);
        sw.Stop();

        double finalElapsed = Math.Max(0.05, sw.Elapsed.TotalSeconds);
        return BytesToMbps(Interlocked.Read(ref totalBytes), finalElapsed);
    }

    private async Task<double> MeasureUploadAsync(
        Action<(double CurrentMbps, double Progress)> onSample,
        CancellationToken ct)
    {
        const double maxSeconds = 5.0;
        const int chunkSize = 1_000_000; // 1 MB per POST
        var payload = new byte[chunkSize];
        Random.Shared.NextBytes(payload);

        using var windowCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        windowCts.CancelAfter(TimeSpan.FromSeconds(maxSeconds));

        long totalBytes = 0;
        var sw = Stopwatch.StartNew();

        var workers = new[]
        {
            UploadStreamAsync(windowCts.Token),
            UploadStreamAsync(windowCts.Token)
        };

        async Task UploadStreamAsync(CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    using var content = new ByteArrayContent(payload);
                    content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
                    using var resp = await _http.PostAsync(UploadUrl, content, token).ConfigureAwait(false);
                    resp.EnsureSuccessStatusCode();
                    Interlocked.Add(ref totalBytes, chunkSize);
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // Time window elapsed cleanly
            }
        }

        var allWorkers = Task.WhenAll(workers);
        while (!allWorkers.IsCompleted)
        {
            await Task.Delay(120, ct).ConfigureAwait(false);
            double elapsed = Math.Max(0.05, sw.Elapsed.TotalSeconds);
            long bytes = Interlocked.Read(ref totalBytes);
            double mbps = BytesToMbps(bytes, elapsed);
            onSample((mbps, Math.Clamp(elapsed / maxSeconds, 0, 1)));
        }

        await allWorkers.ConfigureAwait(false);
        sw.Stop();

        double finalElapsed = Math.Max(0.05, sw.Elapsed.TotalSeconds);
        return BytesToMbps(Interlocked.Read(ref totalBytes), finalElapsed);
    }

    public static double BytesToMbps(long bytes, double elapsedSeconds)
    {
        if (bytes <= 0 || elapsedSeconds <= 0) return 0;
        return (bytes * 8.0) / (elapsedSeconds * 1_000_000.0);
    }

    public static string FormatPingMs(double pingMs) =>
        pingMs < 10 ? $"{pingMs:F1}" : $"{pingMs:F0}";

    public static string FormatSpeedMbps(double mbps) =>
        mbps >= 100 ? $"{mbps:F0}" : $"{mbps:F1}";

    private static string ShortErrorMessage(Exception ex)
    {
        var msg = ex is HttpRequestException hre ? hre.Message : ex.Message;
        return msg.Length > 48 ? msg[..48] + "..." : msg;
    }

    public void Dispose() => _http.Dispose();
}
