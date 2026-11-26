using System.IO;
using System.Text.Json;

namespace FreeIsland.Services;

public sealed record PinnedAppItem(string Name, string ExecutablePath);

public static class AppShortcutService
{
    private static readonly string AppsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FreeIsland");

    private static readonly string AppsPath = Path.Combine(AppsDir, "apps.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static List<PinnedAppItem> Load(string? baseDir = null)
    {
        var path = baseDir is null ? AppsPath : Path.Combine(baseDir, "apps.json");
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var loaded = JsonSerializer.Deserialize<List<PinnedAppItem>>(json);
                if (loaded is not null) return loaded;
            }
        }
        catch
        {
            // Fallback to empty list
        }
        return [];
    }

    public static void Save(IEnumerable<PinnedAppItem> apps, string? baseDir = null)
    {
        var dir = baseDir ?? AppsDir;
        var path = Path.Combine(dir, "apps.json");
        try
        {
            Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(apps.ToList(), JsonOptions);
            File.WriteAllText(path, json);
        }
        catch
        {
            // Ignore write errors
        }
    }
}
