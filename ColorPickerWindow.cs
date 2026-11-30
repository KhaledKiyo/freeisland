using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace FreeIsland;

public sealed class ColorPickerWindow : Window
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDc);

    [DllImport("gdi32.dll")]
    private static extern uint GetPixel(IntPtr hdc, int nXPos, int nYPos);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint lpPoint);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    private static readonly IntPtr HwndTopmost = new(-1);
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoActivate = 0x0010;
    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    private readonly Canvas _canvas = new();
    private readonly Border _previewPill;
    private readonly Ellipse _swatch;
    private readonly TextBlock _hexLabel;
    private readonly Action<Color?> _onCompleted;
    private readonly DispatcherTimer _cursorTimer;
    private Color _currentColor = Colors.White;
    private bool _isCompleting;

    public ColorPickerWindow(Action<Color?> onCompleted)
    {
        _onCompleted = onCompleted;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Cursor = Cursors.Cross;

        Width = 132;
        Height = 42;

        _swatch = new Ellipse
        {
            Width = 12,
            Height = 12,
            Stroke = new SolidColorBrush(Color.FromRgb(0x44, 0x44, 0x44)),
            StrokeThickness = 1,
            Margin = new Thickness(0, 0, 6, 0)
        };

        _hexLabel = new TextBlock
        {
            Text = "#FFFFFF",
            Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF5)),
            FontSize = 11,
            FontWeight = FontWeights.Medium,
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            VerticalAlignment = VerticalAlignment.Center
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_swatch);
        row.Children.Add(_hexLabel);

        _previewPill = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x36, 0x36, 0x36)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 4, 9, 4),
            Child = row,
            IsHitTestVisible = false
        };

        _canvas.Children.Add(_previewPill);
        Canvas.SetLeft(_previewPill, 0);
        Canvas.SetTop(_previewPill, 0);
        Content = _canvas;

        MouseMove += (_, _) => UpdateFromCursor();
        MouseLeftButtonDown += (_, _) => Finish(_currentColor);
        MouseRightButtonDown += (_, _) => Finish(null);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Finish(null);
        };
        _cursorTimer = new DispatcherTimer(DispatcherPriority.Input)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _cursorTimer.Tick += (_, _) => UpdateFromCursor();
        Loaded += (_, _) =>
        {
            Activate();
            Focus();
            Mouse.Capture(this, CaptureMode.Element);
            UpdateFromCursor();
            _cursorTimer.Start();
        };
        Closed += (_, _) =>
        {
            _cursorTimer.Stop();
            if (Mouse.Captured == this) Mouse.Capture(null);
        };
    }

    private void UpdateFromCursor()
    {
        if (!GetCursorPos(out var pt)) return;
        UpdateSample(pt);
        PositionNearCursor(pt);
    }

    private void UpdateSample(NativePoint cursorPosition)
    {
        IntPtr hdc = GetDC(IntPtr.Zero);
        if (hdc != IntPtr.Zero)
        {
            try
            {
                uint pixel = GetPixel(hdc, cursorPosition.X, cursorPosition.Y);
                if (pixel != 0xFFFFFFFF)
                {
                    byte r = (byte)(pixel & 0x000000FF);
                    byte g = (byte)((pixel & 0x0000FF00) >> 8);
                    byte b = (byte)((pixel & 0x00FF0000) >> 16);
                    _currentColor = Color.FromRgb(r, g, b);
                }
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, hdc);
            }
        }

        _swatch.Fill = new SolidColorBrush(_currentColor);
        _hexLabel.Text = $"#{_currentColor.R:X2}{_currentColor.G:X2}{_currentColor.B:X2}";

    }

    private void PositionNearCursor(NativePoint cursor)
    {
        IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        int left = cursor.X + 20;
        int top = cursor.Y + 20;
        int screenLeft = GetSystemMetrics(SmXVirtualScreen);
        int screenTop = GetSystemMetrics(SmYVirtualScreen);
        int screenRight = screenLeft + GetSystemMetrics(SmCxVirtualScreen);
        int screenBottom = screenTop + GetSystemMetrics(SmCyVirtualScreen);
        int popupWidth = Math.Max(120, (int)Math.Ceiling(ActualWidth * VisualTreeHelper.GetDpi(this).DpiScaleX));
        int popupHeight = Math.Max(36, (int)Math.Ceiling(ActualHeight * VisualTreeHelper.GetDpi(this).DpiScaleY));

        if (left + popupWidth > screenRight) left = cursor.X - popupWidth - 16;
        if (top + popupHeight > screenBottom) top = cursor.Y - popupHeight - 16;
        left = Math.Max(screenLeft, left);
        top = Math.Max(screenTop, top);

        SetWindowPos(hwnd, HwndTopmost, left, top, 0, 0, SwpNoSize | SwpNoActivate);
    }

    private void Finish(Color? picked)
    {
        if (_isCompleting) return;
        _isCompleting = true;
        Close();
        _onCompleted(picked);
    }
}
