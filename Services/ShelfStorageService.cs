using System.IO;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace FreeIsland.Services;

public sealed record ShelfStoredItem(string FullPath, bool IsManagedTemp = false);

public static class ShelfStorageService
{
    private static readonly string ShelfDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FreeIsland");

    private static readonly string ShelfPath = Path.Combine(ShelfDir, "shelf.json");
    private static readonly string DropsDir = Path.Combine(ShelfDir, "ShelfDrops");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static List<ShelfStoredItem> Load(string? baseDir = null)
    {
        var path = baseDir is null ? ShelfPath : Path.Combine(baseDir, "shelf.json");
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var loaded = JsonSerializer.Deserialize<List<ShelfStoredItem>>(json);
                if (loaded is not null) return loaded;
            }
        }
        catch
        {
            // Fallback to empty list
        }
        return [];
    }

    public static void Save(IEnumerable<ShelfStoredItem> items, string? baseDir = null)
    {
        var dir = baseDir ?? ShelfDir;
        var path = Path.Combine(dir, "shelf.json");
        try
        {
            Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(items.ToList(), JsonOptions);
            File.WriteAllText(path, json);
        }
        catch
        {
            // Ignore write errors
        }
    }

    public static string? SaveClipboardImage(BitmapSource image, string? baseDir = null)
    {
        try
        {
            var dir = baseDir is null ? DropsDir : Path.Combine(baseDir, "ShelfDrops");
            Directory.CreateDirectory(dir);

            var fileName = $"clip_{DateTime.Now:yyyyMMdd_HHmmss_fff}.png";
            var fullPath = Path.Combine(dir, fileName);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));

            using var fs = new FileStream(fullPath, FileMode.Create, FileAccess.Write);
            encoder.Save(fs);
            return fullPath;
        }
        catch
        {
            return null;
        }
    }

    public static void CleanupManagedFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore cleanup errors
        }
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 0) bytes = 0;
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unitIndex = 0;
        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        return unitIndex == 0
            ? $"{value:0} {units[unitIndex]}"
            : $"{value:0.#} {units[unitIndex]}";
    }
}
