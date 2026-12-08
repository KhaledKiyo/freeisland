using System.ComponentModel;
using System.Runtime.CompilerServices;
using FreeIsland.Core.Markdown;

namespace FreeIsland.Core.Notes;

public sealed class NotesViewModel : INotifyPropertyChanged
{
    private readonly INotesStore _store;
    private string _text = string.Empty;
    private bool _isPreviewMode;
    private string? _loadError;
    private string? _saveError;
    private bool _isDirty;
    private bool _isSaving;

    public NotesViewModel(INotesStore store) => _store = store;

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _text = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CharacterCount));
            OnPropertyChanged(nameof(LineCount));
        }
    }

    public bool IsPreviewMode
    {
        get => _isPreviewMode;
        set
        {
            if (_isPreviewMode == value) return;
            _isPreviewMode = value;
            OnPropertyChanged();
        }
    }

    public string? SaveError
    {
        get => _saveError;
        set
        {
            if (_saveError == value) return;
            _saveError = value;
            OnPropertyChanged();
        }
    }

    public string? LoadError
    {
        get => _loadError;
        private set { if (_loadError == value) return; _loadError = value; OnPropertyChanged(); }
    }

    public bool IsDirty
    {
        get => _isDirty;
        private set { if (_isDirty == value) return; _isDirty = value; OnPropertyChanged(); }
    }

    public bool IsSaving
    {
        get => _isSaving;
        private set { if (_isSaving == value) return; _isSaving = value; OnPropertyChanged(); }
    }

    public int CharacterCount => Text.Length;
    public int LineCount => MarkdownService.CountLines(Text);
    public event PropertyChangedEventHandler? PropertyChanged;

    public void Load()
    {
        NotesLoadResult result = _store.Load();
        Text = result.Text;
        LoadError = result.Error;
        SaveError = null;
        IsDirty = false;
    }
    public void MarkDirty() { IsDirty = true; SaveError = null; }
    public (string Text, int CaretIndex) WrapSelection(int start, int length, string marker) => NotesEditingService.WrapSelection(Text, start, length, marker);
    public (string Text, int CaretIndex) PrefixLine(int caret, string prefix) => NotesEditingService.PrefixLine(Text, caret, prefix);

    public bool SavePending()
    {
        if (!IsDirty) return true;
        string snapshot = Text;
        _store.Save(snapshot);
        IsDirty = !string.Equals(Text, snapshot, StringComparison.Ordinal);
        SaveError = null;
        return !IsDirty;
    }

    public async Task SavePendingAsync()
    {
        if (!IsDirty || IsSaving) return;
        string snapshot = Text;
        IsDirty = false;
        IsSaving = true;
        try { await Task.Run(() => _store.Save(snapshot)); SaveError = null; }
        catch { IsDirty = true; throw; }
        finally { IsSaving = false; if (!string.Equals(Text, snapshot, StringComparison.Ordinal)) IsDirty = true; }
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
