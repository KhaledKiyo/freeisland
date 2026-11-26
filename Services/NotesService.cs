using System.IO;

namespace FreeIsland.Services;

public static class NotesService
{
    private static readonly string NotesDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FreeIsland");

    private static readonly string NotesPath = Path.Combine(NotesDir, "notes.txt");

    public static string Load(string? baseDir = null)
    {
        var path = baseDir is null ? NotesPath : Path.Combine(baseDir, "notes.txt");
        try
        {
            if (File.Exists(path))
                return File.ReadAllText(path);
        }
        catch
        {
            // Fallback to empty note
        }
        return string.Empty;
    }

    public static void Save(string text, string? baseDir = null)
    {
        var dir = baseDir ?? NotesDir;
        var path = Path.Combine(dir, "notes.txt");
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(path, text);
        }
        catch
        {
            // Ignore write errors
        }
    }
}
