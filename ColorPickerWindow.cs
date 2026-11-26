using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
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
    private Color _currentColor = Colors.White;

    public ColorPickerWindow(Action<Color?> onCompleted)
    {
        _onCompleted = onCompleted;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Cursor = Cursors.Cross;

        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;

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
        Content = _canvas;

        MouseMove += OnMouseMove;
        MouseLeftButtonDown += (_, _) => Finish(_currentColor);
        MouseRightButtonDown += (_, _) => Finish(null);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Finish(null);
        };
        Loaded += (_, _) =>
        {
            Activate();
            Focus();
            UpdateSample(Mouse.GetPosition(this));
        };
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        UpdateSample(e.GetPosition(this));
    }

    private void UpdateSample(Point dipPos)
    {
        if (GetCursorPos(out var pt))
        {
            IntPtr hdc = GetDC(IntPtr.Zero);
            if (hdc != IntPtr.Zero)
            {
                try
                {
                    uint pixel = GetPixel(hdc, pt.X, pt.Y);
                    byte r = (byte)(pixel & 0x000000FF);
                    byte g = (byte)((pixel & 0x0000FF00) >> 8);
                    byte b = (byte)((pixel & 0x00FF0000) >> 16);
                    _currentColor = Color.FromRgb(r, g, b);
                }
                finally
                {
                    ReleaseDC(IntPtr.Zero, hdc);
                }
            }
        }

        _swatch.Fill = new SolidColorBrush(_currentColor);
        _hexLabel.Text = $"#{_currentColor.R:X2}{_currentColor.G:X2}{_currentColor.B:X2}";

        double left = Math.Min(dipPos.X + 16, Width - 105);
        double top = Math.Min(dipPos.Y + 16, Height - 36);
        Canvas.SetLeft(_previewPill, left);
        Canvas.SetTop(_previewPill, top);
    }

    private void Finish(Color? picked)
    {
        Close();
        _onCompleted(picked);
    }
}
