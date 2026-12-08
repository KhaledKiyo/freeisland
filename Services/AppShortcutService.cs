using System.IO;
using System.Text.Json;

namespace FreeIsland.Services;

public sealed record PinnedAppItem(string Name, string ExecutablePath);
public sealed record PinnedAppsLoadResult(IReadOnlyList<PinnedAppItem> Items, string? Error = null);
public sealed record PinnedAppsSaveResult(bool Success, string? Error = null);

public static class AppShortcutService
{
    private static readonly object LoadStateLock = new();
    private static readonly HashSet<string> FailedLoads = new(StringComparer.OrdinalIgnoreCase);
    private static readonly string AppsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FreeIsland");

    private static readonly string AppsPath = Path.Combine(AppsDir, "apps.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static List<PinnedAppItem> Load(string? baseDir = null)
        => LoadWithStatus(baseDir).Items.ToList();

    public static PinnedAppsLoadResult LoadWithStatus(string? baseDir = null)
    {
        var path = baseDir is null ? AppsPath : Path.Combine(baseDir, "apps.json");
        try
        {
            var json = File.ReadAllText(path);
            var loaded = JsonSerializer.Deserialize<List<PinnedAppItem>>(json)
                ?? throw new JsonException("Pinned app storage did not contain a list.");
            lock (LoadStateLock) FailedLoads.Remove(Path.GetFullPath(path));
            return new PinnedAppsLoadResult(loaded);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            lock (LoadStateLock) FailedLoads.Remove(Path.GetFullPath(path));
            return new PinnedAppsLoadResult([]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            lock (LoadStateLock) FailedLoads.Add(Path.GetFullPath(path));
            AppLog.Write($"Could not load pinned apps from {path}; writes are disabled to protect existing data", ex);
            return new PinnedAppsLoadResult([], ex.Message);
        }
    }

    public static PinnedAppsSaveResult Save(IEnumerable<PinnedAppItem> apps, string? baseDir = null)
    {
        var dir = baseDir ?? AppsDir;
        var path = Path.Combine(dir, "apps.json");
        try
        {
            lock (LoadStateLock)
            {
                if (FailedLoads.Contains(Path.GetFullPath(path)))
                    throw new IOException("Pinned apps were not loaded successfully; refusing to overwrite storage.");
            }
            var json = JsonSerializer.Serialize(apps.ToList(), JsonOptions);
            AtomicFileStorage.WriteAllText(path, json, keepBackup: true);
            return new PinnedAppsSaveResult(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Write($"Could not save pinned apps to {path}", ex);
            return new PinnedAppsSaveResult(false, ex.Message);
        }
    }
}
