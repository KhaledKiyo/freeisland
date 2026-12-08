using System.Windows.Media.Imaging;
using FreeIsland.Core.Clips;
using FreeIsland.Core.Notes;

namespace FreeIsland.Services;

/// <summary>Manual composition root for the app's platform services and persistence adapters.</summary>
public sealed class ApplicationServices : IApplicationServices
{
    private readonly IDisposable[] _disposables;
    private bool _disposed;

    public ApplicationServices()
        : this(
            new MediaService(),
            new AudioService(),
            new BrightnessService(),
            new ClipboardService(),
            new FullscreenService(),
            new LockKeyService(),
            new HotkeyService(),
            new SpeedTestService(),
            new LocalClipHistoryStore(),
            new LocalNotesStore(),
            new LocalShelfStore(),
            new LocalPinnedAppsStore())
    {
    }

    public ApplicationServices(
        IMediaSessionService media,
        IAudioController audio,
        IBrightnessController brightness,
        IClipboardMonitor clipboard,
        IFullscreenMonitor fullscreen,
        ILockKeyMonitor lockKeys,
        IGlobalHotkey hotkey,
        ISpeedTestRunner speedTest,
        IClipHistoryStore clips,
        INotesStore notes,
        IShelfStore shelf,
        IPinnedAppsStore apps)
    {
        Media = media;
        Audio = audio;
        Brightness = brightness;
        Clipboard = clipboard;
        Fullscreen = fullscreen;
        LockKeys = lockKeys;
        Hotkey = hotkey;
        SpeedTest = speedTest;
        Clips = clips;
        Notes = notes;
        Shelf = shelf;
        Apps = apps;
        _disposables = [media, audio, brightness, clipboard, fullscreen, lockKeys, hotkey, speedTest];
    }

    public IMediaSessionService Media { get; }
    public IAudioController Audio { get; }
    public IBrightnessController Brightness { get; }
    public IClipboardMonitor Clipboard { get; }
    public IFullscreenMonitor Fullscreen { get; }
    public ILockKeyMonitor LockKeys { get; }
    public IGlobalHotkey Hotkey { get; }
    public ISpeedTestRunner SpeedTest { get; }
    public IClipHistoryStore Clips { get; }
    public INotesStore Notes { get; }
    public IShelfStore Shelf { get; }
    public IPinnedAppsStore Apps { get; }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        for (int i = _disposables.Length - 1; i >= 0; i--)
            _disposables[i].Dispose();
    }
}

public sealed class LocalClipHistoryStore : IClipHistoryStore
{
    public ClipHistoryLoadResult Load() => ClipStorageService.LoadWithStatus();
    public Task SaveAsync(IEnumerable<ClipItem> clips) => ClipStorageService.SaveAsync(clips);
}

public sealed class LocalNotesStore : INotesStore
{
    public NotesLoadResult Load() => NotesService.LoadWithStatus();
    public void Save(string text) => NotesService.Save(text);
}

public sealed class LocalShelfStore : IShelfStore
{
    public ShelfLoadResult Load() => ShelfStorageService.LoadWithStatus();
    public bool Save(IEnumerable<ShelfStoredItem> items) => ShelfStorageService.Save(items);
    public string? SaveClipboardImage(BitmapSource image) => ShelfStorageService.SaveClipboardImage(image);
    public void CleanupManagedFile(string path) => ShelfStorageService.CleanupManagedFile(path);
    public string FormatBytes(long bytes) => ShelfStorageService.FormatBytes(bytes);
}

public sealed class LocalPinnedAppsStore : IPinnedAppsStore
{
    public PinnedAppsLoadResult Load() => AppShortcutService.LoadWithStatus();
    public PinnedAppsSaveResult Save(IEnumerable<PinnedAppItem> apps) => AppShortcutService.Save(apps);
}
