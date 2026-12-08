using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using FreeIsland.Services;
using ShapePath = System.Windows.Shapes.Path;

namespace FreeIsland.Views;

public partial class MediaPlayerView : UserControl
{
    private readonly DispatcherTimer _actionErrorTimer;
    private MediaInfo? _currentInfo;
    private string? _actionError;

    public MediaPlayerView()
    {
        InitializeComponent();

        _actionErrorTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _actionErrorTimer.Tick += (_, _) =>
        {
            _actionErrorTimer.Stop();
            _actionError = null;
            UpdateStatusText();
        };

        PlayPauseBtn.Click += (sender, args) => PlayPauseRequested?.Invoke(sender, args);
        PrevMediaBtn.Click += (sender, args) => PreviousRequested?.Invoke(sender, args);
        NextMediaBtn.Click += (sender, args) => NextRequested?.Invoke(sender, args);
    }

    public event RoutedEventHandler? PlayPauseRequested;
    public event RoutedEventHandler? PreviousRequested;
    public event RoutedEventHandler? NextRequested;

    public Grid MediaPanel => MediaPanelRoot;
    public Image AlbumArtImage => ExpandedAlbumArt;
    public Grid TitleHost => MediaTitleHost;
    public TextBlock TitleText => MediaTitleText;
    public TextBlock ArtistText => MediaArtistText;
    public TextBlock ContextText => MediaContextText;
    public TranslateTransform TitleScrollTransform => MediaTitleScrollTransform;
    public Button PreviousButton => PrevMediaBtn;
    public Button PlayPauseButton => PlayPauseBtn;
    public Button NextButton => NextMediaBtn;
    public ShapePath PlayPath => PlayIcon;
    public ShapePath PausePath => PauseIcon;
    public WaveformTimeline Timeline => WaveTimeline;

    public bool WouldMetadataChange(MediaInfo info)
    {
        string artistText = !info.HasSession
            ? "Start a media player"
            : string.IsNullOrWhiteSpace(info.Artist) ? "Artist unavailable" : info.Artist;
        bool titleChanged = !string.Equals(TitleText.Text, info.Title, StringComparison.Ordinal);
        bool artistChanged = !string.Equals(ArtistText.Text, artistText, StringComparison.Ordinal);
        bool statusChanged = _currentInfo?.HasSession != info.HasSession ||
                             !string.Equals(_currentInfo?.StatusMessage, info.StatusMessage, StringComparison.Ordinal);
        bool sourceChanged = !string.Equals(_currentInfo?.SourceAppUserModelId, info.SourceAppUserModelId, StringComparison.Ordinal);
        bool artChanged = info.AlbumArtIdentity is { } identity
            ? !string.Equals(_currentInfo?.AlbumArtIdentity, identity, StringComparison.Ordinal)
            : !ReferenceEquals(AlbumArtImage.Source, info.AlbumArt);
        return titleChanged || artistChanged || statusChanged || sourceChanged || artChanged;
    }

    public bool WouldAlbumArtChange(MediaInfo info) => info.AlbumArtIdentity is { } identity
        ? !string.Equals(_currentInfo?.AlbumArtIdentity, identity, StringComparison.Ordinal)
        : !ReferenceEquals(AlbumArtImage.Source, info.AlbumArt);

    public FrameworkElement[] GetMetadataVisuals() =>
    [
        TitleText,
        ArtistText,
        ContextText,
        AlbumArtImage
    ];

    public void ApplySnapshot(MediaInfo info)
    {
        bool artChanged = WouldAlbumArtChange(info);
        if (!string.Equals(TitleText.Text, info.Title, StringComparison.Ordinal))
            TitleText.Text = info.Title;

        string artistText = !info.HasSession
            ? "Start a media player"
            : string.IsNullOrWhiteSpace(info.Artist) ? "Artist unavailable" : info.Artist;
        ArtistText.Text = artistText;
        ArtistText.Foreground = new SolidColorBrush(Color.FromRgb(138, 138, 138));
        ArtistText.ToolTip = info.HasSession
            ? (string.IsNullOrWhiteSpace(info.Artist) ? null : info.Artist)
            : "Start a player that supports Windows media controls.";
        UpdateStatusText();

        PlayPath.Visibility = info.IsPlaying ? Visibility.Collapsed : Visibility.Visible;
        PausePath.Visibility = info.IsPlaying ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(PlayPauseButton, info.IsPlaying ? "Pause media" : "Play media");
        PreviousButton.IsEnabled = info.CanPrevious;
        PreviousButton.ToolTip = info.CanPrevious ? "Previous" : "Not available for this player";
        PlayPauseButton.IsEnabled = info.CanPlayPause;
        PlayPauseButton.ToolTip = info.CanPlayPause
            ? info.IsPlaying ? "Pause" : "Play"
            : "Not available for this player";
        NextButton.IsEnabled = info.CanNext;
        NextButton.ToolTip = info.CanNext ? "Next" : "Not available for this player";

        if (artChanged)
            AlbumArtImage.Source = info.AlbumArt;
        _currentInfo = info;
    }

    public void ShowActionError(string action, Exception exception)
    {
        _actionError = $"Couldn't {action}. Try again.";
        UpdateStatusText();
        ContextText.ToolTip = exception.Message;
        _actionErrorTimer.Stop();
        _actionErrorTimer.Start();
    }

    public void ApplyAccentBrush(Brush brush) => PlayPauseButton.Background = brush;

    private void UpdateStatusText()
    {
        MediaInfo? info = _currentInfo;
        string? statusText = null;
        bool isError = false;
        if (!string.IsNullOrWhiteSpace(_actionError))
        {
            statusText = _actionError;
            isError = true;
        }
        else if (info is not null && !info.HasSession)
        {
            isError = ContainsStatus(info.StatusMessage, "could not") ||
                      ContainsStatus(info.StatusMessage, "unavailable");
            if (isError)
                statusText = "Media controls unavailable";
        }
        else if (ContainsStatus(info?.StatusMessage, "not provided track details"))
        {
            statusText = "Track details unavailable";
        }
        else if (ContainsStatus(info?.StatusMessage, "initializing") ||
                 ContainsStatus(info?.StatusMessage, "reconnecting") ||
                 ContainsStatus(info?.StatusMessage, "waiting for"))
        {
            statusText = "Connecting to player…";
        }
        else if (ContainsStatus(info?.StatusMessage, "temporarily unavailable"))
        {
            statusText = "Player temporarily unavailable";
            isError = true;
        }
        else if (!string.IsNullOrWhiteSpace(info?.StatusMessage))
        {
            statusText = "Player status unavailable";
        }

        string? source = FormatMediaSourceName(info?.SourceAppUserModelId);
        string? text = statusText ?? (source is null ? null : $"via {source}");
        ContextText.Text = text ?? string.Empty;
        ContextText.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        ContextText.Foreground = isError
            ? new SolidColorBrush(Color.FromRgb(252, 165, 165))
            : new SolidColorBrush(Color.FromRgb(115, 115, 115));
        ContextText.ToolTip = _actionError is not null
            ? _actionError
            : info?.StatusMessage ?? (source is null ? null : $"Media from {source}");
        AutomationProperties.SetName(
            ContextText,
            statusText ?? (source is null ? string.Empty : $"Media from {source}"));
    }

    private static bool ContainsStatus(string? message, string phrase) =>
        message?.Contains(phrase, StringComparison.OrdinalIgnoreCase) == true;

    private static string? FormatMediaSourceName(string? appUserModelId)
    {
        if (string.IsNullOrWhiteSpace(appUserModelId)) return null;

        string source = appUserModelId.Split('!')[0];
        int packageSuffix = source.IndexOf('_');
        if (packageSuffix > 0)
            source = source[..packageSuffix];
        source = System.IO.Path.GetFileNameWithoutExtension(source);
        if (source.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase))
            source = source["Microsoft.".Length..];

        return source.ToLowerInvariant() switch
        {
            "zunemusic" => "Media Player",
            "microsoftedge" or "msedge" => "Edge",
            "chrome" => "Chrome",
            "firefox" => "Firefox",
            "spotify" => "Spotify",
            "vlc" => "VLC",
            _ => source.Replace('.', ' ').Replace('_', ' ').Trim()
        };
    }
}
