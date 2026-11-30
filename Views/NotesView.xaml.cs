using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FreeIsland.Views;

public partial class NotesView : UserControl
{
    public NotesView() => InitializeComponent();

    public TextBox Editor => NotesTextBox;
    public FlowDocumentScrollViewer Preview => NotesPreviewViewer;
    public FrameworkElement FormatBar => NotesFormatBar;
    public TextBlock StatsText => NotesStatsText;
    public Button EditModeButton => NotesEditModeBtn;
    public Button PreviewModeButton => NotesPreviewModeBtn;
    public Button CopyButton => CopyNotesBtn;

    public event RoutedEventHandler? PrefixFormatRequested;
    public event RoutedEventHandler? WrapFormatRequested;
    public event RoutedEventHandler? EditModeRequested;
    public event RoutedEventHandler? PreviewModeRequested;
    public event RoutedEventHandler? CopyRequested;
    public event RoutedEventHandler? ClearRequested;
    public event MouseButtonEventHandler? EditorFocusRequested;
    public event KeyEventHandler? EditorKeyDown;
    public event RoutedEventHandler? EditorLostFocus;
    public event TextChangedEventHandler? EditorTextChanged;

    private void NotesPrefixFormat_Click(object sender, RoutedEventArgs e) => PrefixFormatRequested?.Invoke(sender, e);
    private void NotesWrapFormat_Click(object sender, RoutedEventArgs e) => WrapFormatRequested?.Invoke(sender, e);
    private void NotesEditModeBtn_Click(object sender, RoutedEventArgs e) => EditModeRequested?.Invoke(sender, e);
    private void NotesPreviewModeBtn_Click(object sender, RoutedEventArgs e) => PreviewModeRequested?.Invoke(sender, e);
    private void CopyNotesBtn_Click(object sender, RoutedEventArgs e) => CopyRequested?.Invoke(sender, e);
    private void ClearNotesBtn_Click(object sender, RoutedEventArgs e) => ClearRequested?.Invoke(sender, e);
    private void NotesTextBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => EditorFocusRequested?.Invoke(sender, e);
    private void NotesTextBox_PreviewKeyDown(object sender, KeyEventArgs e) => EditorKeyDown?.Invoke(sender, e);
    private void NotesTextBox_LostFocus(object sender, RoutedEventArgs e) => EditorLostFocus?.Invoke(sender, e);
    private void NotesTextBox_TextChanged(object sender, TextChangedEventArgs e) => EditorTextChanged?.Invoke(sender, e);
}
