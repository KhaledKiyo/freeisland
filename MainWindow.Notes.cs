using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FreeIsland.Services;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace FreeIsland;

public partial class MainWindow
{
    private bool _loadingNotes;
    private bool _notesPreviewMode;
    private bool _notesSavePending;

    private void LoadNotes()
    {
        _loadingNotes = true;
        NotesTextBox.Text = NotesService.Load();
        _loadingNotes = false;
        UpdateNotesStats();
    }

    private void FocusTextInput(System.Windows.Controls.TextBox box, bool moveCaretToEnd = false)
    {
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
        _notesSavePending = true;
        _notesSaveTimer.Stop();
        _notesSaveTimer.Start();
        UpdateNotesStats(saved: false);
    }

    private bool SavePendingNotes()
    {
        _notesSaveTimer.Stop();
        if (!_notesSavePending) return true;

        try
        {
            NotesService.Save(NotesTextBox.Text);
            _notesSavePending = false;
            NotesStatsText.ToolTip = null;
            UpdateNotesStats();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _notesSavePending = true;
            UpdateNotesStats(saved: false);
            NotesStatsText.Text = NotesStatsText.Text.Replace("Saving...", "Save failed", StringComparison.Ordinal);
            NotesStatsText.ToolTip = ex.Message;
            return false;
        }
    }

    private void NotesTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
        {
            var smart = MarkdownService.TryHandleSmartEnter(NotesTextBox.Text, NotesTextBox.CaretIndex);
            if (smart is { } result)
            {
                e.Handled = true;
                NotesTextBox.Text = result.NewText;
                NotesTextBox.CaretIndex = result.NewCaretIndex;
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
        string selected = NotesTextBox.SelectedText;

        string replacement = $"{marker}{selected}{marker}";
        NotesTextBox.Text = NotesTextBox.Text.Remove(start, len).Insert(start, replacement);
        NotesTextBox.CaretIndex = len == 0 ? start + marker.Length : start + replacement.Length;
    }

    private void PrefixCurrentNotesLine(string prefix)
    {
        FocusTextInput(NotesTextBox);
        string text = NotesTextBox.Text;
        int caret = NotesTextBox.CaretIndex;
        int lineStart = text.LastIndexOf('\n', Math.Max(0, caret - 1));
        lineStart = lineStart < 0 ? 0 : lineStart + 1;

        NotesTextBox.Text = text.Insert(lineStart, prefix);
        NotesTextBox.CaretIndex = caret + prefix.Length;
    }

    private void NotesEditModeBtn_Click(object sender, RoutedEventArgs e) => SetNotesMode(preview: false);
    private void NotesPreviewModeBtn_Click(object sender, RoutedEventArgs e) => SetNotesMode(preview: true);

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
        NotesPreviewViewer.Document = MarkdownRenderer.Render(NotesTextBox.Text, OnPreviewChecklistToggled);
    }

    private void OnPreviewChecklistToggled(int lineIndex)
    {
        string updated = MarkdownService.ToggleChecklistLine(NotesTextBox.Text, lineIndex);
        if (updated == NotesTextBox.Text) return;

        NotesTextBox.Text = updated;
        if (_notesPreviewMode)
        {
            RefreshMarkdownPreview();
        }
    }

    private async void CopyNotesBtn_Click(object sender, RoutedEventArgs e)
    {
        var text = NotesTextBox.Text;
        if (string.IsNullOrEmpty(text)) return;

        _clipboardService.CopyText(text);
        CopyNotesBtn.Content = "Copied";
        await Task.Delay(1200);
        CopyNotesBtn.Content = "Copy";
    }

    private void ClearNotesBtn_Click(object sender, RoutedEventArgs e)
    {
        NotesTextBox.Clear();
        SavePendingNotes();
        if (_notesPreviewMode)
        {
            RefreshMarkdownPreview();
        }
    }

    private void UpdateNotesStats(bool saved = true)
    {
        var (chars, lines) = CountNoteStats(NotesTextBox.Text);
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
