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
    private string? _clipStorageStatus;
    private string? _clipStorageStatusTooltip;
    private string? _clipActionStatus;
    private int _clipStatusVersion;
    private int _clipSaveVersion;

    private TextBox ClipsSearchBox => ClipsPanel.SearchBox;
    private TextBlock ClipsSearchPlaceholder => ClipsPanel.SearchPlaceholder;
    private Button ClearClipsSearchBtn => ClipsPanel.ClearSearchButton;
    private TextBlock ClipsEmptyHint => ClipsPanel.EmptyHint;
    private TextBlock ClipsStatusText => ClipsPanel.StatusText;

    private void LoadSavedClips()
    {
        ClipHistoryLoadResult loadResult = _services.Clips.Load();
        var saved = loadResult.Items;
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

        if (migratedLegacyClips) SaveClipHistory();
        ExpireOldClips();
        UpdateClipsHeader();
        if (!loadResult.Succeeded)
            SetClipStorageStatus("Clipboard history couldn't be loaded", loadResult.ErrorMessage);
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

    private void SaveClipHistory()
    {
        ClipItem[] snapshot = _clipHistory.ToArray();
        int version = ++_clipSaveVersion;
        _pendingClipSave = SaveClipSnapshotAsync(snapshot, version);
    }

    private async Task SaveClipSnapshotAsync(ClipItem[] snapshot, int version)
    {
        try
        {
            await _services.Clips.SaveAsync(snapshot);
            if (version == _clipSaveVersion)
            {
                _clipStorageStatus = null;
                _clipStorageStatusTooltip = null;
                RenderClipStatus();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetClipStorageStatus("Clipboard history couldn't be saved", ex.Message, version);
        }
        catch (Exception ex)
        {
            AppLog.Write("Unexpected clipboard history save failure", ex);
            SetClipStorageStatus("Clipboard history couldn't be saved", ex.Message, version);
        }
    }

    private void SetClipStorageStatus(string message, string? tooltip, int? version = null)
    {
        if (version is not null && version != _clipSaveVersion) return;
        _clipStorageStatus = message;
        _clipStorageStatusTooltip = tooltip;
        RenderClipStatus();
    }

    private void RenderClipStatus()
    {
        if (_clipStorageStatus is not null)
        {
            ClipsStatusText.Text = _clipStorageStatus;
            ClipsStatusText.ToolTip = _clipStorageStatusTooltip;
            ClipsStatusText.Foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(224, 108, 117));
            return;
        }

        if (_clipActionStatus is not null)
        {
            ClipsStatusText.Text = _clipActionStatus;
            ClipsStatusText.ToolTip = null;
            ClipsStatusText.Foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(210, 210, 210));
            return;
        }

        bool captureEnabled = _settings.CaptureClipboardHistory;
        ClipsStatusText.Text = captureEnabled ? "Capture on" : "Capture off";
        ClipsStatusText.Foreground = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromRgb(102, 102, 102));
        ClipsStatusText.ToolTip = captureEnabled
            ? "Clipboard text is being saved locally. Clips keeps up to 15 unpinned items; pinned clips are outside that limit but can still expire under the selected retention setting."
            : "Clipboard capture is off. Existing clips remain saved. Clips keeps up to 15 unpinned items; pinned clips are outside that limit but can still expire under the selected retention setting.";
    }

    private async Task CopyClipTextAsync(string text)
    {
        _clipboardService.CopyText(text);
        int version = ++_clipStatusVersion;
        _clipActionStatus = "Copied to clipboard";
        RenderClipStatus();
        await Task.Delay(1200);
        if (version == _clipStatusVersion)
        {
            _clipActionStatus = null;
            RenderClipStatus();
        }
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
        RenderClipStatus();
    }
}
