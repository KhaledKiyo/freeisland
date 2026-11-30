using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FreeIsland.Services;

public sealed class AppSettings
{
    public bool FloatingTop { get; set; } = true;
    public double CompactWidth { get; set; } = 216;
    public double Opacity { get; set; } = 0.88;
    public bool ExpandOnHover { get; set; } = true;
    public bool DynamicColor { get; set; } = true;
    public bool AutoHideFullscreen { get; set; } = true;
    public bool AutoHideMaximized { get; set; } = true;
    public string MonitorDeviceName { get; set; } = string.Empty;
    public string AccentHex { get; set; } = "#FFFFFF";
    public bool BadgeTime { get; set; }
    public bool BadgeVolume { get; set; }
    public bool BadgeBrightness { get; set; }
    public bool BadgeBattery { get; set; }
    public bool ScrollVolume { get; set; } = true;
    public bool ShowOsdPopups { get; set; } = true;
    public int CollapseDelayMs { get; set; } = 320;
    public bool Use24HourClock { get; set; } = true;
    public bool CaptureClipboardHistory { get; set; }
    public int ClipboardHistoryRetentionDays { get; set; }
    public bool ReduceMotion { get; set; }
    public string HotkeyKey { get; set; } = "I";
}

public static class SettingsService
{
    private static readonly string SettingsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FreeIsland");

    private static readonly string SettingsPath = Path.Combine(SettingsDir, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    public static string? LastLoadWarning { get; private set; }

    public static AppSettings Load(string? baseDir = null)
    {
        var path = baseDir is null ? SettingsPath : Path.Combine(baseDir, "settings.json");
        LastLoadWarning = null;
        if (!File.Exists(path) && !File.Exists(path + ".bak")) return new AppSettings();

        try
        {
            return Sanitize(DeserializeSettings(File.ReadAllText(path)));
        }
        catch (Exception primaryError) when (IsSettingsReadError(primaryError))
        {
            string backupPath = path + ".bak";
            try
            {
                if (File.Exists(backupPath))
                {
                    string backupJson = File.ReadAllText(backupPath);
                    var recovered = Sanitize(DeserializeSettings(backupJson));
                    try
                    {
                        AtomicFileStorage.WriteAllText(path, backupJson);
                        LastLoadWarning = "Settings were recovered from the backup file.";
                    }
                    catch (Exception restoreError) when (restoreError is IOException or UnauthorizedAccessException)
                    {
                        LastLoadWarning = $"Settings were recovered from backup but could not be restored: {restoreError.Message}";
                    }

                    return recovered;
                }
            }
            catch (Exception backupError) when (IsSettingsReadError(backupError))
            {
                LastLoadWarning = $"Settings and backup could not be read. Defaults were loaded. {backupError.Message}";
                return new AppSettings();
            }

            LastLoadWarning = $"Settings could not be read and no valid backup was found. Defaults were loaded. {primaryError.Message}";
        }

        return new AppSettings();
    }

    public static void Save(AppSettings settings, string? baseDir = null)
    {
        var dir = baseDir ?? SettingsDir;
        var path = Path.Combine(dir, "settings.json");
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        AtomicFileStorage.WriteAllText(path, json, keepBackup: true);
    }

    private static AppSettings DeserializeSettings(string json) =>
        JsonSerializer.Deserialize<AppSettings>(json)
        ?? throw new JsonException("The settings file did not contain a settings object.");

    private static AppSettings Sanitize(AppSettings settings)
    {
        var defaults = new AppSettings();
        settings.CompactWidth = double.IsFinite(settings.CompactWidth)
            ? Math.Clamp(settings.CompactWidth, 100, 280)
            : defaults.CompactWidth;
        settings.Opacity = double.IsFinite(settings.Opacity)
            ? Math.Clamp(settings.Opacity, 0.8, 1.0)
            : defaults.Opacity;
        settings.CollapseDelayMs = Math.Clamp(settings.CollapseDelayMs, 120, 1200);
        settings.ClipboardHistoryRetentionDays = Math.Clamp(settings.ClipboardHistoryRetentionDays, 0, 3650);
        string accentHex = settings.AccentHex ?? string.Empty;
        settings.AccentHex = Regex.IsMatch(accentHex, "^#[0-9A-Fa-f]{6}$")
            ? accentHex
            : defaults.AccentHex;
        if (settings.MonitorDeviceName is null)
            settings.MonitorDeviceName = string.Empty;
        string hotkeyKey = settings.HotkeyKey?.Trim().ToUpperInvariant() ?? string.Empty;
        settings.HotkeyKey = hotkeyKey is "I" or "J" or "K" ? hotkeyKey : defaults.HotkeyKey;
        return settings;
    }

    private static bool IsSettingsReadError(Exception error) =>
        error is IOException or UnauthorizedAccessException or JsonException;
}
