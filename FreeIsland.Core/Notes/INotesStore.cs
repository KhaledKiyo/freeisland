namespace FreeIsland.Core.Notes;

public interface INotesStore
{
    string Load();
    void Save(string text);
}
