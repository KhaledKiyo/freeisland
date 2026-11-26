using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FreeIsland.Services;

namespace FreeIsland;

public partial class MainWindow
{
    private bool _loadingNotes;

    private void LoadNotes()
    {
        _loadingNotes = true;
        NotesTextBox.Text = NotesService.Load();
        _loadingNotes = false;
    }

    private void FocusNotesBox()
    {
        WindowHelper.SetNoActivate(this, false);
        Activate();
        NotesTextBox.Focus();
        NotesTextBox.CaretIndex = NotesTextBox.Text.Length;
    }

    private void NotesTextBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        FocusNotesBox();
    }

    private void NotesTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        WindowHelper.SetNoActivate(this, true);
        if (!IslandBorder.IsMouseOver && !_isDraggingOver)
        {
            _collapseTimer.Start();
        }
    }

    private void NotesTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loadingNotes || !IsLoaded) return;
        NotesService.Save(NotesTextBox.Text);
    }

    private void ClearNotesBtn_Click(object sender, RoutedEventArgs e)
    {
        NotesTextBox.Clear();
        NotesService.Save(string.Empty);
    }
}
