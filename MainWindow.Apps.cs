using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FreeIsland.Services;
using DragDrop = System.Windows.DragDrop;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using DataFormats = System.Windows.DataFormats;
using DataObject = System.Windows.DataObject;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using Point = System.Windows.Point;

namespace FreeIsland;

public sealed record PinnedAppViewItem(string Name, string ExecutablePath, ImageSource? Icon);

public partial class MainWindow
{
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SHGetFileInfo(
        string pszPath,
        uint dwFileAttributes,
        ref SHFILEINFO psfi,
        uint cbFileInfo,
        uint uFlags);

    [DllImport("shell32.dll", CharSet = CharSet.Auto)]
    private static extern uint ExtractIconEx(
        string lpszFile,
        int nIconIndex,
        IntPtr[]? phiconLarge,
        IntPtr[]? phiconSmall,
        uint nIcons);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
        void Resolve(IntPtr hwnd, int fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    private async Task LoadPinnedAppsAsync()
    {
        var apps = await Task.Run(() => _services.Apps.Load()
            .Select(app => new PinnedAppViewItem(app.Name, app.ExecutablePath, ExtractAppIcon(app.ExecutablePath)))
            .ToArray());
        foreach (var app in apps)
        {
            _pinnedApps.Add(app);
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
        _services.Apps.Save(_pinnedApps.Select(a => new PinnedAppItem(a.Name, a.ExecutablePath)));
    }

    private static ImageSource? ExtractAppIcon(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;

            // Resolve .lnk shortcuts to their icon location or target executable so Windows doesn't add the shortcut arrow
            if (string.Equals(Path.GetExtension(path), ".lnk", StringComparison.OrdinalIgnoreCase))
            {
                var lnkIcon = ExtractShortcutTargetIcon(path);
                if (lnkIcon is not null) return lnkIcon;
            }

            var shfi = new SHFILEINFO();
            SHGetFileInfo(path, 0, ref shfi, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON | SHGFI_LARGEICON);
            if (shfi.hIcon != IntPtr.Zero)
            {
                return CreateFrozenBitmapFromHIcon(shfi.hIcon);
            }

            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is null) return null;

            var fallbackSource = Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            fallbackSource.Freeze();
            return fallbackSource;
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? ExtractShortcutTargetIcon(string lnkPath)
    {
        try
        {
            var link = (IShellLinkW)new ShellLink();
            ((IPersistFile)link).Load(lnkPath, 0);

            var iconSb = new StringBuilder(260);
            link.GetIconLocation(iconSb, iconSb.Capacity, out int iconIndex);
            string iconPath = Environment.ExpandEnvironmentVariables(iconSb.ToString().Trim());
            if (!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath))
            {
                var fromLocation = ExtractIconByIndex(iconPath, iconIndex);
                if (fromLocation is not null) return fromLocation;
            }

            var targetSb = new StringBuilder(260);
            link.GetPath(targetSb, targetSb.Capacity, IntPtr.Zero, 0);
            string targetPath = Environment.ExpandEnvironmentVariables(targetSb.ToString().Trim());
            if (!string.IsNullOrWhiteSpace(targetPath) && File.Exists(targetPath))
            {
                var shfi = new SHFILEINFO();
                SHGetFileInfo(targetPath, 0, ref shfi, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON | SHGFI_LARGEICON);
                if (shfi.hIcon != IntPtr.Zero)
                {
                    return CreateFrozenBitmapFromHIcon(shfi.hIcon);
                }
            }
        }
        catch
        {
            // Fall back to standard extraction
        }
        return null;
    }

    private static ImageSource? ExtractIconByIndex(string filePath, int iconIndex)
    {
        var large = new IntPtr[1];
        if (ExtractIconEx(filePath, iconIndex, large, null, 1) > 0 && large[0] != IntPtr.Zero)
        {
            return CreateFrozenBitmapFromHIcon(large[0]);
        }
        return null;
    }

    private static ImageSource CreateFrozenBitmapFromHIcon(IntPtr hIcon)
    {
        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(
                hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            DestroyIcon(hIcon);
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

        _isDialogOpen = true;
        _collapseTimer.Stop();
        try
        {
            if (dialog.ShowDialog(this) == true)
            {
                foreach (var file in dialog.FileNames)
                {
                    PinApp(file);
                }
            }
        }
        finally
        {
            _isDialogOpen = false;
        }
    }

    private const string AppDragFormat = "FreeIslandPinnedApp";
    private Point _appDragStartPoint;
    private string? _draggingAppPath;
    private bool _didDragApp;

    private void AppItem_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string path }) return;
        _appDragStartPoint = e.GetPosition(null);
        _draggingAppPath = path;
        _didDragApp = false;
    }

    private void AppItem_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || string.IsNullOrEmpty(_draggingAppPath)) return;

        Point current = e.GetPosition(null);
        if (Math.Abs(current.X - _appDragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(current.Y - _appDragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _didDragApp = true;
        string dragPath = _draggingAppPath;
        _draggingAppPath = null;
        _isDraggingApp = true;
        _isDraggingOver = true;
        _collapseTimer.Stop();

        try
        {
            DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(AppDragFormat, dragPath), DragDropEffects.Move);
        }
        finally
        {
            _isDraggingApp = false;
            _isDraggingOver = false;
            _collapseTimer.Stop();
            SavePinnedApps();
            if (!IslandBorder.IsMouseOver && !IsInteracting())
            {
                _collapseTimer.Start();
            }
        }
    }

    private void AppItem_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_didDragApp)
        {
            _didDragApp = false;
            _draggingAppPath = null;
            return;
        }

        _draggingAppPath = null;
        if (sender is not FrameworkElement { Tag: string path }) return;

        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            SetExpanded(false);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not launch {Path.GetFileName(path)}: {ex.Message}", "FreeIsland", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void AppItem_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(AppDragFormat)) return;
        e.Effects = DragDropEffects.Move;
        e.Handled = true;

        if (e.Data.GetData(AppDragFormat) is not string sourcePath) return;
        if (sender is not FrameworkElement { Tag: string targetPath }) return;
        if (string.Equals(sourcePath, targetPath, StringComparison.OrdinalIgnoreCase)) return;

        int oldIndex = -1;
        int newIndex = -1;
        for (int i = 0; i < _pinnedApps.Count; i++)
        {
            if (string.Equals(_pinnedApps[i].ExecutablePath, sourcePath, StringComparison.OrdinalIgnoreCase))
                oldIndex = i;
            else if (string.Equals(_pinnedApps[i].ExecutablePath, targetPath, StringComparison.OrdinalIgnoreCase))
                newIndex = i;
        }

        if (oldIndex >= 0 && newIndex >= 0 && oldIndex != newIndex)
        {
            _pinnedApps.Move(oldIndex, newIndex);
        }
    }

    private void AppItem_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(AppDragFormat))
        {
            e.Handled = true;
        }
    }

    private void AppItem_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement { Tag: string path })
        {
            var result = MessageBox.Show(
                this,
                $"Unpin {Path.GetFileNameWithoutExtension(path)}?",
                "Unpin app",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (result == MessageBoxResult.Yes) UnpinApp(path);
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
        if (_pinnedApps.Count == 0) return;
        var result = MessageBox.Show(
            this,
            "Remove all pinned apps?",
            "Clear pinned apps",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes) return;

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

    private void AppsPanel_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(AppDragFormat))
        {
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
        }
    }

    private void AppsPanel_Drop(object sender, DragEventArgs e)
    {
        _isDraggingOver = false;
        if (e.Data.GetDataPresent(AppDragFormat))
        {
            e.Handled = true;
            return;
        }

        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;

        foreach (var path in paths)
        {
            if (IsAppShortcutFile(path) && File.Exists(path))
                PinApp(path);
        }
        e.Handled = true;
    }
}
