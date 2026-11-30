using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;

namespace FreeIsland.Services;

/// <summary>
/// Registers a global Alt+I hotkey to toggle the FreeIsland expanded view.
/// </summary>
public sealed class HotkeyService : IGlobalHotkey
{
    private const int HotkeyId = 0x4649; // "FI"
    private const uint ModAlt = 0x0001;
    private const uint ModNoRepeat = 0x4000;
    private uint _virtualKey = 0x49;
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
    public string? RegistrationError { get; private set; }

    public void Initialize(Window window, string key = "I")
    {
        if (_registered && _hwnd != IntPtr.Zero)
            UnregisterHotKey(_hwnd, HotkeyId);

        _hwnd = new WindowInteropHelper(window).Handle;
        if (_hwnd == IntPtr.Zero) return;

        if (_hwndSource is null)
        {
            _hwndSource = HwndSource.FromHwnd(_hwnd);
            _hwndSource?.AddHook(WndProc);
        }
        _virtualKey = char.ToUpperInvariant(string.IsNullOrWhiteSpace(key) ? 'I' : key[0]);
        _registered = RegisterHotKey(_hwnd, HotkeyId, ModAlt | ModNoRepeat, _virtualKey);
        RegistrationError = _registered ? null : new Win32Exception(Marshal.GetLastWin32Error()).Message;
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
