using System.IO;
using System.Globalization;
using FreeIsland;
using FreeIsland.Services;
using FreeIsland.Core.Markdown;
using FreeIsland.Core.Clips;
using FreeIsland.Core.Navigation;
using FreeIsland.Core.State;
using FreeIsland.Core.Notes;
using FreeIsland.Core.Media;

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

Assert(TabId.Media.Cycle(-1) == TabId.Speed && TabId.Speed.Cycle(1) == TabId.Media,
    "TabId cycles safely in both directions without numeric tab logic");
var islandState = new IslandPresentationState().Expand().SetFullscreenCompact(true).ShowOsd();
islandState = islandState.Collapse();
Assert(islandState.Mode == IslandMode.FullscreenNotch && islandState.IsOsdActive,
    "Island presentation transitions preserve fullscreen and OSD state across collapse");
Assert(
    AutoHidePolicy.ShouldHide(true, true, false, false) &&
    AutoHidePolicy.ShouldHide(false, false, true, true) &&
    !AutoHidePolicy.ShouldHide(false, true, false, true),
    "Auto-hide policy independently respects fullscreen and maximized-window settings");

var currentSession = new object();
var backgroundSession = new object();
var selectedSession = MediaSessionSelection.SelectPreferred(new[]
{
    new MediaSessionCandidate<object>(currentSession, true, DateTimeOffset.MinValue, true),
    new MediaSessionCandidate<object>(backgroundSession, true, DateTimeOffset.UtcNow, false)
});
Assert(ReferenceEquals(selectedSession, currentSession),
    "Media session selection keeps the current player when it is actively playing");
selectedSession = MediaSessionSelection.SelectPreferred(new[]
{
    new MediaSessionCandidate<object>(currentSession, false, DateTimeOffset.UtcNow, true),
    new MediaSessionCandidate<object>(backgroundSession, true, DateTimeOffset.UtcNow.AddMinutes(-1), false)
});
Assert(ReferenceEquals(selectedSession, backgroundSession),
    "Media session selection prefers an active player over an idle current session");

var memoryNotes = new MemoryNotesStore();
var notesModel = new NotesViewModel(memoryNotes);
notesModel.Text = "hello";
notesModel.MarkDirty();
var wrappedNote = notesModel.WrapSelection(0, 5, "**");
Assert(wrappedNote.Text == "**hello**" && wrappedNote.CaretIndex == 9,
    "Notes model wraps selected text and returns the caret position");
notesModel.Text = wrappedNote.Text;
notesModel.MarkDirty();
Assert(notesModel.SavePending() && memoryNotes.Text == "**hello**" && !notesModel.IsDirty,
    "Notes model saves through its injected store and clears dirty state");

try
{
    string atomicPath = Path.Combine(tempDir, "atomic.txt");
    AtomicFileStorage.WriteAllText(atomicPath, "before");
    AtomicFileStorage.WriteAllText(atomicPath, "after", keepBackup: true);
    Assert(
        File.ReadAllText(atomicPath) == "after" &&
        File.ReadAllText(atomicPath + ".bak") == "before",
        "AtomicFileStorage replaces files and retains a pre-write backup");

    // 1. SettingsService defaults & round-trip
    var defaults = SettingsService.Load(tempDir);
    Assert(
        defaults.FloatingTop &&
        defaults.CompactWidth == 216 &&
        Math.Abs(defaults.Opacity - 0.88) < 0.001 &&
        defaults.AutoHideFullscreen &&
        defaults.AutoHideMaximized &&
        !defaults.CaptureClipboardHistory &&
        !defaults.ReduceMotion,
        "SettingsService returns expected translucent defaults when file missing");

    var custom = new AppSettings
    {
        FloatingTop = false,
        CompactWidth = 248,
        Opacity = 0.88,
        ExpandOnHover = false,
        DynamicColor = false,
        AutoHideFullscreen = false,
        AutoHideMaximized = false,
        MonitorDeviceName = @"\\.\DISPLAY2",
        AccentHex = "#8AB4F8",
        BadgeTime = true,
        BadgeVolume = false,
        BadgeBrightness = true,
        BadgeBattery = true,
        ScrollVolume = false,
        ShowOsdPopups = false,
        CollapseDelayMs = 700,
        Use24HourClock = false,
        CaptureClipboardHistory = true,
        ClipboardHistoryRetentionDays = 7,
        ReduceMotion = true,
        HotkeyKey = "K"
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
        !reloaded.AutoHideMaximized &&
        reloaded.MonitorDeviceName == @"\\.\DISPLAY2" &&
        reloaded.AccentHex == "#8AB4F8" &&
        reloaded.BadgeTime &&
        !reloaded.BadgeVolume &&
        reloaded.BadgeBrightness &&
        reloaded.BadgeBattery &&
        !reloaded.ScrollVolume &&
        !reloaded.ShowOsdPopups &&
        reloaded.CollapseDelayMs == 700 &&
        !reloaded.Use24HourClock &&
        reloaded.CaptureClipboardHistory &&
        reloaded.ClipboardHistoryRetentionDays == 7 &&
        reloaded.ReduceMotion &&
        reloaded.HotkeyKey == "K",
        "SettingsService round-trips all AppSettings properties");

    File.WriteAllText(Path.Combine(tempDir, "settings.json"), "{\"CompactWidth\":220}");
    var upgradedSettings = SettingsService.Load(tempDir);
    Assert(
        !upgradedSettings.CaptureClipboardHistory &&
        upgradedSettings.AutoHideMaximized &&
        upgradedSettings.ClipboardHistoryRetentionDays == 0 &&
        !upgradedSettings.ReduceMotion,
        "SettingsService keeps clipboard history disabled for older settings files");

    // 2. SettingsService backup recovery and corrupt JSON fallback
    SettingsService.Save(new AppSettings { CompactWidth = 230 }, tempDir);
    File.WriteAllText(Path.Combine(tempDir, "settings.json"), "{ not valid json");
    var fallback = SettingsService.Load(tempDir);
    Assert(
        fallback.CompactWidth == 220 &&
        SettingsService.LastLoadWarning?.Contains("recovered", StringComparison.OrdinalIgnoreCase) == true,
        "SettingsService recovers a corrupt settings file from its backup");

    File.Delete(Path.Combine(tempDir, "settings.json"));
    fallback = SettingsService.Load(tempDir);
    Assert(
        fallback.CompactWidth == 220 &&
        SettingsService.LastLoadWarning?.Contains("recovered", StringComparison.OrdinalIgnoreCase) == true,
        "SettingsService restores settings when the primary file is missing");

    File.Delete(Path.Combine(tempDir, "settings.json.bak"));
    File.WriteAllText(Path.Combine(tempDir, "settings.json"), "{ still not valid json");
    fallback = SettingsService.Load(tempDir);
    Assert(
        fallback.CompactWidth == 216 && SettingsService.LastLoadWarning is not null,
        "SettingsService reports corrupt settings when no backup exists");

    File.WriteAllText(Path.Combine(tempDir, "settings.json"), "{\"AccentHex\":\"not-a-color\",\"CompactWidth\":9999,\"HotkeyKey\":\"Q\"}");
    var sanitized = SettingsService.Load(tempDir);
    Assert(sanitized.AccentHex == "#FFFFFF" && sanitized.CompactWidth == 280 && sanitized.HotkeyKey == "I",
        "SettingsService sanitizes invalid accent, width, and hotkey values");

    string protectedDir = Path.Combine(tempDir, "failed-load-protection");
    Directory.CreateDirectory(protectedDir);
    string protectedNotes = Path.Combine(protectedDir, "notes.txt");
    Directory.CreateDirectory(protectedNotes);
    _ = NotesService.Load(protectedDir);
    bool notesOverwriteBlocked = false;
    try { NotesService.Save("replacement", protectedDir); }
    catch (IOException) { notesOverwriteBlocked = true; }
    Assert(notesOverwriteBlocked, "NotesService blocks writes after a failed load");

    string protectedClips = Path.Combine(protectedDir, "clips.json");
    File.WriteAllText(protectedClips, "{ unreadable json");
    _ = ClipStorageService.Load(protectedDir);
    bool clipOverwriteBlocked = false;
    try { ClipStorageService.Save([], protectedDir); }
    catch (IOException) { clipOverwriteBlocked = true; }
    Assert(clipOverwriteBlocked && File.ReadAllText(protectedClips) == "{ unreadable json",
        "ClipStorageService preserves unreadable history instead of overwriting it");

    string protectedShelf = Path.Combine(protectedDir, "shelf.json");
    File.WriteAllText(protectedShelf, "{ unreadable json");
    _ = ShelfStorageService.Load(protectedDir);
    ShelfStorageService.Save([], protectedDir);
    Assert(File.ReadAllText(protectedShelf) == "{ unreadable json",
        "ShelfStorageService preserves unreadable data instead of overwriting it");

    // 3. ClipStorageService round-trip & pinned flag
    var copiedAt = DateTimeOffset.UtcNow.AddHours(-2);
    var clips = new List<ClipItem>
    {
        new("pinned snippet", "pinned snippet\nline 2", IsPinned: true, CopiedAtUtc: copiedAt),
        new("recent snippet", "recent snippet", IsPinned: false)
    };
    ClipStorageService.Save(clips, tempDir);
    var loadedClips = ClipStorageService.Load(tempDir);
    Assert(
        loadedClips.Count == 2 &&
        loadedClips[0].IsPinned &&
        loadedClips[0].FullText == "pinned snippet\nline 2" &&
        loadedClips[0].CopiedAtUtc == copiedAt &&
        !loadedClips[1].IsPinned,
        "ClipStorageService round-trips pinned and unpinned ClipItems");
    Assert(
        ClipStorageService.IsExpired(
            new ClipItem("old pinned", "old pinned", IsPinned: true, CopiedAtUtc: DateTimeOffset.UtcNow.AddDays(-8)),
            7,
            DateTimeOffset.UtcNow) &&
        !ClipStorageService.IsExpired(
            new ClipItem("recent", "recent", CopiedAtUtc: DateTimeOffset.UtcNow),
            7,
            DateTimeOffset.UtcNow) &&
        !ClipStorageService.IsExpired(
            new ClipItem("never", "never", CopiedAtUtc: DateTimeOffset.UtcNow.AddYears(-1)),
            0,
            DateTimeOffset.UtcNow),
        "ClipStorageService expires old pinned and unpinned clips only when retention is enabled");

    var clipRules = new ClipHistoryService(maxItems: 3);
    var managedClips = clipRules.Add([], "first\nline", copiedAt);
    managedClips = clipRules.Add(managedClips, "second", copiedAt.AddMinutes(1));
    managedClips = clipRules.TogglePin(managedClips, "first\nline");
    managedClips = clipRules.Add(managedClips, "first\nline", copiedAt.AddMinutes(2));
    Assert(managedClips.Count == 2 && managedClips[0].IsPinned &&
        managedClips[0].CopiedAtUtc == copiedAt.AddMinutes(2) && managedClips[0].Preview == "first line",
        "ClipHistoryService deduplicates, updates timestamps, and preserves pin ordering");
    managedClips = clipRules.Add(managedClips, "third", copiedAt.AddMinutes(3));
    managedClips = clipRules.Add(managedClips, "fourth", copiedAt.AddMinutes(4));
    Assert(managedClips.Count == 3 && managedClips[0].IsPinned &&
        !managedClips.Any(clip => clip.FullText == "second"),
        "ClipHistoryService trims the oldest unpinned clip while retaining pinned items");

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

    // 6. ShelfStorageService round-trip, corrupt fallback, and byte formatting
    var shelfItems = new List<ShelfStoredItem>
    {
        new(@"C:\Users\me\Desktop\report.pdf", IsManagedTemp: false),
        new(@"C:\Users\me\AppData\Local\FreeIsland\ShelfDrops\clip_1.png", IsManagedTemp: true)
    };
    ShelfStorageService.Save(shelfItems, tempDir);
    var loadedShelf = ShelfStorageService.Load(tempDir);
    Assert(
        loadedShelf.Count == 2 &&
        loadedShelf[0].FullPath.EndsWith("report.pdf", StringComparison.OrdinalIgnoreCase) &&
        !loadedShelf[0].IsManagedTemp &&
        loadedShelf[1].IsManagedTemp,
        "ShelfStorageService round-trips ShelfStoredItem list");

    File.WriteAllText(Path.Combine(tempDir, "shelf.json"), "{ invalid json");
    Assert(ShelfStorageService.Load(tempDir).Count == 0, "ShelfStorageService falls back to empty list on corrupt JSON");

    var originalCulture = CultureInfo.CurrentCulture;
    try
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        Assert(
            ShelfStorageService.FormatBytes(512) == "512 B" &&
            ShelfStorageService.FormatBytes(1536) == "1,5 KB" &&
            ShelfStorageService.FormatBytes(2 * 1024 * 1024) == "2 MB",
            "ShelfStorageService.FormatBytes follows the current culture");
    }
    finally { CultureInfo.CurrentCulture = originalCulture; }

    // 7. Service lifecycle sanity (FullscreenService, LockKeyService)
    using (var fs = new FullscreenService())
    {
        Assert(!fs.IsFullscreen && !fs.IsMaximized, "FullscreenService starts with fullscreen and maximized states clear");
    }
    using (var lk = new LockKeyService())
    {
        Assert(lk is not null, "LockKeyService constructs and disposes cleanly");
    }

    // 8. SpeedTestService math & formatting
    Assert(
        Math.Abs(SpeedTestService.BytesToMbps(12_500_000, 1.0) - 100.0) < 0.001 &&
        SpeedTestService.BytesToMbps(0, 1.0) == 0 &&
        SpeedTestService.BytesToMbps(1000, 0) == 0,
        "SpeedTestService.BytesToMbps converts bytes/sec to Mbps and guards invalid inputs");

    var formatCulture = CultureInfo.CurrentCulture;
    try
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
        Assert(
        SpeedTestService.FormatPingMs(8.42) == "8,4" &&
        SpeedTestService.FormatPingMs(24.7) == "25" &&
        SpeedTestService.FormatSpeedMbps(42.38) == "42,4" &&
        SpeedTestService.FormatSpeedMbps(154.9) == "155",
        "SpeedTestService formatting helpers follow the current culture");
    }
    finally { CultureInfo.CurrentCulture = formatCulture; }

    // 9. Notes stats helper
    Assert(
        MainWindow.CountNoteStats("") == (0, 0) &&
        MainWindow.CountNoteStats("hello") == (5, 1) &&
        MainWindow.CountNoteStats("a\nb\nc") == (5, 3),
        "MainWindow.CountNoteStats counts characters and lines accurately");

    // 10. MarkdownService parsing, checklist toggle, and smart Enter
    var mdSample = "# Title\n- [ ] first task\n- [x] done\n> quote\n```cs\nvar x = 1;\n```\n1. item";
    var blocks = MarkdownService.ParseBlocks(mdSample);
    Assert(
        blocks.Count == 6 &&
        blocks[0] is MarkdownHeading { Level: 1, Text: "Title" } &&
        blocks[1] is MarkdownChecklistItem { LineIndex: 1, IsChecked: false, Text: "first task" } &&
        blocks[2] is MarkdownChecklistItem { LineIndex: 2, IsChecked: true, Text: "done" } &&
        blocks[3] is MarkdownQuote { Text: "quote" } &&
        blocks[4] is MarkdownCodeBlock { Language: "cs", Code: "var x = 1;" } &&
        blocks[5] is MarkdownNumberedItem { Number: 1, Text: "item" },
        "MarkdownService.ParseBlocks parses headings, checklists, quotes, code blocks, and lists");

    var inlines = MarkdownService.ParseInlines("Hello **bold** *italic* `code` [site](https://example.com)");
    Assert(
        inlines.Any(i => i.Kind == MarkdownInlineKind.Bold && i.Text == "bold") &&
        inlines.Any(i => i.Kind == MarkdownInlineKind.Italic && i.Text == "italic") &&
        inlines.Any(i => i.Kind == MarkdownInlineKind.Code && i.Text == "code") &&
        inlines.Any(i => i.Kind == MarkdownInlineKind.Link && i.Text == "site" && i.Url == "https://example.com"),
        "MarkdownService.ParseInlines parses bold, italic, code, and links");

    var codeSafeInlines = MarkdownService.ParseInlines("my_var_name __init__ https://example.com/path.");
    Assert(codeSafeInlines.All(i => i.Kind is not MarkdownInlineKind.Italic and not MarkdownInlineKind.Bold) &&
        codeSafeInlines.Any(i => i.Kind == MarkdownInlineKind.Link && i.Url == "https://example.com/path") &&
        codeSafeInlines.Any(i => i.Kind == MarkdownInlineKind.Text && i.Text.Contains('.')),
        "MarkdownService preserves identifier underscores and trims URL punctuation");

    string toggled = MarkdownService.ToggleChecklistLine("- [ ] task one\n- [x] task two", 0);
    Assert(toggled == "- [x] task one\n- [x] task two", "MarkdownService.ToggleChecklistLine toggles checklist state on target line");

    var smartEnter = MarkdownService.TryHandleSmartEnter("- [ ] buy milk", 14);
    Assert(
        smartEnter is { } se && se.NewText == "- [ ] buy milk\n- [ ] " && se.NewCaretIndex == se.NewText.Length,
        "MarkdownService.TryHandleSmartEnter continues checklist items on Enter");

    var smartExit = MarkdownService.TryHandleSmartEnter("- [ ] ", 6);
    Assert(
        smartExit is { } sx && sx.NewText == string.Empty && sx.NewCaretIndex == 0,
        "MarkdownService.TryHandleSmartEnter exits empty list item on Enter");
}
finally
{
    try { Directory.Delete(tempDir, recursive: true); } catch { }
}

Console.WriteLine($"\nSummary: {passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;

sealed class MemoryNotesStore : INotesStore
{
    public string Text { get; private set; } = string.Empty;
    public NotesLoadResult Load() => new(Text);
    public void Save(string text) => Text = text;
}
