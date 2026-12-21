using System.Drawing.Drawing2D;

namespace Ramnap.UI;

/// <summary>Palet warna dan helper bentuk bersama seluruh UI.</summary>
internal static class Theme
{
    public static readonly Color Bg = Color.FromArgb(30, 30, 30);
    public static readonly Color PanelColor = Color.FromArgb(42, 42, 42);
    public static readonly Color HeroBg = Color.FromArgb(34, 52, 54);
    public static readonly Color CardBg = Color.FromArgb(48, 52, 54);
    public static readonly Color Ink = Color.FromArgb(238, 238, 238);
    public static readonly Color Muted = Color.FromArgb(178, 178, 178);
    public static readonly Color Accent = Color.FromArgb(232, 184, 75);
    public static readonly Color StAktif = Color.FromArgb(123, 196, 127);
    public static readonly Color StSleep = Color.FromArgb(127, 179, 213);

public static GraphicsPath RoundedRectPath(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        if (rect.Width < d || rect.Height < d) { path.AddRectangle(rect); return path; }
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

public static void SetRounded(Control c, int radius)
    {
        if (c.Width <= radius * 2 || c.Height <= radius * 2) return;
        using var path = RoundedRectPath(new Rectangle(0, 0, c.Width, c.Height), radius);
        c.Region = new Region(path);
    }
}
