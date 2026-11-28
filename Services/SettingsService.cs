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
}

public static class SettingsService
{
    private static readonly string SettingsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FreeIsland");

    private static readonly string SettingsPath = Path.Combine(SettingsDir, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static AppSettings Load(string? baseDir = null)
    {
        var path = baseDir is null ? SettingsPath : Path.Combine(baseDir, "settings.json");
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded is not null) return loaded;
            }
        }
        catch
        {
            // Fallback to defaults
        }

        return new AppSettings();
    }

    public static void Save(AppSettings settings, string? baseDir = null)
    {
        var dir = baseDir ?? SettingsDir;
        var path = Path.Combine(dir, "settings.json");
        try
        {
            Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(path, json);
        }
        catch
        {
            // Ignore write errors
        }
    }
}
