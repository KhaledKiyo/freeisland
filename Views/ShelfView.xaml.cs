using System.Collections.ObjectModel;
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
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfButton = System.Windows.Controls.Button;

namespace FreeIsland.Views;

public sealed record ShelfFileItem(
    string FileName,
    string FullPath,
    string Subtitle,
    ImageSource? Thumbnail,
    bool IsDirectory,
    bool Exists,
    long SizeBytes,
    bool IsManagedTemp = false)
{
    public string TooltipText => $"{FileName}\n{Subtitle}\n{FullPath}";
}

public partial class ShelfView : System.Windows.Controls.UserControl
{
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif", ".ico"
    };

    private readonly ObservableCollection<ShelfFileItem> _items = [];
    private IShelfStore? _store;
    private Func<string, ImageSource?>? _extractFileIcon;
    private Func<string, ImageSource?>? _extractDirectoryIcon;
    private Point _dragStartPoint;

    public ShelfView()
    {
        InitializeComponent();
        ShelfPanelRoot.Visibility = Visibility.Visible;
        ShelfItemsControl.ItemsSource = _items;
    }

    public event Action<int>? ItemCountChanged;

    public bool IsDraggingFromShelf { get; private set; }

    public void Configure(
        IShelfStore store,
        Func<string, ImageSource?> extractFileIcon,
        Func<string, ImageSource?> extractDirectoryIcon)
    {
        _store = store;
        _extractFileIcon = extractFileIcon;
        _extractDirectoryIcon = extractDirectoryIcon;
    }

    public async Task LoadAsync()
    {
        if (_store is null) throw new InvalidOperationException("Shelf storage has not been configured.");

        var loadResult = await Task.Run(() =>
        {
            ShelfLoadResult result = _store.Load();
            var items = result.Items
                .Where(stored => !string.IsNullOrWhiteSpace(stored.FullPath))
                .Select(stored => CreateShelfItem(stored.FullPath, stored.IsManagedTemp))
                .ToArray();
            return (items, result.Succeeded);
        });

        foreach (var item in loadResult.items)
        {
            if (_items.Any(existing => string.Equals(existing.FullPath, item.FullPath, StringComparison.OrdinalIgnoreCase)))
                continue;
            _items.Add(item);
        }
        UpdateShelfHeader();
        if (!loadResult.Succeeded)
            ShowShelfError("Saved Shelf data couldn't be read. It was kept safe, but changes can't be saved yet.");
    }

    public void SetDropHighlight(bool active)
    {
        ShelfDragOverlay.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        ShelfDropBorder.BorderBrush = new SolidColorBrush(
            (Color)ColorConverter.ConvertFromString(active ? "#5B9BFF" : "#2C2C2C"));
    }

    public Task AddPathsAsync(IEnumerable<string> paths)
    {
        return AddShelfPathsAsync(paths);
    }

    private void ListScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not System.Windows.Controls.ScrollViewer scrollViewer) return;
        e.Handled = true;
        double step = -e.Delta * 0.18;
        scrollViewer.ScrollToVerticalOffset(
            Math.Clamp(scrollViewer.VerticalOffset + step, 0, scrollViewer.ScrollableHeight));
    }

    private async Task AddShelfPathsAsync(IEnumerable<string> paths, bool isManagedTemp = false)
    {
        var pathsToAdd = new List<string>();
        var seen = new HashSet<string>(_items.Select(item => item.FullPath), StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            if (seen.Add(path)) pathsToAdd.Add(path);
        }
        if (pathsToAdd.Count == 0) return;

        // Shell icon extraction and file inspection can block on slow or remote paths.
        try
        {
            var preparedItems = await Task.Run(() => pathsToAdd
                .Select(path => CreateShelfItem(path, isManagedTemp))
                .ToArray());

            var addedItems = new List<ShelfFileItem>(preparedItems.Length);
            foreach (var item in preparedItems)
            {
                if (_items.Any(existing => string.Equals(existing.FullPath, item.FullPath, StringComparison.OrdinalIgnoreCase)))
                    continue;
                _items.Add(item);
                addedItems.Add(item);
            }

            if (addedItems.Count == 0) return;
            UpdateShelfHeader();
            if (SaveShelfItems()) return;

            foreach (var item in addedItems)
                _items.Remove(item);
            if (isManagedTemp)
            {
                foreach (var item in addedItems)
                    _store!.CleanupManagedFile(item.FullPath);
            }
            UpdateShelfHeader();
            ShowShelfError("Couldn't add those items. Your saved Shelf was left unchanged.");
        }
        catch (Exception ex)
        {
            AppLog.Write("Could not prepare files for the Shelf", ex);
            ShowShelfError("Couldn't add those items to Shelf. Try again.");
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
                // Access denied or unavailable.
            }

            return new ShelfFileItem(
                name,
                path,
                subtitle,
                _extractDirectoryIcon?.Invoke(path),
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
                // Ignore size read errors.
            }

            var extension = Path.GetExtension(path);
            var extensionLabel = string.IsNullOrEmpty(extension) ? string.Empty : $" · {extension.TrimStart('.').ToUpperInvariant()}";
            var subtitle = $"{_store!.FormatBytes(sizeBytes)}{extensionLabel}";

            ImageSource? thumbnail = null;
            if (ImageExtensions.Contains(extension))
                thumbnail = LoadImageThumbnail(path);
            thumbnail ??= _extractFileIcon?.Invoke(path);

            return new ShelfFileItem(
                name,
                path,
                subtitle,
                thumbnail,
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
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.DecodePixelWidth = 64;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private void ShelfItem_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(null);
        if (e.ClickCount == 2 && sender is FrameworkElement { Tag: string path })
            OpenPathInShell(path);
    }

    private void ShelfItem_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        if (IsInsideButton(e.OriginalSource as DependencyObject, sender as DependencyObject)) return;

        var currentPosition = e.GetPosition(null);
        if (Math.Abs(currentPosition.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(currentPosition.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        if (sender is FrameworkElement { Tag: string path } && (File.Exists(path) || Directory.Exists(path)))
            BeginShelfDragDrop((DependencyObject)sender, [path]);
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

    private void DragAllShelfBtn_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) =>
        _dragStartPoint = e.GetPosition(null);

    private void DragAllShelfBtn_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        var currentPosition = e.GetPosition(null);
        if (Math.Abs(currentPosition.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(currentPosition.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        var existingPaths = _items
            .Select(item => item.FullPath)
            .Where(path => File.Exists(path) || Directory.Exists(path))
            .ToArray();
        if (existingPaths.Length > 0)
            BeginShelfDragDrop((DependencyObject)sender, existingPaths);
    }

    private void BeginShelfDragDrop(DependencyObject source, string[] paths)
    {
        IsDraggingFromShelf = true;
        try
        {
            var data = new DataObject(DataFormats.FileDrop, paths);
            DragDrop.DoDragDrop(source, data, DragDropEffects.Copy);
        }
        finally
        {
            IsDraggingFromShelf = false;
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
            // Ignore shell launch errors.
        }
    }

    private void OpenShelfItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string path })
            OpenPathInShell(path);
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
            // Ignore Explorer errors.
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
            // Ignore clipboard errors.
        }
    }

    private static void CopyFilePathsToClipboard(IEnumerable<string> paths)
    {
        try
        {
            var collection = new StringCollection();
            foreach (var path in paths)
                collection.Add(path);
            if (collection.Count > 0)
                Clipboard.SetFileDropList(collection);
        }
        catch
        {
            // Ignore clipboard errors.
        }
    }

    private async void PasteShelfBtn_Click(object sender, RoutedEventArgs e) => await PasteFromClipboardToShelfAsync();

    private async Task PasteFromClipboardToShelfAsync()
    {
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                var dropped = Clipboard.GetFileDropList().Cast<string>().ToArray();
                if (dropped.Length > 0)
                {
                    await AddShelfPathsAsync(dropped);
                    return;
                }
            }

            if (Clipboard.ContainsImage())
            {
                var image = Clipboard.GetImage();
                if (image is not null)
                {
                    var backgroundImage = image.CloneCurrentValue();
                    if (!backgroundImage.CanFreeze)
                    {
                        ShowShelfError("Couldn't prepare that clipboard image for Shelf.");
                        return;
                    }
                    backgroundImage.Freeze();
                    var savedPath = await Task.Run(() => _store!.SaveClipboardImage(backgroundImage));
                    if (savedPath is not null)
                    {
                        await AddShelfPathsAsync([savedPath], isManagedTemp: true);
                        return;
                    }
                    ShowShelfError("Couldn't save the clipboard image to Shelf.");
                    return;
                }
            }

            ShelfStatusText.Text = "Clipboard has no files or image to stage";
        }
        catch (Exception ex)
        {
            AppLog.Write("Could not read clipboard content for Shelf", ex);
            ShowShelfError("Couldn't read the clipboard. Try again.");
        }
    }

    private void RemoveShelfItem_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { Tag: string path }) return;

        var item = _items.FirstOrDefault(entry => string.Equals(entry.FullPath, path, StringComparison.OrdinalIgnoreCase));
        if (item is null) return;

        int index = _items.IndexOf(item);
        _items.Remove(item);
        UpdateShelfHeader();
        if (!SaveShelfItems())
        {
            _items.Insert(index, item);
            UpdateShelfHeader();
            ShowShelfError("Couldn't save Shelf changes. The item was kept.");
            return;
        }
        if (item.IsManagedTemp)
            _store!.CleanupManagedFile(item.FullPath);
    }

    private void RemoveMissingShelfItems_Click(object sender, RoutedEventArgs e)
    {
        var previousItems = _items.ToArray();
        bool removedAny = false;
        for (int i = _items.Count - 1; i >= 0; i--)
        {
            var item = _items[i];
            if (!File.Exists(item.FullPath) && !Directory.Exists(item.FullPath))
            {
                _items.RemoveAt(i);
                removedAny = true;
            }
        }

        if (removedAny)
        {
            UpdateShelfHeader();
            if (!SaveShelfItems())
            {
                RestoreItems(previousItems);
                ShowShelfError("Couldn't save Shelf changes. Missing items were kept.");
            }
        }
    }

    private void ClearShelfBtn_Click(object sender, RoutedEventArgs e)
    {
        var previousItems = _items.ToArray();
        _items.Clear();
        UpdateShelfHeader();
        if (!SaveShelfItems())
        {
            RestoreItems(previousItems);
            ShowShelfError("Couldn't save Shelf changes. Your items were kept.");
            return;
        }
        foreach (var item in previousItems.Where(item => item.IsManagedTemp))
            _store!.CleanupManagedFile(item.FullPath);
    }

    private void UpdateShelfHeader()
    {
        ShelfStatusText.Foreground = new SolidColorBrush(Color.FromRgb(110, 110, 110));
        ItemCountChanged?.Invoke(_items.Count);
        bool hasItems = _items.Count > 0;
        ShelfEmptyHint.Visibility = hasItems ? Visibility.Collapsed : Visibility.Visible;
        DragAllShelfBtn.IsEnabled = hasItems;
        ClearShelfBtn.IsEnabled = hasItems;

        if (!hasItems)
        {
            ShelfStatusText.Text = "Drag out, double-click, or right-click";
            return;
        }

        long totalBytes = _items.Where(item => item.Exists && !item.IsDirectory).Sum(item => item.SizeBytes);
        string countLabel = $"{_items.Count} {(_items.Count == 1 ? "item" : "items")}";
        ShelfStatusText.Text = totalBytes > 0
            ? $"{countLabel} · {_store!.FormatBytes(totalBytes)}"
            : countLabel;
    }

    private bool SaveShelfItems()
    {
        try
        {
            if (_store!.Save(_items.Select(item => new ShelfStoredItem(item.FullPath, item.IsManagedTemp))))
                return true;
        }
        catch (Exception ex)
        {
            AppLog.Write("Could not save Shelf items", ex);
        }

        ShowShelfError("Couldn't save Shelf changes. Your saved items were kept unchanged.");
        return false;
    }

    private void RestoreItems(IEnumerable<ShelfFileItem> items)
    {
        _items.Clear();
        foreach (var item in items)
            _items.Add(item);
        UpdateShelfHeader();
    }

    private void ShowShelfError(string message)
    {
        ShelfStatusText.Text = message;
        ShelfStatusText.Foreground = new SolidColorBrush(Color.FromRgb(224, 108, 117));
    }
}
