using System.IO;
using System.Text.Json;

namespace FreeIsland.Services;

public sealed class AppSettings
{
    public bool FloatingTop { get; set; } = true;
    public double CompactWidth { get; set; } = 216;
    public double Opacity { get; set; } = 0.88;
    public bool ExpandOnHover { get; set; } = true;
    public bool DynamicColor { get; set; } = true;
    public bool AutoHideFullscreen { get; set; } = true;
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
            return DeserializeSettings(File.ReadAllText(path));
        }
        catch (Exception primaryError) when (IsSettingsReadError(primaryError))
        {
            string backupPath = path + ".bak";
            try
            {
                if (File.Exists(backupPath))
                {
                    string backupJson = File.ReadAllText(backupPath);
                    var recovered = DeserializeSettings(backupJson);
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

    private static bool IsSettingsReadError(Exception error) =>
        error is IOException or UnauthorizedAccessException or JsonException;
}
