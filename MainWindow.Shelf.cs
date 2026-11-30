using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FreeIsland.Services;
using Clipboard = System.Windows.Clipboard;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using DataFormats = System.Windows.DataFormats;
using DataObject = System.Windows.DataObject;
using DragDrop = System.Windows.DragDrop;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfButton = System.Windows.Controls.Button;

namespace FreeIsland;

public partial class MainWindow
{
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif", ".ico"
    };

    private bool _isDraggingFromShelf;

    private async Task LoadShelfItemsAsync()
    {
        var items = await Task.Run(() => _services.Shelf.Load()
            .Where(stored => !string.IsNullOrWhiteSpace(stored.FullPath))
            .Select(stored => CreateShelfItem(stored.FullPath, stored.IsManagedTemp))
            .ToArray());
        foreach (var item in items)
        {
            if (_shelfFiles.Any(f => string.Equals(f.FullPath, item.FullPath, StringComparison.OrdinalIgnoreCase)))
                continue;

            _shelfFiles.Add(item);
        }
        UpdateShelfHeader();
    }

    private void SaveShelfItems()
    {
        _services.Shelf.Save(_shelfFiles.Select(f => new ShelfStoredItem(f.FullPath, f.IsManagedTemp)));
    }

    private void AddShelfPaths(IEnumerable<string> paths, bool isManagedTemp = false)
    {
        bool added = false;
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            if (_shelfFiles.Any(f => string.Equals(f.FullPath, path, StringComparison.OrdinalIgnoreCase)))
                continue;

            _shelfFiles.Add(CreateShelfItem(path, isManagedTemp));
            added = true;
        }

        if (added)
        {
            UpdateShelfHeader();
            SaveShelfItems();
        }
    }

    private ShelfFileItem CreateShelfItem(string path, bool isManagedTemp = false)
    {
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrEmpty(name)) name = path;

        if (Directory.Exists(path))
        {
            string subtitle = "Folder";
            try
            {
                int entryCount = Directory.EnumerateFileSystemEntries(path).Take(1000).Count();
                subtitle = entryCount >= 1000 ? "Folder · 999+ items" : $"Folder · {entryCount} {(entryCount == 1 ? "item" : "items")}";
            }
            catch
            {
                // Access denied or unavailable
            }

            return new ShelfFileItem(
                name,
                path,
                subtitle,
                ExtractDirectoryIcon(path),
                IsDirectory: true,
                Exists: true,
                SizeBytes: 0,
                IsManagedTemp: isManagedTemp);
        }

        if (File.Exists(path))
        {
            long sizeBytes = 0;
            try
            {
                sizeBytes = new FileInfo(path).Length;
            }
            catch
            {
                // Ignore size read errors
            }

            var ext = Path.GetExtension(path);
            var extLabel = string.IsNullOrEmpty(ext) ? string.Empty : $" · {ext.TrimStart('.').ToUpperInvariant()}";
            var subtitle = $"{_services.Shelf.FormatBytes(sizeBytes)}{extLabel}";

            ImageSource? thumb = null;
            if (ImageExtensions.Contains(ext))
            {
                thumb = LoadImageThumbnail(path);
            }
            thumb ??= ExtractAppIcon(path);

            return new ShelfFileItem(
                name,
                path,
                subtitle,
                thumb,
                IsDirectory: false,
                Exists: true,
                SizeBytes: sizeBytes,
                IsManagedTemp: isManagedTemp);
        }

        return new ShelfFileItem(
            name,
            path,
            "Missing on disk",
            Thumbnail: null,
            IsDirectory: false,
            Exists: false,
            SizeBytes: 0,
            IsManagedTemp: isManagedTemp);
    }

    private static ImageSource? LoadImageThumbnail(string path)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.DecodePixelWidth = 64;
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? ExtractDirectoryIcon(string path)
    {
        try
        {
            var shfi = new SHFILEINFO();
            SHGetFileInfo(
                path,
                FILE_ATTRIBUTE_DIRECTORY,
                ref shfi,
                (uint)Marshal.SizeOf<SHFILEINFO>(),
                SHGFI_ICON | SHGFI_LARGEICON | SHGFI_USEFILEATTRIBUTES);
            return shfi.hIcon != IntPtr.Zero ? CreateFrozenBitmapFromHIcon(shfi.hIcon) : null;
        }
        catch
        {
            return null;
        }
    }

    private void SetShelfDropHighlight(bool active)
    {
        ShelfDragOverlay.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        ShelfDropBorder.BorderBrush = new SolidColorBrush(
            (Color)ColorConverter.ConvertFromString(active ? "#5B9BFF" : "#2C2C2C"));
    }

    private void Window_PreviewDragEnter(object sender, DragEventArgs e)
    {
        if (_isDraggingFromShelf || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;

        _isDraggingOver = true;
        _collapseTimer.Stop();
        if (AppsPanel.Visibility != Visibility.Visible)
        {
            SelectTab(TabId.Shelf);
            SetShelfDropHighlight(true);
        }
        SetExpanded(true);
    }

    private void Window_PreviewDragLeave(object sender, DragEventArgs e)
    {
        if (_isDraggingApp || _isDraggingFromShelf) return;
        _isDraggingOver = false;
        SetShelfDropHighlight(false);
        _collapseTimer.Start();
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        _isDraggingOver = false;
        SetShelfDropHighlight(false);

        if (_isDraggingFromShelf) return;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;

        AddShelfPaths(paths);
    }

    private void ShelfItem_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);

        if (e.ClickCount == 2 && sender is FrameworkElement { Tag: string path })
        {
            OpenPathInShell(path);
        }
    }

    private void ShelfItem_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        if (IsInsideButton(e.OriginalSource as DependencyObject, sender as DependencyObject)) return;

        var currentPos = e.GetPosition(null);
        if (Math.Abs(currentPos.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(currentPos.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        if (sender is FrameworkElement { Tag: string path } && (File.Exists(path) || Directory.Exists(path)))
        {
            BeginShelfDragDrop((DependencyObject)sender, [path]);
        }
    }

    private static bool IsInsideButton(DependencyObject? source, DependencyObject? root)
    {
        while (source is not null && source != root)
        {
            if (source is WpfButton) return true;
            source = VisualTreeHelper.GetParent(source);
        }
        return false;
    }

    private void DragAllShelfBtn_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);
    }

    private void DragAllShelfBtn_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;

        var currentPos = e.GetPosition(null);
        if (Math.Abs(currentPos.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(currentPos.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var existingPaths = _shelfFiles
            .Select(f => f.FullPath)
            .Where(p => File.Exists(p) || Directory.Exists(p))
            .ToArray();

        if (existingPaths.Length > 0)
        {
            BeginShelfDragDrop((DependencyObject)sender, existingPaths);
        }
    }

    private void BeginShelfDragDrop(DependencyObject source, string[] paths)
    {
        _isDraggingFromShelf = true;
        try
        {
            var data = new DataObject(DataFormats.FileDrop, paths);
            DragDrop.DoDragDrop(source, data, DragDropEffects.Copy);
        }
        finally
        {
            _isDraggingFromShelf = false;
        }
    }

    private static void OpenPathInShell(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return;
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell launch errors
        }
    }

    private void OpenShelfItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string path })
        {
            OpenPathInShell(path);
        }
    }

    private void RevealShelfItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string path }) return;
        if (!File.Exists(path) && !Directory.Exists(path)) return;

        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch
        {
            // Ignore explorer errors
        }
    }

    private void CopyShelfItem_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { Tag: string path }) return;
        if (!File.Exists(path) && !Directory.Exists(path)) return;

        CopyFilePathsToClipboard([path]);
        ShelfStatusText.Text = "Copied file to clipboard";
    }

    private void CopyShelfItemPath_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string path }) return;
        try
        {
            Clipboard.SetText(path);
            ShelfStatusText.Text = "Copied path to clipboard";
        }
        catch
        {
            // Ignore clipboard errors
        }
    }

    private static void CopyFilePathsToClipboard(IEnumerable<string> paths)
    {
        try
        {
            var collection = new StringCollection();
            foreach (var path in paths)
            {
                collection.Add(path);
            }
            if (collection.Count > 0)
            {
                Clipboard.SetFileDropList(collection);
            }
        }
        catch
        {
            // Ignore clipboard errors
        }
    }

    private void PasteShelfBtn_Click(object sender, RoutedEventArgs e)
    {
        PasteFromClipboardToShelf();
    }

    private void ShelfPanel_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.V && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            e.Handled = true;
            PasteFromClipboardToShelf();
        }
    }

    private void PasteFromClipboardToShelf()
    {
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                var dropped = Clipboard.GetFileDropList().Cast<string>().ToArray();
                if (dropped.Length > 0)
                {
                    AddShelfPaths(dropped);
                    return;
                }
            }

            if (Clipboard.ContainsImage())
            {
                var image = Clipboard.GetImage();
                if (image is not null)
                {
                    var savedPath = _services.Shelf.SaveClipboardImage(image);
                    if (savedPath is not null)
                    {
                        AddShelfPaths([savedPath], isManagedTemp: true);
                        return;
                    }
                }
            }

            ShelfStatusText.Text = "Clipboard has no files or image to stage";
        }
        catch
        {
            // Ignore clipboard errors
        }
    }

    private void RemoveShelfItem_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { Tag: string path }) return;

        var item = _shelfFiles.FirstOrDefault(f => string.Equals(f.FullPath, path, StringComparison.OrdinalIgnoreCase));
        if (item is not null)
        {
            if (item.IsManagedTemp)
            {
                _services.Shelf.CleanupManagedFile(item.FullPath);
            }
            _shelfFiles.Remove(item);
            UpdateShelfHeader();
            SaveShelfItems();
        }
    }

    private void RemoveMissingShelfItems_Click(object sender, RoutedEventArgs e)
    {
        bool removedAny = false;
        for (int i = _shelfFiles.Count - 1; i >= 0; i--)
        {
            var item = _shelfFiles[i];
            if (!File.Exists(item.FullPath) && !Directory.Exists(item.FullPath))
            {
                _shelfFiles.RemoveAt(i);
                removedAny = true;
            }
        }

        if (removedAny)
        {
            UpdateShelfHeader();
            SaveShelfItems();
        }
    }

    private void ClearShelfBtn_Click(object sender, RoutedEventArgs e)
    {
        foreach (var item in _shelfFiles)
        {
            if (item.IsManagedTemp)
            {
                _services.Shelf.CleanupManagedFile(item.FullPath);
            }
        }

        _shelfFiles.Clear();
        UpdateShelfHeader();
        SaveShelfItems();
    }

    private void UpdateShelfHeader()
    {
        bool hasItems = _shelfFiles.Count > 0;
        ShelfEmptyHint.Visibility = hasItems ? Visibility.Collapsed : Visibility.Visible;
        TabShelfBtn.Content = hasItems ? $"Shelf ({_shelfFiles.Count})" : "Shelf";

        DragAllShelfBtn.IsEnabled = hasItems;
        ClearShelfBtn.IsEnabled = hasItems;

        if (!hasItems)
        {
            ShelfStatusText.Text = "Drag out, double-click, or right-click";
            return;
        }

        long totalBytes = _shelfFiles.Where(f => f.Exists && !f.IsDirectory).Sum(f => f.SizeBytes);
        string countLabel = $"{_shelfFiles.Count} {(_shelfFiles.Count == 1 ? "item" : "items")}";
        ShelfStatusText.Text = totalBytes > 0
            ? $"{countLabel} · {_services.Shelf.FormatBytes(totalBytes)}"
            : countLabel;
    }
}
