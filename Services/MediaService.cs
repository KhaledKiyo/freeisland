using System.IO;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace FreeIsland.Services;

public sealed record MediaInfo(
    string Title,
    string Artist,
    bool IsPlaying,
    bool HasSession,
    BitmapImage? AlbumArt,
    Color? DominantColor,
    TimeSpan Position,
    TimeSpan Duration,
    DateTimeOffset LastUpdated,
    string? StatusMessage = null);

public sealed class MediaService : IDisposable
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _currentSession;
    private string _cachedTitle = "Unknown Track";
    private string _cachedArtist = "Unknown Artist";
    private BitmapImage? _cachedAlbumArt;
    private Color? _cachedDominantColor;
    private int _metadataRefreshVersion;

    public event Action<MediaInfo>? MediaChanged;

    public async Task InitializeAsync()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += OnCurrentSessionChanged;
            AttachSession(_manager.GetCurrentSession());
            await PublishCurrentStateAsync();
        }
        catch (Exception ex)
        {
            MediaChanged?.Invoke(new MediaInfo(
                "Nothing Playing",
                "Ready",
                false,
                false,
                null,
                null,
                TimeSpan.Zero,
                TimeSpan.Zero,
                DateTimeOffset.UtcNow,
                $"Windows media controls could not be initialized: {ex.Message}"));
        }
    }

    public async Task RefreshAsync()
    {
        try
        {
            if (_manager is null)
            {
                await InitializeAsync();
                return;
            }

            AttachSession(_manager.GetCurrentSession());
            await PublishCurrentStateAsync();
        }
        catch (Exception ex)
        {
            MediaChanged?.Invoke(new MediaInfo(
                "Nothing Playing",
                "Ready",
                false,
                false,
                null,
                null,
                TimeSpan.Zero,
                TimeSpan.Zero,
                DateTimeOffset.UtcNow,
                $"Windows media controls could not refresh after resume: {ex.Message}"));
        }
    }

    private void OnCurrentSessionChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        CurrentSessionChangedEventArgs args)
    {
        AttachSession(sender.GetCurrentSession());
        _ = PublishCurrentStateAsync();
    }

    private void AttachSession(GlobalSystemMediaTransportControlsSession? session)
    {
        if (_currentSession is not null)
        {
            _currentSession.MediaPropertiesChanged -= OnMediaPropertiesChanged;
            _currentSession.PlaybackInfoChanged -= OnPlaybackInfoChanged;
            _currentSession.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
        }

        _currentSession = session;
        Interlocked.Increment(ref _metadataRefreshVersion);
        _cachedTitle = session is null ? "Nothing Playing" : "Unknown Track";
        _cachedArtist = session is null ? "Open Spotify or browser" : "Unknown Artist";
        _cachedAlbumArt = null;
        _cachedDominantColor = null;

        if (_currentSession is not null)
        {
            _currentSession.MediaPropertiesChanged += OnMediaPropertiesChanged;
            _currentSession.PlaybackInfoChanged += OnPlaybackInfoChanged;
            _currentSession.TimelinePropertiesChanged += OnTimelinePropertiesChanged;
        }
    }

    private void OnMediaPropertiesChanged(
        GlobalSystemMediaTransportControlsSession sender,
        MediaPropertiesChangedEventArgs args)
    {
        _ = PublishCurrentStateAsync();
    }

    private void OnPlaybackInfoChanged(
        GlobalSystemMediaTransportControlsSession sender,
        PlaybackInfoChangedEventArgs args)
    {
        _ = PublishCurrentStateAsync(refreshMediaProperties: false);
    }

    private void OnTimelinePropertiesChanged(
        GlobalSystemMediaTransportControlsSession sender,
        TimelinePropertiesChangedEventArgs args)
    {
        _ = PublishCurrentStateAsync(refreshMediaProperties: false);
    }

    public async Task PublishCurrentStateAsync(bool refreshMediaProperties = true)
    {
        var session = _currentSession;
        if (session is null)
        {
            MediaChanged?.Invoke(new MediaInfo(
                "Nothing Playing",
                "Open a media player",
                false,
                false,
                null,
                null,
                TimeSpan.Zero,
                TimeSpan.Zero,
                DateTimeOffset.UtcNow,
                "No active Windows media session was found. Start a media player that supports Windows media controls."));
            return;
        }

        int refreshVersion = refreshMediaProperties
            ? Interlocked.Increment(ref _metadataRefreshVersion)
            : Volatile.Read(ref _metadataRefreshVersion);

        try
        {
            if (refreshMediaProperties)
            {
                var props = await session.TryGetMediaPropertiesAsync();
                if (!ReferenceEquals(session, _currentSession) ||
                    refreshVersion != Volatile.Read(ref _metadataRefreshVersion))
                {
                    return;
                }

                string title = string.IsNullOrWhiteSpace(props?.Title) ? "Unknown Track" : props.Title;
                string artist = string.IsNullOrWhiteSpace(props?.Artist) ? "Unknown Artist" : props.Artist;
                BitmapImage? albumArt = await LoadAlbumArtAsync(props?.Thumbnail);
                if (!ReferenceEquals(session, _currentSession) ||
                    refreshVersion != Volatile.Read(ref _metadataRefreshVersion))
                {
                    return;
                }

                _cachedTitle = title;
                _cachedArtist = artist;
                _cachedAlbumArt = albumArt;
                _cachedDominantColor = ExtractDominantColor(albumArt);
            }

            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();
            if (!ReferenceEquals(session, _currentSession)) return;

            bool isPlaying = playback.PlaybackStatus ==
                             GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            var start = timeline?.StartTime ?? TimeSpan.Zero;
            var end = timeline?.EndTime ?? start;
            var duration = end > start ? end - start : TimeSpan.Zero;
            var position = duration > TimeSpan.Zero
                ? (timeline?.Position ?? start) - start
                : TimeSpan.Zero;
            position = position < TimeSpan.Zero
                ? TimeSpan.Zero
                : position > duration ? duration : position;
            var updated = timeline?.LastUpdatedTime ?? DateTimeOffset.UtcNow;

            MediaChanged?.Invoke(new MediaInfo(
                _cachedTitle,
                _cachedArtist,
                isPlaying,
                true,
                _cachedAlbumArt,
                _cachedDominantColor,
                position,
                duration,
                updated));
        }
        catch (Exception ex)
        {
            if (!ReferenceEquals(session, _currentSession) ||
                (refreshMediaProperties && refreshVersion != Volatile.Read(ref _metadataRefreshVersion)))
            {
                return;
            }

            MediaChanged?.Invoke(new MediaInfo(
                "Nothing Playing",
                "Ready",
                false,
                false,
                null,
                null,
                TimeSpan.Zero,
                TimeSpan.Zero,
                DateTimeOffset.UtcNow,
                $"Windows media controls could not retrieve session information: {ex.Message}"));
        }
    }

    private static async Task<BitmapImage?> LoadAlbumArtAsync(IRandomAccessStreamReference? thumbnail)
    {
        if (thumbnail is null) return null;

        try
        {
            using IRandomAccessStreamWithContentType stream = await thumbnail.OpenReadAsync();
            using var netStream = stream.AsStreamForRead();
            using var ms = new MemoryStream();
            await netStream.CopyToAsync(ms);
            ms.Position = 0;

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 96;
            bitmap.StreamSource = ms;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private static Color? ExtractDominantColor(BitmapImage? bitmap)
    {
        if (bitmap is null) return null;

        try
        {
            var formatted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
            int width = formatted.PixelWidth;
            int height = formatted.PixelHeight;
            int stride = width * 4;
            byte[] pixels = new byte[height * stride];
            formatted.CopyPixels(pixels, stride, 0);

            double sumR = 0, sumG = 0, sumB = 0, weightTotal = 0;

            for (int y = 0; y < height; y += 3)
            {
                int row = y * stride;
                for (int x = 0; x < width; x += 3)
                {
                    int idx = row + x * 4;
                    byte b = pixels[idx];
                    byte g = pixels[idx + 1];
                    byte r = pixels[idx + 2];
                    byte a = pixels[idx + 3];
                    if (a < 128) continue;

                    int max = Math.Max(r, Math.Max(g, b));
                    int min = Math.Min(r, Math.Min(g, b));
                    if (max < 35 || min > 235) continue;

                    double sat = max > 0 ? (max - min) / (double)max : 0;
                    double weight = 0.1 + sat * sat * 4.0;

                    sumR += r * weight;
                    sumG += g * weight;
                    sumB += b * weight;
                    weightTotal += weight;
                }
            }

            if (weightTotal <= 0) return null;

            return Color.FromRgb(
                (byte)Math.Clamp(sumR / weightTotal, 0, 255),
                (byte)Math.Clamp(sumG / weightTotal, 0, 255),
                (byte)Math.Clamp(sumB / weightTotal, 0, 255));
        }
        catch
        {
            return null;
        }
    }

    public async Task TogglePlayPauseAsync()
    {
        if (_currentSession is not null)
        {
            await _currentSession.TryTogglePlayPauseAsync();
        }
    }

    public async Task NextAsync()
    {
        if (_currentSession is not null)
        {
            await _currentSession.TrySkipNextAsync();
        }
    }

    public async Task PreviousAsync()
    {
        if (_currentSession is not null)
        {
            await _currentSession.TrySkipPreviousAsync();
        }
    }

    public async Task SeekAsync(TimeSpan position)
    {
        var session = _currentSession;
        if (session is null) return;

        var timeline = session.GetTimelineProperties();
        var start = timeline?.StartTime ?? TimeSpan.Zero;
        var end = timeline?.EndTime ?? start;
        var duration = end > start ? end - start : TimeSpan.Zero;
        if (position < TimeSpan.Zero) position = TimeSpan.Zero;
        if (duration > TimeSpan.Zero && position > duration) position = duration;
        await session.TryChangePlaybackPositionAsync((start + position).Ticks);
    }

    public void Dispose()
    {
        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
        }
        AttachSession(null);
    }
}
