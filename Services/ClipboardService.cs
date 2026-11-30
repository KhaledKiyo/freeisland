using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FreeIsland.Services;

public sealed class ClipboardService : IDisposable
{
    private const int WmClipboardUpdate = 0x031D;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    private HwndSource? _hwndSource;
    private IntPtr _hwnd;
    private bool _suppressNext;

    public event Action<string>? TextCopied;
    public bool IsMonitoring { get; private set; }

    public void Initialize(Window window)
    {
        _hwnd = new WindowInteropHelper(window).Handle;
        if (_hwnd == IntPtr.Zero) return;

        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);
    }

    public bool SetMonitoring(bool enabled)
    {
        if (_hwnd == IntPtr.Zero) return !enabled;
        if (enabled == IsMonitoring) return true;

        bool updated = enabled
            ? AddClipboardFormatListener(_hwnd)
            : RemoveClipboardFormatListener(_hwnd);
        if (updated)
        {
            IsMonitoring = enabled;
        }

        return updated;
    }

    public void CopyText(string text)
    {
        try
        {
            _suppressNext = IsMonitoring;
            Clipboard.SetText(text);
        }
        catch
        {
            _suppressNext = false;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmClipboardUpdate && IsMonitoring)
        {
            if (_suppressNext)
            {
                _suppressNext = false;
            }
            else
            {
                TryReadClipboard();
            }
        }
        return IntPtr.Zero;
    }

    private void TryReadClipboard()
    {
        try
        {
            if (Clipboard.ContainsText())
            {
                string text = Clipboard.GetText();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    TextCopied?.Invoke(text.Trim());
                }
            }
        }
        catch
        {
            // Clipboard temporarily locked by another app
        }
    }

    public void Dispose()
    {
        if (_hwnd != IntPtr.Zero && IsMonitoring)
        {
            RemoveClipboardFormatListener(_hwnd);
            IsMonitoring = false;
        }
        if (_hwnd != IntPtr.Zero)
        {
            _hwnd = IntPtr.Zero;
        }
        _hwndSource?.RemoveHook(WndProc);
        _hwndSource = null;
    }
}
