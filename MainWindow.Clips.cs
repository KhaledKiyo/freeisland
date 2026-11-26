using System.Windows;
using System.Windows.Input;
using FreeIsland.Services;

namespace FreeIsland;

public partial class MainWindow
{
    private void LoadSavedClips()
    {
        var saved = ClipStorageService.Load();
        foreach (var clip in saved)
        {
            _clipHistory.Add(clip);
        }
        SortAndTrimClips();
        UpdateClipsHeader();
    }

    private void OnClipboardTextCopied(string text)
    {
        Dispatcher.Invoke(() =>
        {
            var existing = _clipHistory.FirstOrDefault(c => c.FullText == text);
            bool wasPinned = existing?.IsPinned ?? false;
            if (existing is not null)
                _clipHistory.Remove(existing);

            string preview = string.Join(" ", text.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));
            int insertIndex = wasPinned ? 0 : _clipHistory.Count(c => c.IsPinned);
            _clipHistory.Insert(insertIndex, new ClipItem(preview, text, wasPinned));

            SortAndTrimClips();
            UpdateClipsHeader();
            ClipStorageService.Save(_clipHistory);
        });
    }

    private async void ClipItem_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string text }) return;

        _clipboardService.CopyText(text);
        ClipsStatusText.Text = "Copied to clipboard";
        await Task.Delay(1200);
        ClipsStatusText.Text = "Click any clip to copy";
    }

    private void PinClipItem_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { Tag: string text }) return;

        int idx = -1;
        for (int i = 0; i < _clipHistory.Count; i++)
        {
            if (_clipHistory[i].FullText == text)
            {
                idx = i;
                break;
            }
        }
        if (idx < 0) return;

        var current = _clipHistory[idx];
        var updated = current with { IsPinned = !current.IsPinned };
        _clipHistory.RemoveAt(idx);

        int targetIndex = updated.IsPinned ? 0 : _clipHistory.Count(c => c.IsPinned);
        _clipHistory.Insert(targetIndex, updated);

        SortAndTrimClips();
        UpdateClipsHeader();
        ClipStorageService.Save(_clipHistory);
    }

    private void RemoveClipItem_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { Tag: string text }) return;

        var item = _clipHistory.FirstOrDefault(c => c.FullText == text);
        if (item is not null)
        {
            _clipHistory.Remove(item);
            UpdateClipsHeader();
            ClipStorageService.Save(_clipHistory);
        }
    }

    private void ClearClipsBtn_Click(object sender, RoutedEventArgs e)
    {
        for (int i = _clipHistory.Count - 1; i >= 0; i--)
        {
            if (!_clipHistory[i].IsPinned)
                _clipHistory.RemoveAt(i);
        }
        UpdateClipsHeader();
        ClipStorageService.Save(_clipHistory);
    }

    private void SortAndTrimClips()
    {
        while (_clipHistory.Count > 15)
        {
            int lastUnpinned = -1;
            for (int i = _clipHistory.Count - 1; i >= 0; i--)
            {
                if (!_clipHistory[i].IsPinned)
                {
                    lastUnpinned = i;
                    break;
                }
            }
            if (lastUnpinned < 0) break;
            _clipHistory.RemoveAt(lastUnpinned);
        }
    }

    private void UpdateClipsHeader()
    {
        ClipsEmptyHint.Visibility = _clipHistory.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        TabClipsBtn.Content = _clipHistory.Count == 0 ? "Clips" : $"Clips ({_clipHistory.Count})";
    }
}
