using System.IO;
using System.Text.Json;

namespace FreeIsland.Services;

public sealed record ClipHistoryLoadResult(List<ClipItem> Items, bool Succeeded, string? ErrorMessage = null);

public static class ClipStorageService
{
    private static readonly object LoadStateLock = new();
    private static readonly HashSet<string> FailedLoads = new(StringComparer.OrdinalIgnoreCase);
    private static readonly string ClipsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FreeIsland");

    private static readonly string ClipsPath = Path.Combine(ClipsDir, "clips.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly object SaveLock = new();
    private static Task _lastSave = Task.CompletedTask;

    public static bool IsExpired(ClipItem clip, int retentionDays, DateTimeOffset nowUtc) =>
        retentionDays > 0 &&
        clip.CopiedAtUtc != default &&
        clip.CopiedAtUtc < nowUtc.AddDays(-retentionDays);

    public static List<ClipItem> Load(string? baseDir = null)
        => LoadWithStatus(baseDir).Items;

    public static ClipHistoryLoadResult LoadWithStatus(string? baseDir = null)
    {
        var path = baseDir is null ? ClipsPath : Path.Combine(baseDir, "clips.json");
        try
        {
            var json = File.ReadAllText(path);
            var loaded = JsonSerializer.Deserialize<List<ClipItem>>(json);
            if (loaded is null) throw new JsonException("Clip history did not contain a list.");
            lock (LoadStateLock) FailedLoads.Remove(Path.GetFullPath(path));
            return new ClipHistoryLoadResult(loaded, Succeeded: true);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            lock (LoadStateLock) FailedLoads.Remove(Path.GetFullPath(path));
            return new ClipHistoryLoadResult([], Succeeded: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            lock (LoadStateLock) FailedLoads.Add(Path.GetFullPath(path));
            AppLog.Write($"Could not load clips from {path}; writes are disabled until a successful reload", ex);
            return new ClipHistoryLoadResult([], Succeeded: false, ex.Message);
        }
    }

    public static void Save(IEnumerable<ClipItem> clips, string? baseDir = null)
    {
        var dir = baseDir ?? ClipsDir;
        var path = Path.Combine(dir, "clips.json");
        lock (LoadStateLock)
        {
            if (FailedLoads.Contains(Path.GetFullPath(path)))
                throw new IOException("Clipboard history was not loaded successfully. Reload it before saving to avoid overwriting existing data.");
        }
        var json = JsonSerializer.Serialize(clips.ToList(), JsonOptions);
        AtomicFileStorage.WriteAllText(path, json, keepBackup: true);
    }

    public static Task SaveAsync(IEnumerable<ClipItem> clips, string? baseDir = null)
    {
        var snapshot = clips.ToArray();
        var dir = baseDir ?? ClipsDir;
        var path = Path.Combine(dir, "clips.json");
        lock (SaveLock)
        {
            _lastSave = SaveAfterAsync(_lastSave, snapshot, path);
            return _lastSave;
        }
    }

    private static async Task SaveAfterAsync(Task previousSave, ClipItem[] snapshot, string path)
    {
        try { await previousSave.ConfigureAwait(false); }
        catch { /* Keep later snapshots eligible after an earlier write failure. */ }
        await Task.Run(() => Save(snapshot, Path.GetDirectoryName(path))).ConfigureAwait(false);
    }
}
