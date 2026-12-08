using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using FreeIsland.Views;
using DragEventArgs = System.Windows.DragEventArgs;
using DataFormats = System.Windows.DataFormats;

namespace FreeIsland;

public partial class MainWindow
{
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;

    private static ImageSource? ExtractDirectoryIcon(string path)
    {
        try
        {
            var info = new SHFILEINFO();
            SHGetFileInfo(
                path,
                FILE_ATTRIBUTE_DIRECTORY,
                ref info,
                (uint)Marshal.SizeOf<SHFILEINFO>(),
                SHGFI_ICON | SHGFI_LARGEICON | SHGFI_USEFILEATTRIBUTES);
            return info.hIcon != IntPtr.Zero ? CreateFrozenBitmapFromHIcon(info.hIcon) : null;
        }
        catch
        {
            return null;
        }
    }

    private void Window_PreviewDragEnter(object sender, DragEventArgs e)
    {
        if (ShelfPanel.IsDraggingFromShelf || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;

        _isDraggingOver = true;
        _collapseTimer.Stop();
        if (AppsPanel.Visibility != Visibility.Visible)
        {
            SelectTab(TabId.Shelf);
            ShelfPanel.SetDropHighlight(true);
        }
        SetExpanded(true);
    }

    private void Window_PreviewDragLeave(object sender, DragEventArgs e)
    {
        if (_isDraggingApp || ShelfPanel.IsDraggingFromShelf) return;
        _isDraggingOver = false;
        ShelfPanel.SetDropHighlight(false);
        _collapseTimer.Start();
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        _isDraggingOver = false;
        ShelfPanel.SetDropHighlight(false);

        if (ShelfPanel.IsDraggingFromShelf) return;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;

        _ = ShelfPanel.AddPathsAsync(paths);
    }
}
