using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace FreeIsland.Services;

/// <summary>
/// Monitors the foreground window and reports when a fullscreen application
/// covers the monitor hosting the FreeIsland window.
/// </summary>
public sealed class FullscreenService : IFullscreenMonitor
{
    private const uint MonitorDefaultToNearest = 2;

    private static readonly HashSet<string> IgnoredShellClasses = new(StringComparer.Ordinal)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow"
    };

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsZoomed(IntPtr hWnd);


    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect lpRect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo
    {
        public int cbSize;
        public NativeRect rcMonitor;
        public NativeRect rcWork;
        public uint dwFlags;
    }

    private readonly DispatcherTimer _pollTimer;
    private IntPtr _selfHwnd;

    public bool IsFullscreen { get; private set; }
    public bool IsMaximized { get; private set; }
    public event Action? DisplayStateChanged;

    public FullscreenService()
    {
        _pollTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(450)
        };
        _pollTimer.Tick += (_, _) => CheckDisplayState();
    }

    public void Initialize(Window window)
    {
        _selfHwnd = new WindowInteropHelper(window).Handle;
        CheckDisplayState();
        _pollTimer.Start();
    }

    private void CheckDisplayState()
    {
        var (fullscreenNow, maximizedNow) = DetectForegroundWindowState();
        if (fullscreenNow == IsFullscreen && maximizedNow == IsMaximized) return;

        IsFullscreen = fullscreenNow;
        IsMaximized = maximizedNow;
        DisplayStateChanged?.Invoke();
    }

    private (bool IsFullscreen, bool IsMaximized) DetectForegroundWindowState()
    {
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == _selfHwnd) return (false, false);
        IntPtr root = GetAncestor(fg, 2 /* GA_ROOT */);
        if (root != IntPtr.Zero) fg = root;
        if (fg == _selfHwnd) return (false, false);
        if (fg == GetDesktopWindow() || fg == GetShellWindow()) return (false, false);
        if (!IsWindowVisible(fg) || IsIconic(fg)) return (false, false);

        var className = new StringBuilder(64);
        if (GetClassName(fg, className, className.Capacity) > 0 &&
            IgnoredShellClasses.Contains(className.ToString()))
        {
            return (false, false);
        }

        IntPtr fgMonitor = MonitorFromWindow(fg, MonitorDefaultToNearest);
        if (fgMonitor == IntPtr.Zero) return (false, false);

        if (_selfHwnd != IntPtr.Zero)
        {
            IntPtr selfMonitor = MonitorFromWindow(_selfHwnd, MonitorDefaultToNearest);
            if (selfMonitor != IntPtr.Zero && fgMonitor != selfMonitor)
            {
                return (false, false);
            }
        }

        bool maximized = IsZoomed(fg);
        if (!GetWindowRect(fg, out var winRect)) return (false, maximized);

        var monInfo = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(fgMonitor, ref monInfo)) return (false, maximized);

        var monRect = monInfo.rcMonitor;
        bool fullscreen = winRect.Left <= monRect.Left + 2
            && winRect.Top <= monRect.Top + 2
            && winRect.Right >= monRect.Right - 2
            && winRect.Bottom >= monRect.Bottom - 2;
        return (fullscreen, maximized);
    }

    public void Dispose()
    {
        _pollTimer.Stop();
    }
}
