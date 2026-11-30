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

    private TextBox ClipsSearchBox => ClipsPanel.SearchBox;
    private TextBlock ClipsSearchPlaceholder => ClipsPanel.SearchPlaceholder;
    private Button ClearClipsSearchBtn => ClipsPanel.ClearSearchButton;
    private TextBlock ClipsEmptyHint => ClipsPanel.EmptyHint;
    private TextBlock ClipsStatusText => ClipsPanel.StatusText;

    private void LoadSavedClips()
    {
        var saved = _services.Clips.Load();
        bool migratedLegacyClips = false;
        var loaded = new List<ClipItem>(saved.Count);
        foreach (var clip in saved)
        {
            if (clip.CopiedAtUtc == default)
            {
                loaded.Add(clip with { CopiedAtUtc = DateTimeOffset.UtcNow });
                migratedLegacyClips = true;
            }
            else
            {
                loaded.Add(clip);
            }
        }

        _clipsViewModel.Load(loaded);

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
        _clipsViewModel.SearchText = query ?? string.Empty;
        return _clipsViewModel.MatchesSearch(clip);
    }

    private void OnClipboardTextCopied(string text)
    {
        if (!_settings.CaptureClipboardHistory) return;
        if (text.Length > 100 * 1024)
            text = text[..(100 * 1024)];

        Dispatcher.BeginInvoke(() =>
        {
            _clipsViewModel.Add(text, DateTimeOffset.UtcNow);
            UpdateClipsHeader();
            SaveClipHistory();
        });
    }

    private bool SaveClipHistory()
    {
        ClipItem[] snapshot = _clipHistory.ToArray();
        _pendingClipSave = SaveClipSnapshotAsync(snapshot);
        return true;
    }

    private async Task SaveClipSnapshotAsync(ClipItem[] snapshot)
    {
        try
        {
            await _services.Clips.SaveAsync(snapshot);
            if (ClipsStatusText.Text == "Clipboard history couldn't be saved")
            {
                ClipsStatusText.Text = "Click any clip to copy";
                ClipsStatusText.ToolTip = null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ClipsStatusText.Text = "Clipboard history couldn't be saved";
            ClipsStatusText.ToolTip = ex.Message;
        }
        catch (Exception ex)
        {
            AppLog.Write("Unexpected clipboard history save failure", ex);
            ClipsStatusText.Text = "Clipboard history couldn't be saved";
            ClipsStatusText.ToolTip = ex.Message;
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
        _clipsViewModel.SearchText = ClipsSearchBox.Text;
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

        if (!_clipHistory.Any(clip => clip.FullText == text)) return;
        _clipsViewModel.TogglePin(text);
        UpdateClipsHeader();
        SaveClipHistory();
    }

    private void RemoveClipItem_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { Tag: string text }) return;

        if (_clipHistory.Any(clip => clip.FullText == text))
        {
            _clipsViewModel.Remove(text);
            UpdateClipsHeader();
            SaveClipHistory();
        }
    }

    private void ClearClipsBtn_Click(object sender, RoutedEventArgs e)
    {
        _clipsViewModel.ClearUnpinned();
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
        _clipsViewModel.ClearAll();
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
        _clipsViewModel.Load(_clipHistory);
    }

    private void UpdateClipsHeader()
    {
        bool hasAny = _clipsViewModel.HasItems;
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
