using System.IO;
using FreeIsland;
using FreeIsland.Services;

int passed = 0;
int failed = 0;

void Assert(bool condition, string name)
{
    if (condition)
    {
        passed++;
        Console.WriteLine($"[PASS] {name}");
    }
    else
    {
        failed++;
        Console.Error.WriteLine($"[FAIL] {name}");
    }
}

string tempDir = Path.Combine(Path.GetTempPath(), $"FreeIslandTests_{Guid.NewGuid():N}");
Directory.CreateDirectory(tempDir);

try
{
    // 1. SettingsService defaults & round-trip
    var defaults = SettingsService.Load(tempDir);
    Assert(defaults.FloatingTop && defaults.CompactWidth == 216 && defaults.AutoHideFullscreen, "SettingsService returns expected defaults when file missing");

    var custom = new AppSettings
    {
        FloatingTop = false,
        CompactWidth = 248,
        Opacity = 0.88,
        ExpandOnHover = false,
        DynamicColor = false,
        AutoHideFullscreen = false,
        MonitorDeviceName = @"\\.\DISPLAY2",
        AccentHex = "#8AB4F8",
        BadgeTime = true,
        BadgeVolume = false,
        BadgeBrightness = true,
        BadgeBattery = true,
        ScrollVolume = false,
        ShowOsdPopups = false,
        CollapseDelayMs = 700,
        Use24HourClock = false
    };
    SettingsService.Save(custom, tempDir);
    var reloaded = SettingsService.Load(tempDir);
    Assert(
        !reloaded.FloatingTop &&
        reloaded.CompactWidth == 248 &&
        Math.Abs(reloaded.Opacity - 0.88) < 0.001 &&
        !reloaded.ExpandOnHover &&
        !reloaded.DynamicColor &&
        !reloaded.AutoHideFullscreen &&
        reloaded.MonitorDeviceName == @"\\.\DISPLAY2" &&
        reloaded.AccentHex == "#8AB4F8" &&
        reloaded.BadgeTime &&
        !reloaded.BadgeVolume &&
        reloaded.BadgeBrightness &&
        reloaded.BadgeBattery &&
        !reloaded.ScrollVolume &&
        !reloaded.ShowOsdPopups &&
        reloaded.CollapseDelayMs == 700 &&
        !reloaded.Use24HourClock,
        "SettingsService round-trips all AppSettings properties");

    // 2. SettingsService corrupt JSON fallback
    File.WriteAllText(Path.Combine(tempDir, "settings.json"), "{ not valid json");
    var fallback = SettingsService.Load(tempDir);
    Assert(fallback.CompactWidth == 216, "SettingsService falls back to defaults on corrupt JSON");

    // 3. ClipStorageService round-trip & pinned flag
    var clips = new List<ClipItem>
    {
        new("pinned snippet", "pinned snippet\nline 2", IsPinned: true),
        new("recent snippet", "recent snippet", IsPinned: false)
    };
    ClipStorageService.Save(clips, tempDir);
    var loadedClips = ClipStorageService.Load(tempDir);
    Assert(
        loadedClips.Count == 2 &&
        loadedClips[0].IsPinned &&
        loadedClips[0].FullText == "pinned snippet\nline 2" &&
        !loadedClips[1].IsPinned,
        "ClipStorageService round-trips pinned and unpinned ClipItems");

    // 4. NotesService round-trip
    Assert(NotesService.Load(tempDir) == string.Empty, "NotesService returns empty string when notes.txt missing");
    NotesService.Save("todo:\n- ship FreeIsland", tempDir);
    Assert(NotesService.Load(tempDir) == "todo:\n- ship FreeIsland", "NotesService round-trips note text");

    // 5. AppShortcutService round-trip
    var apps = new List<PinnedAppItem>
    {
        new("Notepad", @"C:\Windows\System32\notepad.exe"),
        new("Terminal", @"C:\Users\me\AppData\Local\Microsoft\WindowsApps\wt.exe")
    };
    AppShortcutService.Save(apps, tempDir);
    var loadedApps = AppShortcutService.Load(tempDir);
    Assert(
        loadedApps.Count == 2 &&
        loadedApps[0].Name == "Notepad" &&
        loadedApps[1].ExecutablePath.EndsWith("wt.exe", StringComparison.OrdinalIgnoreCase),
        "AppShortcutService round-trips pinned apps");

    // 5. Service lifecycle sanity (FullscreenService, LockKeyService)
    using (var fs = new FullscreenService())
    {
        Assert(!fs.IsFullscreen, "FullscreenService starts with IsFullscreen = false");
    }
    using (var lk = new LockKeyService())
    {
        Assert(true, "LockKeyService constructs and disposes cleanly");
    }
}
finally
{
    try { Directory.Delete(tempDir, recursive: true); } catch { }
}

Console.WriteLine($"\nSummary: {passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;
