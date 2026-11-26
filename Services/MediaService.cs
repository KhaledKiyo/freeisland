using System.IO;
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
    DateTimeOffset LastUpdated);

public sealed class MediaService : IDisposable
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _currentSession;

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
        catch
        {
            MediaChanged?.Invoke(new MediaInfo("Nothing Playing", "Ready", false, false, null, null, TimeSpan.Zero, TimeSpan.Zero, DateTimeOffset.UtcNow));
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
        _ = PublishCurrentStateAsync();
    }

    private void OnTimelinePropertiesChanged(
        GlobalSystemMediaTransportControlsSession sender,
        TimelinePropertiesChangedEventArgs args)
    {
        _ = PublishCurrentStateAsync();
    }

    public async Task PublishCurrentStateAsync()
    {
        var session = _currentSession;
        if (session is null)
        {
            MediaChanged?.Invoke(new MediaInfo("Nothing Playing", "Open Spotify or browser", false, false, null, null, TimeSpan.Zero, TimeSpan.Zero, DateTimeOffset.UtcNow));
            return;
        }

        try
        {
            var props = await session.TryGetMediaPropertiesAsync();
            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();
            bool isPlaying = playback.PlaybackStatus ==
                             GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            string title = string.IsNullOrWhiteSpace(props?.Title) ? "Unknown Track" : props.Title;
            string artist = string.IsNullOrWhiteSpace(props?.Artist) ? "Unknown Artist" : props.Artist;
            BitmapImage? art = await LoadAlbumArtAsync(props?.Thumbnail);
            Color? dominant = ExtractDominantColor(art);

            var duration = timeline?.EndTime ?? TimeSpan.Zero;
            var position = timeline?.Position ?? TimeSpan.Zero;
            var updated = timeline?.LastUpdatedTime ?? DateTimeOffset.UtcNow;

            MediaChanged?.Invoke(new MediaInfo(title, artist, isPlaying, true, art, dominant, position, duration, updated));
        }
        catch
        {
            MediaChanged?.Invoke(new MediaInfo("Nothing Playing", "Ready", false, false, null, null, TimeSpan.Zero, TimeSpan.Zero, DateTimeOffset.UtcNow));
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
        if (_currentSession is not null)
        {
            await _currentSession.TryChangePlaybackPositionAsync(position.Ticks);
        }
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
