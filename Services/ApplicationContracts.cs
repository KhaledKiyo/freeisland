using System.Windows;
using System.Windows.Media.Imaging;
using FreeIsland.Core.Clips;

namespace FreeIsland.Services;

public interface IMediaSessionService : IDisposable
{
    event Action<MediaInfo>? MediaChanged;
    Task InitializeAsync();
    Task RefreshAsync();
    Task TogglePlayPauseAsync();
    Task NextAsync();
    Task PreviousAsync();
    Task SeekAsync(TimeSpan position);
}

public interface IAudioController : IDisposable
{
    event Action<int, bool>? VolumeChanged;
    bool IsInitialized { get; }
    string? InitializationError { get; }
    void Initialize();
    IReadOnlyList<AudioOutputDevice> GetOutputDevices();
    string? GetDefaultOutputDeviceId();
    void SetDefaultOutputDevice(string deviceId);
    float GetAudioPeak();
    (int VolumePercent, bool IsMuted) GetVolumeState();
    void SetVolume(int percent);
    void ToggleMute();
}

public interface IBrightnessController : IDisposable
{
    bool IsSupported { get; }
    string UnsupportedReason { get; }
    event Action<int>? BrightnessChanged;
    event Action<string>? OperationFailed;
    void Initialize(IntPtr hwnd);
    void Refresh(IntPtr hwnd);
    void SetPollingEnabled(bool enabled);
    bool TryGetBrightness(out int brightness);
    void SetBrightness(int percent);
}

public interface IClipboardMonitor : IDisposable
{
    event Action<string>? TextCopied;
    bool IsMonitoring { get; }
    void Initialize(Window window);
    bool SetMonitoring(bool enabled);
    bool CopyText(string text);
}

public interface IFullscreenMonitor : IDisposable
{
    bool IsFullscreen { get; }
    bool IsMaximized { get; }
    event Action? DisplayStateChanged;
    void Initialize(Window window);
}

public interface ILockKeyMonitor : IDisposable
{
    event Action<string, bool>? LockKeyChanged;
    void Initialize();
}

public interface IGlobalHotkey : IDisposable
{
    event Action? HotkeyPressed;
    string? RegistrationError { get; }
    void Initialize(Window window, string key = "I");
}

public interface ISpeedTestRunner : IDisposable
{
    Task<SpeedTestProgress> RunAsync(IProgress<SpeedTestProgress>? progress, CancellationToken cancellationToken);
}

public interface IClipHistoryStore
{
    ClipHistoryLoadResult Load();
    Task SaveAsync(IEnumerable<ClipItem> clips);
}

public interface IShelfStore
{
    ShelfLoadResult Load();
    bool Save(IEnumerable<ShelfStoredItem> items);
    string? SaveClipboardImage(BitmapSource image);
    void CleanupManagedFile(string path);
    string FormatBytes(long bytes);
}

public interface IPinnedAppsStore
{
    PinnedAppsLoadResult Load();
    PinnedAppsSaveResult Save(IEnumerable<PinnedAppItem> apps);
}

public interface IApplicationServices : IDisposable
{
    IMediaSessionService Media { get; }
    IAudioController Audio { get; }
    IBrightnessController Brightness { get; }
    IClipboardMonitor Clipboard { get; }
    IFullscreenMonitor Fullscreen { get; }
    ILockKeyMonitor LockKeys { get; }
    IGlobalHotkey Hotkey { get; }
    ISpeedTestRunner SpeedTest { get; }
    IClipHistoryStore Clips { get; }
    INotesStore Notes { get; }
    IShelfStore Shelf { get; }
    IPinnedAppsStore Apps { get; }
}
