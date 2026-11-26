using System.Drawing;
using System.Windows.Forms;

namespace FreeIsland.Services;

public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;

    public TrayService(Action onToggleVisibility, Action onResetPosition, Action onExit)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Show / Hide Island", null, (_, _) => onToggleVisibility());
        menu.Items.Add("Center at Top", null, (_, _) => onResetPosition());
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
        return Icon.FromHandle(bmp.GetHicon());
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }
}
