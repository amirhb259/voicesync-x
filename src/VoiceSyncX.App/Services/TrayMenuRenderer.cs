using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace VoiceSyncX.App.Services;

/// <summary>Tray menu in the app's ink/mint look instead of the light system menu.</summary>
public sealed class TrayMenuRenderer : ToolStripRenderer
{
    private static readonly Color Surface = Color.FromArgb(0x15, 0x17, 0x1B);
    private static readonly Color Hover = Color.FromArgb(0x24, 0x27, 0x2D);
    private static readonly Color Border = Color.FromArgb(0x2D, 0x31, 0x37);
    private static readonly Color Text = Color.FromArgb(0xEC, 0xEE, 0xF0);
    private static readonly Color TextDim = Color.FromArgb(0x6B, 0x70, 0x79);
    private static readonly Color Accent = Color.FromArgb(0x5E, 0xC8, 0xA8);

    public static void Apply(ContextMenuStrip menu)
    {
        menu.Renderer = new TrayMenuRenderer();
        menu.BackColor = Surface;
        menu.ForeColor = Text;
        menu.Font = new Font("Segoe UI", 9.5f);
        menu.Padding = new Padding(4, 6, 4, 6);
        foreach (ToolStripItem item in menu.Items)
        {
            if (item is ToolStripMenuItem)
            {
                item.Padding = new Padding(10, 5, 22, 5);
                item.ForeColor = Text;
            }
        }
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var b = new SolidBrush(Surface);
        e.Graphics.FillRectangle(b, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var p = new Pen(Border);
        var r = e.AffectedBounds;
        e.Graphics.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) return;
        var r = new Rectangle(2, 0, e.Item.Width - 4, e.Item.Height);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Rounded(r, 5);
        using var b = new SolidBrush(Hover);
        e.Graphics.FillPath(b, path);
        // Small mint mark on the hovered item, like the app's navigation.
        using var a = new SolidBrush(Accent);
        e.Graphics.FillRectangle(a, r.X + 1, r.Y + r.Height / 2 - 6, 2, 12);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Text : TextDim;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using var p = new Pen(Border);
        int y = e.Item.Height / 2;
        e.Graphics.DrawLine(p, 8, y, e.Item.Width - 8, y);
    }

    private static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
