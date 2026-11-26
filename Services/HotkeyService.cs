using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FreeIsland.Services;

/// <summary>
/// Registers a global Alt+I hotkey to toggle the FreeIsland expanded view.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private const int HotkeyId = 0x4649; // "FI"
    private const uint ModAlt = 0x0001;
    private const uint ModNoRepeat = 0x4000;
    private const uint VkI = 0x49;
    private const int WmHotkey = 0x0312;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private HwndSource? _hwndSource;
    private IntPtr _hwnd;
    private bool _registered;

    public event Action? HotkeyPressed;

    public void Initialize(Window window)
    {
        _hwnd = new WindowInteropHelper(window).Handle;
        if (_hwnd == IntPtr.Zero) return;

        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);
        _registered = RegisterHotKey(_hwnd, HotkeyId, ModAlt | ModNoRepeat, VkI);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            HotkeyPressed?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_registered && _hwnd != IntPtr.Zero)
        {
            UnregisterHotKey(_hwnd, HotkeyId);
            _registered = false;
        }
        _hwndSource?.RemoveHook(WndProc);
        _hwndSource = null;
    }
}
