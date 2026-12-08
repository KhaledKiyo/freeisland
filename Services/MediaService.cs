using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;
using FreeIsland.Core.Media;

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
    string? StatusMessage = null,
    string? AlbumArtIdentity = null,
    double PlaybackRate = 1.0,
    string? SourceAppUserModelId = null,
    bool CanPlayPause = false,
    bool CanPrevious = false,
    bool CanNext = false,
    bool CanSeek = false);

public sealed class MediaService : IMediaSessionService
{
    private static readonly int[] MetadataRetryDelaysMs = [100, 200, 350, 500];

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _currentSession;
    private readonly object _observedSessionsLock = new();
    private readonly HashSet<GlobalSystemMediaTransportControlsSession> _observedSessions = [];
    private string _cachedTitle = "Nothing Playing";
    private string _cachedArtist = "Open a media player";
    private BitmapImage? _cachedAlbumArt;
    private string? _cachedAlbumArtIdentity;
    private Color? _cachedDominantColor;
    private int _metadataRefreshVersion;

    public event Action<MediaInfo>? MediaChanged;

    public async Task InitializeAsync()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += OnCurrentSessionChanged;
            _manager.SessionsChanged += OnSessionsChanged;
            SyncObservedSessions();
            AttachSession(GetPreferredSession(_manager));
            await PublishCurrentStateAsync();
        }
        catch (Exception ex)
        {
            AppLog.Write("Could not initialize Windows media controls", ex);
            if (_currentSession is not null)
                PublishSessionSnapshot(_currentSession, $"Windows media controls are still initializing: {ex.Message}");
            else
                PublishNoSession($"Windows media controls could not be initialized: {ex.Message}");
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

            SyncObservedSessions();
            AttachSession(GetPreferredSession(_manager));
            await PublishCurrentStateAsync();
        }
        catch (Exception ex)
        {
            AppLog.Write("Could not refresh Windows media controls", ex);
            if (_currentSession is not null)
                PublishSessionSnapshot(_currentSession, $"The media player is reconnecting: {ex.Message}");
            else
                PublishNoSession($"Windows media controls could not refresh after resume: {ex.Message}");
        }
    }

    private void OnCurrentSessionChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        CurrentSessionChangedEventArgs args)
    {
        SyncObservedSessions();
        AttachSession(GetPreferredSession(sender));
        _ = PublishCurrentStateAsync();
    }

    private void OnSessionsChanged(
        GlobalSystemMediaTransportControlsSessionManager sender,
        SessionsChangedEventArgs args)
    {
        SyncObservedSessions();
        AttachSession(GetPreferredSession(sender));
        _ = PublishCurrentStateAsync();
    }

    private void SyncObservedSessions()
    {
        var manager = _manager;
        if (manager is null) return;
        try
        {
            lock (_observedSessionsLock)
            {
                var active = manager.GetSessions()
                    .Where(session => session is not null)
                    .ToHashSet();
                if (manager.GetCurrentSession() is { } current)
                    active.Add(current);

                foreach (var session in active)
                {
                    if (_observedSessions.Add(session))
                    {
                        session.PlaybackInfoChanged += OnPlaybackInfoChanged;
                        session.MediaPropertiesChanged += OnMediaPropertiesChanged;
                    }
                }

                foreach (var session in _observedSessions.ToArray())
                {
                    if (active.Contains(session)) continue;
                    session.PlaybackInfoChanged -= OnPlaybackInfoChanged;
                    session.MediaPropertiesChanged -= OnMediaPropertiesChanged;
                    _observedSessions.Remove(session);
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Write("Could not synchronize media session subscriptions", ex);
        }
    }

    private void AttachSession(GlobalSystemMediaTransportControlsSession? session)
    {
        if (SameSession(_currentSession, session))
        {
            if (!ReferenceEquals(_currentSession, session) && session is not null)
            {
                if (_currentSession is not null)
                    _currentSession.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
                _currentSession = session;
                _currentSession.TimelinePropertiesChanged += OnTimelinePropertiesChanged;
            }
            return;
        }
        if (_currentSession is not null)
        {
            _currentSession.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
        }

        _currentSession = session;
        Interlocked.Increment(ref _metadataRefreshVersion);
        _cachedTitle = session is null ? "Nothing Playing" : "Loading track details…";
        _cachedArtist = session is null ? "Open a media player" : "Waiting for the player";
        _cachedAlbumArt = null;
        _cachedAlbumArtIdentity = null;
        _cachedDominantColor = null;

        if (_currentSession is not null)
        {
            _currentSession.TimelinePropertiesChanged += OnTimelinePropertiesChanged;
            PublishSessionSnapshot(_currentSession, "Waiting for track details from the player.");
        }
    }

    private void OnMediaPropertiesChanged(
        GlobalSystemMediaTransportControlsSession sender,
        MediaPropertiesChangedEventArgs args)
    {
        AttachSession(GetPreferredSession());
        if (SameSession(sender, _currentSession))
            _ = PublishCurrentStateAsync();
    }

    private void OnPlaybackInfoChanged(
        GlobalSystemMediaTransportControlsSession sender,
        PlaybackInfoChangedEventArgs args)
    {
        AttachSession(GetPreferredSession());
        // Metadata has its own event. Re-reading it for play/pause can return the previous
        // track while a player is still publishing the new one.
        _ = PublishCurrentStateAsync(refreshMediaProperties: false);
    }

    private GlobalSystemMediaTransportControlsSession? GetPreferredSession(
        GlobalSystemMediaTransportControlsSessionManager? manager = null)
    {
        manager ??= _manager;
        if (manager is null) return null;

        try
        {
            var current = manager.GetCurrentSession();
            var candidates = new List<MediaSessionCandidate<GlobalSystemMediaTransportControlsSession>>();
            foreach (var session in manager.GetSessions().Where(session => session is not null))
            {
                bool isPlaying = session.GetPlaybackInfo().PlaybackStatus ==
                                 GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                DateTimeOffset updated;
                try { updated = session.GetTimelineProperties().LastUpdatedTime; }
                catch (Exception ex)
                {
                    AppLog.Write("Could not read the media session timeline timestamp", ex);
                    updated = DateTimeOffset.MinValue;
                }
                candidates.Add(new MediaSessionCandidate<GlobalSystemMediaTransportControlsSession>(
                    session, isPlaying, updated, SameSession(session, current)));
            }

            return MediaSessionSelection.SelectPreferred(candidates) ?? current;
        }
        catch (Exception ex)
        {
            AppLog.Write("Could not inspect active media sessions", ex);
            try { return manager.GetCurrentSession(); }
            catch (Exception fallbackError)
            {
                AppLog.Write("Could not retrieve the current media session", fallbackError);
                return null;
            }
        }
    }

    private static bool SameSession(
        GlobalSystemMediaTransportControlsSession? first,
        GlobalSystemMediaTransportControlsSession? second)
    {
        if (ReferenceEquals(first, second)) return true;
        if (first is null || second is null) return false;
        try
        {
            string firstApp = first.SourceAppUserModelId;
            string secondApp = second.SourceAppUserModelId;
            return !string.IsNullOrWhiteSpace(firstApp) &&
                   string.Equals(firstApp, secondApp, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            AppLog.Write("Could not compare media session identity", ex);
            return false;
        }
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
            string? metadataStatus = null;
            if (refreshMediaProperties)
            {
                GlobalSystemMediaTransportControlsSessionMediaProperties? props = null;
                string title = string.Empty;
                string artist = string.Empty;
                const int metadataRetryCount = 4;
                for (int attempt = 0; attempt <= metadataRetryCount; attempt++)
                {
                    if (attempt > 0)
                        await Task.Delay(MetadataRetryDelaysMs[attempt - 1]);

                    props = await session.TryGetMediaPropertiesAsync();
                    if (!SameSession(session, _currentSession) ||
                        refreshVersion != Volatile.Read(ref _metadataRefreshVersion))
                        return;

                    title = IsUsefulMetadata(props?.Title) ? props!.Title.Trim() : string.Empty;
                    artist = IsUsefulMetadata(props?.Artist) ? props!.Artist.Trim() : string.Empty;
                    if (string.IsNullOrWhiteSpace(title) && !string.IsNullOrWhiteSpace(artist))
                    {
                        title = artist;
                        artist = string.Empty;
                    }

                    bool hasMetadata = !string.IsNullOrWhiteSpace(title) || !string.IsNullOrWhiteSpace(artist);
                    bool metadataStillMatchesPreviousTrack =
                        string.Equals(title, _cachedTitle, StringComparison.Ordinal) &&
                        string.Equals(artist, _cachedArtist, StringComparison.Ordinal);
                    if (hasMetadata && (!metadataStillMatchesPreviousTrack || attempt == metadataRetryCount))
                        break;
                }

                if (!string.IsNullOrWhiteSpace(title))
                {
                    bool trackChanged = !string.Equals(_cachedTitle, title, StringComparison.Ordinal) ||
                                        !string.Equals(_cachedArtist, artist, StringComparison.Ordinal);
                    var (albumArt, albumArtIdentity) = await LoadAlbumArtAsync(props?.Thumbnail);
                    if (!SameSession(session, _currentSession) ||
                        refreshVersion != Volatile.Read(ref _metadataRefreshVersion))
                        return;

                    // Commit metadata and artwork together only after this refresh is still current.
                    _cachedTitle = title;
                    _cachedArtist = artist;
                    // Keep the last usable art during temporary metadata gaps; it is replaced
                    // when the player supplies the next track's thumbnail.
                    if (albumArt is not null && !string.Equals(_cachedAlbumArtIdentity, albumArtIdentity, StringComparison.Ordinal))
                    {
                        _cachedAlbumArt = albumArt;
                        _cachedAlbumArtIdentity = albumArtIdentity;
                        _cachedDominantColor = ExtractDominantColor(albumArt);
                    }
                    else if (trackChanged && albumArt is null)
                    {
                        _cachedAlbumArt = null;
                        _cachedAlbumArtIdentity = null;
                        _cachedDominantColor = null;
                    }
                }
                else
                {
                    metadataStatus = "The player has not provided track details yet.";
                    if (_cachedTitle == "Loading track details…")
                        _cachedArtist = "Waiting for the player";
                }
            }

            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();
            if (!SameSession(session, _currentSession)) return;

            bool isPlaying = playback.PlaybackStatus ==
                             GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var controls = playback.Controls;
            bool canPlayPause = controls is not null &&
                                (controls.IsPlayPauseToggleEnabled ||
                                 (isPlaying ? controls.IsPauseEnabled : controls.IsPlayEnabled));
            bool canPrevious = controls?.IsPreviousEnabled == true;
            bool canNext = controls?.IsNextEnabled == true;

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
                updated,
                metadataStatus,
                AlbumArtIdentity: _cachedAlbumArtIdentity,
                PlaybackRate: playback.PlaybackRate ?? 1.0,
                SourceAppUserModelId: session.SourceAppUserModelId,
                CanPlayPause: canPlayPause,
                CanPrevious: canPrevious,
                CanNext: canNext,
                CanSeek: controls?.IsPlaybackPositionEnabled == true && duration > TimeSpan.Zero));
        }
        catch (Exception ex)
        {
            if (!SameSession(session, _currentSession) ||
                (refreshMediaProperties && refreshVersion != Volatile.Read(ref _metadataRefreshVersion)))
            {
                return;
            }

            AppLog.Write("Could not retrieve media session state", ex);
            MediaChanged?.Invoke(new MediaInfo(
                _cachedTitle,
                _cachedArtist,
                false,
                true,
                _cachedAlbumArt,
                _cachedDominantColor,
                TimeSpan.Zero,
                TimeSpan.Zero,
                DateTimeOffset.UtcNow,
                $"The player is temporarily unavailable: {ex.Message}",
                AlbumArtIdentity: _cachedAlbumArtIdentity,
                SourceAppUserModelId: session.SourceAppUserModelId));
        }
    }

    private static bool IsUsefulMetadata(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        string normalized = value.Trim();
        return normalized.Length > 0 &&
               !normalized.Equals("unknown", StringComparison.OrdinalIgnoreCase) &&
               !normalized.Equals("unknown track", StringComparison.OrdinalIgnoreCase) &&
               !normalized.Equals("unknown title", StringComparison.OrdinalIgnoreCase) &&
               !normalized.Equals("unknown artist", StringComparison.OrdinalIgnoreCase) &&
               !normalized.Equals("no title", StringComparison.OrdinalIgnoreCase);
    }

    private void PublishNoSession(string? statusMessage = null)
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
            statusMessage));
    }

    private void PublishSessionSnapshot(
        GlobalSystemMediaTransportControlsSession session,
        string? statusMessage = null)
    {
        try
        {
            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();
            var controls = playback.Controls;
            bool isPlaying = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var start = timeline.StartTime;
            var end = timeline.EndTime;
            var duration = end > start ? end - start : TimeSpan.Zero;
            var position = timeline.Position - start;
            position = duration > TimeSpan.Zero
                ? TimeSpan.FromTicks(Math.Clamp(position.Ticks, 0, duration.Ticks))
                : TimeSpan.Zero;

            MediaChanged?.Invoke(new MediaInfo(
                _cachedTitle,
                _cachedArtist,
                isPlaying,
                true,
                _cachedAlbumArt,
                _cachedDominantColor,
                position,
                duration,
                timeline.LastUpdatedTime,
                statusMessage,
                _cachedAlbumArtIdentity,
                playback.PlaybackRate ?? 1.0,
                session.SourceAppUserModelId,
                controls is not null &&
                    (controls.IsPlayPauseToggleEnabled ||
                     (isPlaying ? controls.IsPauseEnabled : controls.IsPlayEnabled)),
                controls?.IsPreviousEnabled == true,
                controls?.IsNextEnabled == true,
                controls?.IsPlaybackPositionEnabled == true && duration > TimeSpan.Zero));
        }
        catch (Exception ex)
        {
            AppLog.Write("Could not publish media session snapshot", ex);
            MediaChanged?.Invoke(new MediaInfo(
                _cachedTitle,
                _cachedArtist,
                false,
                true,
                _cachedAlbumArt,
                _cachedDominantColor,
                TimeSpan.Zero,
                TimeSpan.Zero,
                DateTimeOffset.UtcNow,
                statusMessage ?? "The player is still initializing.",
                _cachedAlbumArtIdentity));
        }
    }

    private async Task<(BitmapImage? Image, string? Identity)> LoadAlbumArtAsync(IRandomAccessStreamReference? thumbnail)
    {
        if (thumbnail is null) return (null, null);

        try
        {
            using IRandomAccessStreamWithContentType stream = await thumbnail.OpenReadAsync();
            using var netStream = stream.AsStreamForRead();
            using var ms = new MemoryStream();
            await netStream.CopyToAsync(ms);
            byte[] imageBytes = ms.ToArray();
            string identity = Convert.ToHexString(SHA256.HashData(imageBytes));
            if (string.Equals(identity, _cachedAlbumArtIdentity, StringComparison.Ordinal))
                return (_cachedAlbumArt, identity);

            ms.Position = 0;

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 96;
            bitmap.StreamSource = ms;
            bitmap.EndInit();
            bitmap.Freeze();
            return (bitmap, identity);
        }
        catch
        {
            return (null, null);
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
        var session = _currentSession ??
                      throw new InvalidOperationException("No active media session is available.");
        if (!await session.TryTogglePlayPauseAsync())
            throw new InvalidOperationException("The media session rejected the play/pause command.");
    }

    public async Task NextAsync()
    {
        var session = _currentSession ??
                      throw new InvalidOperationException("No active media session is available.");
        if (!await session.TrySkipNextAsync())
            throw new InvalidOperationException("The media session rejected the next-track command.");
        await PublishCurrentStateAsync(refreshMediaProperties: true);
    }

    public async Task PreviousAsync()
    {
        var session = _currentSession ??
                      throw new InvalidOperationException("No active media session is available.");
        if (!await session.TrySkipPreviousAsync())
            throw new InvalidOperationException("The media session rejected the previous-track command.");
        await PublishCurrentStateAsync(refreshMediaProperties: true);
    }

    public async Task SeekAsync(TimeSpan position)
    {
        var session = _currentSession ??
                      throw new InvalidOperationException("No active media session is available.");

        var timeline = session.GetTimelineProperties();
        var start = timeline?.StartTime ?? TimeSpan.Zero;
        var end = timeline?.EndTime ?? start;
        var duration = end > start ? end - start : TimeSpan.Zero;
        if (position < TimeSpan.Zero) position = TimeSpan.Zero;
        if (duration > TimeSpan.Zero && position > duration) position = duration;
        if (!await session.TryChangePlaybackPositionAsync((start + position).Ticks))
            throw new InvalidOperationException("The media session rejected the seek command.");
    }

    public void Dispose()
    {
        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
            _manager.SessionsChanged -= OnSessionsChanged;
        }
        lock (_observedSessionsLock)
        {
            foreach (var session in _observedSessions)
            {
                session.PlaybackInfoChanged -= OnPlaybackInfoChanged;
                session.MediaPropertiesChanged -= OnMediaPropertiesChanged;
            }
            _observedSessions.Clear();
        }
        AttachSession(null);
    }
}
