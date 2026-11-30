using System.ComponentModel;
using System.IO;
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
        bool migratedLegacyClips = false;
        foreach (var clip in saved)
        {
            if (clip.CopiedAtUtc == default)
            {
                _clipHistory.Add(clip with { CopiedAtUtc = DateTimeOffset.UtcNow });
                migratedLegacyClips = true;
            }
            else
            {
                _clipHistory.Add(clip);
            }
        }

        _clipsView = CollectionViewSource.GetDefaultView(_clipHistory);
        _clipsView.Filter = FilterClipItem;

        SortAndTrimClips();
        if (migratedLegacyClips) SaveClipHistory();
        ExpireOldClips();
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
        if (!_settings.CaptureClipboardHistory) return;

        Dispatcher.Invoke(() =>
        {
            var existing = _clipHistory.FirstOrDefault(c => c.FullText == text);
            bool wasPinned = existing?.IsPinned ?? false;
            if (existing is not null)
                _clipHistory.Remove(existing);

            string preview = string.Join(" ", text.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));
            int insertIndex = wasPinned ? 0 : _clipHistory.Count(c => c.IsPinned);
            _clipHistory.Insert(insertIndex, new ClipItem(preview, text, wasPinned, DateTimeOffset.UtcNow));

            SortAndTrimClips();
            UpdateClipsHeader();
            SaveClipHistory();
        });
    }

    private bool SaveClipHistory()
    {
        try
        {
            ClipStorageService.Save(_clipHistory);
            if (ClipsStatusText.Text == "Clipboard history couldn't be saved")
            {
                ClipsStatusText.Text = "Click any clip to copy";
                ClipsStatusText.ToolTip = null;
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ClipsStatusText.Text = "Clipboard history couldn't be saved";
            ClipsStatusText.ToolTip = ex.Message;
            return false;
        }
    }

    private async Task CopyClipTextAsync(string text)
    {
        _clipboardService.CopyText(text);
        ClipsStatusText.Text = "Copied to clipboard";
        await Task.Delay(1200);
        if (ClipsStatusText.Text == "Copied to clipboard")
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
        SaveClipHistory();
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
            SaveClipHistory();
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
        SaveClipHistory();
    }

    private void ClearAllClips_Click(object sender, RoutedEventArgs e)
    {
        if (_clipHistory.Count == 0) return;

        _isDialogOpen = true;
        ClearAllConfirmationOverlay.Visibility = Visibility.Visible;
        ClearAllCancelBtn.Focus();
    }

    private void ClearAllCancelBtn_Click(object sender, RoutedEventArgs e)
    {
        CloseClearAllConfirmation();
    }

    private void ClearAllConfirmBtn_Click(object sender, RoutedEventArgs e)
    {
        CloseClearAllConfirmation();
        _clipHistory.Clear();
        UpdateClipsHeader();
        SaveClipHistory();
    }

    private void CloseClearAllConfirmation()
    {
        ClearAllConfirmationOverlay.Visibility = Visibility.Collapsed;
        _isDialogOpen = false;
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
            : _settings.CaptureClipboardHistory
                ? "Copy text anywhere and it will appear here"
                : "Clipboard history is off. Enable it in Settings to collect new copies.";
        ClipsEmptyHint.Visibility = hasVisible ? Visibility.Collapsed : Visibility.Visible;
        TabClipsBtn.Content = hasAny ? $"Clips ({_clipHistory.Count})" : "Clips";
    }
}
