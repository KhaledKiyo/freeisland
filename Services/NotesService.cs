using System.IO;
using FreeIsland.Core.Notes;

namespace FreeIsland.Services;

public static class NotesService
{
    private static readonly object LoadStateLock = new();
    private static readonly HashSet<string> FailedLoads = new(StringComparer.OrdinalIgnoreCase);
    private static readonly string NotesDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FreeIsland");

    private static readonly string NotesPath = Path.Combine(NotesDir, "notes.txt");

    public static string Load(string? baseDir = null)
        => LoadWithStatus(baseDir).Text;

    public static NotesLoadResult LoadWithStatus(string? baseDir = null)
    {
        var path = baseDir is null ? NotesPath : Path.Combine(baseDir, "notes.txt");
        try
        {
            string contents = File.ReadAllText(path);
            lock (LoadStateLock) FailedLoads.Remove(Path.GetFullPath(path));
            return new NotesLoadResult(contents);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            lock (LoadStateLock) FailedLoads.Remove(Path.GetFullPath(path));
            return new NotesLoadResult(string.Empty);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            lock (LoadStateLock) FailedLoads.Add(Path.GetFullPath(path));
            AppLog.Write($"Could not load notes from {path}; writes are disabled until a successful reload", ex);
            return new NotesLoadResult(string.Empty, ex.Message);
        }
    }

    public static void Save(string text, string? baseDir = null)
    {
        var dir = baseDir ?? NotesDir;
        var path = Path.Combine(dir, "notes.txt");
        lock (LoadStateLock)
        {
            if (FailedLoads.Contains(Path.GetFullPath(path)))
                throw new IOException("Notes were not loaded successfully. Reload the notes before saving to avoid overwriting existing data.");
        }
        AtomicFileStorage.WriteAllText(path, text, keepBackup: true);
    }
}
