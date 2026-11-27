using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using FreeIsland.Services;

namespace FreeIsland;

public partial class MainWindow
{
    private ICollectionView? _clipsView;

    private void LoadSavedClips()
    {
        var saved = ClipStorageService.Load();
        foreach (var clip in saved)
        {
            _clipHistory.Add(clip);
        }

        _clipsView = CollectionViewSource.GetDefaultView(_clipHistory);
        _clipsView.Filter = FilterClipItem;

        SortAndTrimClips();
        UpdateClipsHeader();
    }

    private bool FilterClipItem(object obj)
    {
        if (obj is not ClipItem clip) return false;
        var query = ClipsSearchBox?.Text?.Trim();
        if (string.IsNullOrEmpty(query)) return true;
        return clip.FullText.Contains(query, StringComparison.OrdinalIgnoreCase);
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

    private async Task CopyClipTextAsync(string text)
    {
        _clipboardService.CopyText(text);
        ClipsStatusText.Text = "Copied to clipboard";
        await Task.Delay(1200);
        ClipsStatusText.Text = "Click any clip to copy";
    }

    private async void ClipItem_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string text }) return;
        await CopyClipTextAsync(text);
    }

    private async void CopyClipItem_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { Tag: string text }) return;
        await CopyClipTextAsync(text);
    }

    private void ClipsSearchBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        FocusTextInput(ClipsSearchBox);
    }

    private void ClipsSearchBox_LostFocus(object sender, RoutedEventArgs e)
    {
        RestoreNoActivateOnLostFocus();
    }

    private void ClipsSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var hasQuery = !string.IsNullOrEmpty(ClipsSearchBox.Text);
        ClipsSearchPlaceholder.Visibility = hasQuery ? Visibility.Collapsed : Visibility.Visible;
        ClearClipsSearchBtn.Visibility = hasQuery ? Visibility.Visible : Visibility.Collapsed;
        _clipsView?.Refresh();
        UpdateClipsHeader();
    }

    private void ClearClipsSearchBtn_Click(object sender, RoutedEventArgs e)
    {
        ClipsSearchBox.Clear();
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

    private void ClearAllClips_Click(object sender, RoutedEventArgs e)
    {
        _clipHistory.Clear();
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
        bool hasAny = _clipHistory.Count > 0;
        bool hasVisible = _clipsView is null ? hasAny : !_clipsView.IsEmpty;
        ClipsEmptyHint.Text = hasAny && !hasVisible
            ? "No matching clips"
            : "Copy any text anywhere and it will appear here";
        ClipsEmptyHint.Visibility = hasVisible ? Visibility.Collapsed : Visibility.Visible;
        TabClipsBtn.Content = hasAny ? $"Clips ({_clipHistory.Count})" : "Clips";
    }
}
