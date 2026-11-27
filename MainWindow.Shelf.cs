using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using DragEventArgs = System.Windows.DragEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace FreeIsland;

public partial class MainWindow
{
    private void Window_PreviewDragEnter(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

        _isDraggingOver = true;
        _collapseTimer.Stop();
        if (AppsPanel.Visibility != Visibility.Visible)
        {
            SelectTab(1);
        }
        SetExpanded(true);
    }

    private void Window_PreviewDragLeave(object sender, DragEventArgs e)
    {
        if (_isDraggingApp) return;
        _isDraggingOver = false;
        _collapseTimer.Start();
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        _isDraggingOver = false;

        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;

        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            if (_shelfFiles.Any(f => string.Equals(f.FullPath, path, StringComparison.OrdinalIgnoreCase)))
                continue;

            var name = Path.GetFileName(path);
            if (string.IsNullOrEmpty(name)) name = path;
            _shelfFiles.Add(new ShelfFileItem(name, path));
        }

        UpdateShelfHeader();
    }

    private void ShelfItem_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);

        if (e.ClickCount == 2 && sender is FrameworkElement { Tag: string path } && File.Exists(path))
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
    }

    private void ShelfItem_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;

        var currentPos = e.GetPosition(null);
        if (Math.Abs(currentPos.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(currentPos.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        if (sender is FrameworkElement { Tag: string path } && (File.Exists(path) || Directory.Exists(path)))
        {
            var data = new DataObject(DataFormats.FileDrop, new[] { path });
            DragDrop.DoDragDrop((DependencyObject)sender, data, DragDropEffects.Copy | DragDropEffects.Move);
        }
    }

    private void RemoveShelfItem_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { Tag: string path }) return;

        var item = _shelfFiles.FirstOrDefault(f => string.Equals(f.FullPath, path, StringComparison.OrdinalIgnoreCase));
        if (item is not null)
        {
            _shelfFiles.Remove(item);
            UpdateShelfHeader();
        }
    }

    private void ClearShelfBtn_Click(object sender, RoutedEventArgs e)
    {
        _shelfFiles.Clear();
        UpdateShelfHeader();
    }

    private void UpdateShelfHeader()
    {
        ShelfEmptyHint.Visibility = _shelfFiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        TabShelfBtn.Content = _shelfFiles.Count == 0 ? "Shelf" : $"Shelf ({_shelfFiles.Count})";
    }
}
