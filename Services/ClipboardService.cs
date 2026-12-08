using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;

namespace FreeIsland.Services;

public sealed class ClipboardService : IClipboardMonitor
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
    private volatile bool _isMonitoring;
    private string? _suppressedText;
    private DateTimeOffset _suppressionExpiresUtc;
    private readonly AutoResetEvent _readRequested = new(false);
    private readonly Thread _readerThread;
    private volatile bool _disposed;
    private readonly object _suppressionLock = new();
    private static readonly TimeSpan SuppressionWindow = TimeSpan.FromSeconds(2);
    private const int MaximumClipboardCharacters = 100 * 1024;

    public event Action<string>? TextCopied;
    public bool IsMonitoring => _isMonitoring;

    public ClipboardService()
    {
        _readerThread = new Thread(ReadWorker) { IsBackground = true, Name = "FreeIsland clipboard reader" };
        _readerThread.SetApartmentState(ApartmentState.STA);
        _readerThread.Start();
    }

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
            _isMonitoring = enabled;
        }

        return updated;
    }

    public bool CopyText(string text)
    {
        try
        {
            if (IsMonitoring)
            {
                lock (_suppressionLock)
                {
                    _suppressedText = text;
                    _suppressionExpiresUtc = DateTimeOffset.UtcNow + SuppressionWindow;
                }
            }
            Clipboard.SetText(text);
            return true;
        }
        catch
        {
            lock (_suppressionLock) _suppressedText = null;
            return false;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmClipboardUpdate && IsMonitoring)
        {
            _readRequested.Set();
        }
        return IntPtr.Zero;
    }

    private void TryReadClipboard()
    {
        if (!IsMonitoring || _disposed) return;
        try
        {
            var data = Clipboard.GetDataObject();
            if (data is null || IsExcludedClipboardData(data)) return;

            if (data.GetDataPresent(DataFormats.UnicodeText) || data.GetDataPresent(DataFormats.Text))
            {
                string text = Clipboard.GetText();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    if (IsOurRecentCopy(text)) return;
                    if (text.Length > MaximumClipboardCharacters)
                        text = text[..MaximumClipboardCharacters];
                    TextCopied?.Invoke(text);
                }
            }
        }
        catch
        {
            // Clipboard temporarily locked by another app
        }
    }

    private void ReadWorker()
    {
        while (!_disposed)
        {
            _readRequested.WaitOne();
            if (_disposed) return;

            Thread.Sleep(60);
            while (true)
            {
                TryReadClipboard();
                if (!_readRequested.WaitOne(0)) break;
            }
        }
    }

    private static bool IsExcludedClipboardData(IDataObject data)
    {
        const string excludeFormat = "ExcludeClipboardContentFromMonitorProcessing";
        const string includeFormat = "CanIncludeInClipboardHistory";
        if (data.GetDataPresent(excludeFormat)) return true;
        if (!data.GetDataPresent(includeFormat)) return false;

        object? value = data.GetData(includeFormat);
        return value switch
        {
            bool allowed => !allowed,
            int allowed => allowed == 0,
            uint allowed => allowed == 0,
            byte[] { Length: >= 4 } bytes => BitConverter.ToUInt32(bytes, 0) == 0,
            string text when bool.TryParse(text, out bool allowed) => !allowed,
            _ => true
        };
    }

    private bool IsOurRecentCopy(string text)
    {
        lock (_suppressionLock)
        {
            if (_suppressedText is null) return false;
            bool matches = string.Equals(_suppressedText, text, StringComparison.Ordinal);
            bool stillCurrent = DateTimeOffset.UtcNow <= _suppressionExpiresUtc;
            _suppressedText = null;
            return matches && stillCurrent;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _readRequested.Set();
        if (_readerThread.IsAlive && Thread.CurrentThread != _readerThread)
            _readerThread.Join(TimeSpan.FromMilliseconds(250));
        if (_hwnd != IntPtr.Zero && IsMonitoring)
        {
            RemoveClipboardFormatListener(_hwnd);
            _isMonitoring = false;
        }
        if (_hwnd != IntPtr.Zero)
        {
            _hwnd = IntPtr.Zero;
        }
        _hwndSource?.RemoveHook(WndProc);
        _hwndSource = null;
    }
}
