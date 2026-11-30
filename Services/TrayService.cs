using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FreeIsland.Services;

public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public TrayService(Action onToggleVisibility, Action onResetPosition, Action onSettings, Action onExit)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Show / Hide Island", null, (_, _) => onToggleVisibility());
        menu.Items.Add("Center at Top", null, (_, _) => onResetPosition());
        menu.Items.Add("Settings", null, (_, _) => onSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit FreeIsland", null, (_, _) => onExit());

        _notifyIcon = new NotifyIcon
        {
            Text = "FreeIsland",
            Icon = CreatePillIcon(),
            ContextMenuStrip = menu,
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => onToggleVisibility();
    }

    private static Icon CreatePillIcon()
    {
        using var bmp = new Bitmap(16, 16);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        using var brush = new SolidBrush(Color.FromArgb(32, 32, 32));
        g.FillRectangle(brush, 1, 4, 14, 8);
        using var accent = new SolidBrush(Color.FromArgb(245, 245, 245));
        g.FillEllipse(accent, 3, 6, 4, 4);
        IntPtr handle = bmp.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }
}
