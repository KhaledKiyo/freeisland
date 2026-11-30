using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FreeIsland.Views;

public partial class ClipsView : UserControl
{
    public ClipsView() => InitializeComponent();

    public TextBox SearchBox => ClipsSearchBox;
    public TextBlock SearchPlaceholder => ClipsSearchPlaceholder;
    public Button ClearSearchButton => ClearClipsSearchBtn;
    public TextBlock EmptyHint => ClipsEmptyHint;
    public TextBlock StatusText => ClipsStatusText;

    public event MouseButtonEventHandler? ItemSelected;
    public event RoutedEventHandler? CopyRequested;
    public event RoutedEventHandler? PinRequested;
    public event RoutedEventHandler? RemoveRequested;
    public event RoutedEventHandler? ClearUnpinnedRequested;
    public event RoutedEventHandler? ClearAllRequested;
    public event RoutedEventHandler? ClearSearchRequested;
    public event MouseButtonEventHandler? SearchFocusRequested;
    public event RoutedEventHandler? SearchLostFocus;
    public event TextChangedEventHandler? SearchTextChanged;
    public event MouseWheelEventHandler? ListPreviewMouseWheel;

    private void ClipItem_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        ItemSelected?.Invoke(sender, e);

    private void CopyClipItem_Click(object sender, RoutedEventArgs e) => CopyRequested?.Invoke(sender, e);
    private void PinClipItem_Click(object sender, RoutedEventArgs e) => PinRequested?.Invoke(sender, e);
    private void RemoveClipItem_Click(object sender, RoutedEventArgs e) => RemoveRequested?.Invoke(sender, e);
    private void ClearClipsBtn_Click(object sender, RoutedEventArgs e) => ClearUnpinnedRequested?.Invoke(sender, e);
    private void ClearAllClips_Click(object sender, RoutedEventArgs e) => ClearAllRequested?.Invoke(sender, e);
    private void ClearClipsSearchBtn_Click(object sender, RoutedEventArgs e) => ClearSearchRequested?.Invoke(sender, e);
    private void ClipsSearchBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => SearchFocusRequested?.Invoke(sender, e);
    private void ClipsSearchBox_LostFocus(object sender, RoutedEventArgs e) => SearchLostFocus?.Invoke(sender, e);
    private void ClipsSearchBox_TextChanged(object sender, TextChangedEventArgs e) => SearchTextChanged?.Invoke(sender, e);
    private void ListScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e) => ListPreviewMouseWheel?.Invoke(sender, e);
}
