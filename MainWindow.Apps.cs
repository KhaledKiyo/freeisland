using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FreeIsland.Services;
using DragEventArgs = System.Windows.DragEventArgs;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace FreeIsland;

public sealed record PinnedAppViewItem(string Name, string ExecutablePath, ImageSource? Icon);

public partial class MainWindow
{
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private void LoadPinnedApps()
    {
        foreach (var app in AppShortcutService.Load())
        {
            _pinnedApps.Add(new PinnedAppViewItem(app.Name, app.ExecutablePath, ExtractAppIcon(app.ExecutablePath)));
        }
        UpdateAppsHeader();
    }

    private void PinApp(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        if (_pinnedApps.Any(a => string.Equals(a.ExecutablePath, path, StringComparison.OrdinalIgnoreCase)))
            return;

        string name = Path.GetFileNameWithoutExtension(path);
        if (string.IsNullOrWhiteSpace(name)) name = path;

        _pinnedApps.Add(new PinnedAppViewItem(name, path, ExtractAppIcon(path)));
        SavePinnedApps();
        UpdateAppsHeader();
    }

    private void SavePinnedApps()
    {
        AppShortcutService.Save(_pinnedApps.Select(a => new PinnedAppItem(a.Name, a.ExecutablePath)));
    }

    private static ImageSource? ExtractAppIcon(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is null) return null;

            IntPtr hIcon = icon.Handle;
            var source = Imaging.CreateBitmapSourceFromHIcon(
                hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch
        {
            return null;
        }
    }

    private void AddAppBtn_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Pin App or Shortcut",
            Filter = "Apps & Shortcuts (*.exe;*.lnk)|*.exe;*.lnk|All Files (*.*)|*.*",
            Multiselect = true,
            DereferenceLinks = false
        };

        if (dialog.ShowDialog(this) == true)
        {
            foreach (var file in dialog.FileNames)
            {
                PinApp(file);
            }
        }
    }

    private void AppItem_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string path }) return;

        SetExpanded(false);
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch
        {
            // Ignore launch errors for missing targets
        }
    }

    private void AppItem_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement { Tag: string path })
        {
            UnpinApp(path);
        }
    }

    private void RemoveAppItem_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement { Tag: string path })
        {
            UnpinApp(path);
        }
    }

    private void UnpinApp(string path)
    {
        var item = _pinnedApps.FirstOrDefault(a => string.Equals(a.ExecutablePath, path, StringComparison.OrdinalIgnoreCase));
        if (item is not null)
        {
            _pinnedApps.Remove(item);
            SavePinnedApps();
            UpdateAppsHeader();
        }
    }

    private void ClearAppsBtn_Click(object sender, RoutedEventArgs e)
    {
        _pinnedApps.Clear();
        SavePinnedApps();
        UpdateAppsHeader();
    }

    private void UpdateAppsHeader()
    {
        AppsEmptyHint.Visibility = _pinnedApps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static bool IsAppShortcutFile(string path)
    {
        string ext = Path.GetExtension(path);
        return string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase)
            || string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase);
    }

    private void AppsPanel_Drop(object sender, DragEventArgs e)
    {
        _isDraggingOver = false;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;

        foreach (var path in paths)
        {
            PinApp(path);
        }
        e.Handled = true;
    }
}
