using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace FreeIsland.Core.Clips;

public sealed class ClipsViewModel : INotifyPropertyChanged
{
    private readonly ClipHistoryService _history;
    private string _searchText = string.Empty;
    private bool _captureEnabled;

    public ClipsViewModel(ClipHistoryService? history = null) =>
        _history = history ?? new ClipHistoryService();

    public ObservableCollection<ClipItem> Items { get; } = [];
    public int Count => Items.Count;
    public bool HasItems => Items.Count > 0;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText == value) return;
            _searchText = value;
            OnPropertyChanged();
        }
    }

    public bool CaptureEnabled
    {
        get => _captureEnabled;
        set
        {
            if (_captureEnabled == value) return;
            _captureEnabled = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public void Load(IEnumerable<ClipItem> items) => ReplaceItems(_history.SortAndTrim(items));

    public void Add(string text, DateTimeOffset copiedAtUtc) =>
        ReplaceItems(_history.Add(Items, text, copiedAtUtc));

    public void TogglePin(string fullText) => ReplaceItems(_history.TogglePin(Items, fullText));

    public void Remove(string fullText) => ReplaceItems(_history.Remove(Items, fullText));

    public void ClearUnpinned() => ReplaceItems(_history.ClearUnpinned(Items));

    public void ClearAll() => ReplaceItems(_history.ClearAll(Items));

    public void Expire(int retentionDays, DateTimeOffset nowUtc) =>
        ReplaceItems(_history.Expire(Items, retentionDays, nowUtc));

    public bool MatchesSearch(ClipItem clip) =>
        string.IsNullOrWhiteSpace(SearchText) ||
        clip.FullText.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase);

    private void ReplaceItems(IEnumerable<ClipItem> items)
    {
        Items.Clear();
        foreach (var item in items) Items.Add(item);
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(HasItems));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
