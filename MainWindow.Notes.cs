using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FreeIsland.Services;
using FreeIsland.Core.Markdown;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace FreeIsland;

public partial class MainWindow
{
    private bool _loadingNotes;
    private double _notesFontSize = 11.5;
    private int _notesEditVersion;
    private int _notesCopyFeedbackVersion;
    private TextBox NotesTextBox => NotesPanel.Editor;
    private FlowDocumentScrollViewer NotesPreviewViewer => NotesPanel.Preview;
    private FrameworkElement NotesFormatBar => NotesPanel.FormatBar;
    private TextBlock NotesStatsText => NotesPanel.StatsText;
    private Button NotesEditModeBtn => NotesPanel.EditModeButton;
    private Button NotesPreviewModeBtn => NotesPanel.PreviewModeButton;
    private Button CopyNotesBtn => NotesPanel.CopyButton;
    private Button NotesZoomInBtn => NotesPanel.ZoomInButton;
    private Button NotesZoomOutBtn => NotesPanel.ZoomOutButton;
    private TextBlock NotesZoomLevelText => NotesPanel.ZoomLevelText;
    private bool _notesPreviewMode
    {
        get => _notesViewModel.IsPreviewMode;
        set => _notesViewModel.IsPreviewMode = value;
    }
    private bool _notesSavePending => _notesViewModel.IsDirty;
    private bool _notesSaveInProgress => _notesViewModel.IsSaving;

    private void LoadNotes()
    {
        _loadingNotes = true;
        _notesViewModel.Load();
        NotesTextBox.Text = _notesViewModel.Text;
        _loadingNotes = false;
        NotesPanel.SetEditingAvailable(_notesViewModel.LoadError is null);
        SetNotesFontSize(_notesFontSize);
        UpdateNotesStats();
    }

    private void FocusTextInput(System.Windows.Controls.TextBox box, bool moveCaretToEnd = false)
    {
        IntPtr foreground = WindowHelper.GetForegroundWindowHandle();
        if (!IsActive && foreground != IntPtr.Zero)
            _previousForegroundWindow = foreground;
        WindowHelper.SetNoActivate(this, false);
        Activate();
        box.Focus();
        if (moveCaretToEnd)
        {
            box.CaretIndex = box.Text.Length;
        }
    }

    private void RestoreNoActivateOnLostFocus()
    {
        WindowHelper.SetNoActivate(this, true);
        if (!IslandBorder.IsMouseOver && !_isDraggingOver)
        {
            _collapseTimer.Start();
        }
    }

    private void NotesTextBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        FocusTextInput(NotesTextBox, moveCaretToEnd: true);
    }

    private void NotesTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        SavePendingNotes();
        RestoreNoActivateOnLostFocus();
    }

    private void NotesTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loadingNotes || !IsLoaded) return;
        _notesViewModel.Text = NotesTextBox.Text;
        _notesViewModel.MarkDirty();
        _notesEditVersion++;
        _notesSaveTimer.Stop();
        _notesSaveTimer.Start();
        UpdateNotesStats(saved: false);
    }

    private bool SavePendingNotes()
    {
        _notesSaveTimer.Stop();
        if (!_notesViewModel.IsDirty) return true;

        try
        {
            _notesViewModel.SavePending();
            NotesStatsText.ToolTip = null;
            UpdateNotesStats();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _notesViewModel.SaveError = ex.Message;
            UpdateNotesStats(saved: false);
            NotesStatsText.Text = NotesStatsText.Text.Replace("Saving...", "Save failed", StringComparison.Ordinal);
            NotesStatsText.ToolTip = ex.Message;
            return false;
        }
    }

    private async void SavePendingNotesBackground()
    {
        _notesSaveTimer.Stop();
        if (!_notesSavePending || _notesSaveInProgress) return;
        int editVersionAtStart = _notesEditVersion;

        try
        {
            await _notesViewModel.SavePendingAsync();
            if (!_notesViewModel.IsDirty)
            {
                NotesStatsText.ToolTip = null;
                UpdateNotesStats();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _notesViewModel.SaveError = ex.Message;
            UpdateNotesStats(saved: false);
            NotesStatsText.Text = NotesStatsText.Text.Replace("Saving...", "Save failed", StringComparison.Ordinal);
            NotesStatsText.ToolTip = ex.Message;
        }
        finally
        {
            bool editedDuringSave = _notesEditVersion != editVersionAtStart;
            if (_notesSavePending && NotesTextBox.IsKeyboardFocusWithin &&
                (_notesViewModel.SaveError is null || editedDuringSave))
                _notesSaveTimer.Start();
            if (_closeAfterNotesSave)
            {
                _closeAfterNotesSave = false;
                _ = Dispatcher.BeginInvoke(new Action(Close));
            }
        }
    }

    private void NotesTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && NotesTextBox.SelectionLength == 0)
        {
            var smart = MarkdownService.TryHandleSmartEnter(NotesTextBox.Text, NotesTextBox.CaretIndex);
            if (smart is { } result)
            {
                e.Handled = true;
                ReplaceNotesTextUndoably(result.NewText, result.NewCaretIndex);
                return;
            }
        }

        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.B:
                    e.Handled = true;
                    WrapNotesSelection("**");
                    break;
                case Key.I:
                    e.Handled = true;
                    WrapNotesSelection("*");
                    break;
                case Key.K:
                    e.Handled = true;
                    WrapNotesSelection("`");
                    break;
            }
        }
    }

    private void NotesWrapFormat_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string marker })
        {
            WrapNotesSelection(marker);
        }
    }

    private void NotesPrefixFormat_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string prefix })
        {
            PrefixCurrentNotesLine(prefix);
        }
    }

    private void WrapNotesSelection(string marker)
    {
        FocusTextInput(NotesTextBox);
        int start = NotesTextBox.SelectionStart;
        int len = NotesTextBox.SelectionLength;
        var result = _notesViewModel.WrapSelection(start, len, marker);
        ReplaceNotesTextUndoably(result.Text, result.CaretIndex);
    }

    private void PrefixCurrentNotesLine(string prefix)
    {
        FocusTextInput(NotesTextBox);
        int caret = NotesTextBox.CaretIndex;
        var result = _notesViewModel.PrefixLine(caret, prefix);
        ReplaceNotesTextUndoably(result.Text, result.CaretIndex);
    }

    private void NotesEditModeBtn_Click(object sender, RoutedEventArgs e) => SetNotesMode(preview: false);
    private void NotesPreviewModeBtn_Click(object sender, RoutedEventArgs e) => SetNotesMode(preview: true);

    private void NotesZoomInBtn_Click(object sender, RoutedEventArgs e) => SetNotesFontSize(_notesFontSize + 1);
    private void NotesZoomOutBtn_Click(object sender, RoutedEventArgs e) => SetNotesFontSize(_notesFontSize - 1);

    private void SetNotesFontSize(double fontSize)
    {
        const double minFontSize = 9.5;
        const double maxFontSize = 20.5;
        _notesFontSize = Math.Clamp(fontSize, minFontSize, maxFontSize);
        NotesTextBox.FontSize = _notesFontSize;
        NotesZoomLevelText.Text = $"{Math.Round(_notesFontSize / 11.5 * 100)}%";
        NotesZoomOutBtn.IsEnabled = _notesFontSize > minFontSize;
        NotesZoomInBtn.IsEnabled = _notesFontSize < maxFontSize;
        if (_notesPreviewMode) RefreshMarkdownPreview();
    }

    private void SetNotesMode(bool preview)
    {
        _notesPreviewMode = preview;
        NotesTextBox.Visibility = preview ? Visibility.Collapsed : Visibility.Visible;
        NotesPreviewViewer.Visibility = preview ? Visibility.Visible : Visibility.Collapsed;
        NotesFormatBar.Visibility = preview ? Visibility.Collapsed : Visibility.Visible;

        var activeBg = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#2A2A2A"));
        var activeFg = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F5F5F5"));
        var inactiveFg = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#808080"));

        NotesEditModeBtn.Background = preview ? System.Windows.Media.Brushes.Transparent : activeBg;
        NotesEditModeBtn.Foreground = preview ? inactiveFg : activeFg;
        NotesPreviewModeBtn.Background = preview ? activeBg : System.Windows.Media.Brushes.Transparent;
        NotesPreviewModeBtn.Foreground = preview ? activeFg : inactiveFg;

        if (preview)
        {
            RefreshMarkdownPreview();
        }
        else
        {
            FocusTextInput(NotesTextBox, moveCaretToEnd: true);
        }
    }

    private void RefreshMarkdownPreview()
    {
        NotesPreviewViewer.Document = MarkdownRenderer.Render(
            _notesViewModel.Text,
            OnPreviewChecklistToggled,
            _notesFontSize);
    }

    private void OnPreviewChecklistToggled(int lineIndex)
    {
        string updated = MarkdownService.ToggleChecklistLine(NotesTextBox.Text, lineIndex);
        if (updated == NotesTextBox.Text) return;

        ReplaceNotesTextUndoably(updated, NotesTextBox.CaretIndex);
        if (_notesPreviewMode)
        {
            RefreshMarkdownPreview();
        }
    }

    private void ReplaceNotesTextUndoably(string updated, int caretIndex)
    {
        string current = NotesTextBox.Text;
        int prefixLength = 0;
        while (prefixLength < current.Length && prefixLength < updated.Length &&
               current[prefixLength] == updated[prefixLength])
            prefixLength++;

        int suffixLength = 0;
        while (suffixLength < current.Length - prefixLength && suffixLength < updated.Length - prefixLength &&
               current[current.Length - suffixLength - 1] == updated[updated.Length - suffixLength - 1])
            suffixLength++;

        int removedLength = current.Length - prefixLength - suffixLength;
        string inserted = updated.Substring(prefixLength, updated.Length - prefixLength - suffixLength);
        NotesTextBox.Select(prefixLength, removedLength);
        NotesTextBox.SelectedText = inserted;
        NotesTextBox.CaretIndex = Math.Clamp(caretIndex, 0, NotesTextBox.Text.Length);
    }

    private async void CopyNotesBtn_Click(object sender, RoutedEventArgs e)
    {
        var text = NotesTextBox.Text;
        if (string.IsNullOrEmpty(text)) return;

        bool copied = _clipboardService.CopyText(text);
        int feedbackVersion = ++_notesCopyFeedbackVersion;
        CopyNotesBtn.Content = copied ? "Copied" : "Copy failed";
        CopyNotesBtn.ToolTip = copied ? null : "Couldn't access the clipboard. Try again.";
        await Task.Delay(1200);
        if (feedbackVersion == _notesCopyFeedbackVersion)
        {
            CopyNotesBtn.Content = "Copy";
            CopyNotesBtn.ToolTip = null;
        }
    }

    private void ClearNotesBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NotesTextBox.Text)) return;
        _isDialogOpen = true;
        NotesClearConfirmationOverlay.Visibility = Visibility.Visible;
        NotesClearCancelBtn.Focus();
    }

    private void NotesClearCancelBtn_Click(object sender, RoutedEventArgs e)
    {
        CloseNotesClearConfirmation();
    }

    private void NotesClearConfirmBtn_Click(object sender, RoutedEventArgs e)
    {
        CloseNotesClearConfirmation();

        NotesTextBox.Clear();
        SavePendingNotes();
        if (_notesPreviewMode)
        {
            RefreshMarkdownPreview();
        }
    }

    private void CloseNotesClearConfirmation()
    {
        NotesClearConfirmationOverlay.Visibility = Visibility.Collapsed;
        _isDialogOpen = false;
    }

    private void UpdateNotesStats(bool saved = true)
    {
        _notesViewModel.Text = NotesTextBox.Text;
        if (_notesViewModel.LoadError is { } loadError)
        {
            NotesStatsText.Text = "Notes unavailable · close and reopen to retry";
            NotesStatsText.ToolTip = loadError;
            return;
        }
        var chars = _notesViewModel.CharacterCount;
        var lines = _notesViewModel.LineCount;
        string charLabel = chars == 1 ? "char" : "chars";
        string lineLabel = lines == 1 ? "line" : "lines";
        NotesStatsText.Text = $"{chars} {charLabel} · {lines} {lineLabel} · {(saved ? "Auto-saved" : "Saving...")}";
    }

    public static (int Chars, int Lines) CountNoteStats(string? text)
    {
        if (string.IsNullOrEmpty(text)) return (0, 0);
        int lines = 1;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n') lines++;
        }
        return (text.Length, lines);
    }
}
