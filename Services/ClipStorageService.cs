using System.IO;
using System.Text.Json;

namespace FreeIsland.Services;

public static class ClipStorageService
{
    private static readonly string ClipsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FreeIsland");

    private static readonly string ClipsPath = Path.Combine(ClipsDir, "clips.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static bool IsExpired(ClipItem clip, int retentionDays, DateTimeOffset nowUtc) =>
        retentionDays > 0 &&
        clip.CopiedAtUtc != default &&
        clip.CopiedAtUtc < nowUtc.AddDays(-retentionDays);

    public static List<ClipItem> Load(string? baseDir = null)
    {
        var path = baseDir is null ? ClipsPath : Path.Combine(baseDir, "clips.json");
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var loaded = JsonSerializer.Deserialize<List<ClipItem>>(json);
                if (loaded is not null) return loaded;
            }
        }
        catch
        {
            // Fallback to empty list
        }
        return [];
    }

    public static void Save(IEnumerable<ClipItem> clips, string? baseDir = null)
    {
        var dir = baseDir ?? ClipsDir;
        var path = Path.Combine(dir, "clips.json");
        var json = JsonSerializer.Serialize(clips.ToList(), JsonOptions);
        AtomicFileStorage.WriteAllText(path, json);
    }
}
