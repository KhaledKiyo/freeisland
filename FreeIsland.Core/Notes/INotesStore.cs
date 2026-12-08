namespace FreeIsland.Core.Notes;

public interface INotesStore
{
    NotesLoadResult Load();
    void Save(string text);
}

public sealed record NotesLoadResult(string Text, string? Error = null);
