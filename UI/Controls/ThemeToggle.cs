using System.Drawing.Drawing2D;
using System.Drawing.Text;
namespace Ramnap.UI.Controls;
using static Ramnap.UI.Theme;

/// <summary>Kapsul tema 56x28 prototype: bintang di gelap, thumb bulan→matahari
/// dengan 8 sinar di terang. Animasi geser 420ms ease-out dialihkan timer.</summary>
internal sealed class ThemeToggle : Button
{
    private float _t; // 0 dark -> 1 light
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 16 };
    private long _start; private float _from;

    public bool IsLight { get; set; }
    public bool ReduceMotion { get; set; }
    public event EventHandler? Toggled;

    public ThemeToggle()
    {
        Width = 56; Height = 28; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        BackColor = Surface; DoubleBuffered = true; TabStop = true;
        AccessibleName = "Ganti tema Gelap / Terang";
        _anim.Tick += (_, _) =>
        {
            double p = Math.Clamp((Environment.TickCount64 - _start) / 280.0, 0, 1);
            // Smooth cubic ease-in-out
            double e = p < 0.5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2;
            _t = _from + ((IsLight ? 1f : 0f) - _from) * (float)e;
            if (p >= 1) _anim.Stop();
            Invalidate();
        };
    }

    public void SnapToState(bool light) { IsLight = light; _t = light ? 1f : 0f; Invalidate(); }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        IsLight = !IsLight;
        if (ReduceMotion) _t = IsLight ? 1f : 0f;
        else { _from = _t; _start = Environment.TickCount64; _anim.Start(); }
        Invalidate();
        Toggled?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bb = new SolidBrush(Parent != null && Parent.BackColor.A == 255 ? Parent.BackColor : Surface)) g.FillRectangle(bb, ClientRectangle);
        var rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
        Color bg = Lerp(Color.FromArgb(28, 31, 38), Color.FromArgb(239, 227, 206), _t);
        Color bd = Lerp(Border, Color.FromArgb(223, 207, 175), _t);
        using (var path = RoundedRectPath(rect, rect.Height / 2f))
        {
            using var b = new SolidBrush(bg); g.FillPath(b, path);
            using var p = new Pen(bd, 1f); g.DrawPath(p, path);
        }
        if (_t < 1f)
        {
            using var b = new SolidBrush(WithAlpha(Color.FromArgb(236, 236, 239), (int)((1 - _t) * 255)));
            g.FillEllipse(b, Width - 15, 5 - _t * 3, 2, 2);
            g.FillEllipse(b, Width - 10, 13 - _t * 3, 1.5f, 1.5f);
            g.FillEllipse(b, Width - 17, 20 - _t * 3, 2, 2);
        }
        float tx = 2.5f + _t * 28f;
        var thumb = new RectangleF(tx, 2.5f, 22f, 22f);
        using (var path = RoundedRectPath(thumb, 11f))
        {
            using var b = new SolidBrush(Lerp(Color.FromArgb(39, 42, 51), Color.White, _t));
            g.FillPath(b, path);
            using var p = new Pen(Lerp(WithAlpha(Color.White, 24), WithAlpha(Accent, 64), _t), 1f);
            g.DrawPath(p, path);
        }
        DrawSunMoon(g, new PointF(tx + 11f, 13.5f), _t);
        if (Focused && ShowFocusCues)
        {
            using var p = new Pen(WithAlpha(Accent, 180), 1.5f);
            using var path = RoundedRectPath(new RectangleF(1f, 1f, Width - 3f, Height - 3f), (Height - 3f) / 2f);
            g.DrawPath(p, path);
        }
    }

    private static Color Lerp(Color a, Color b, float t) =>
        Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    private void DrawSunMoon(Graphics g, PointF c, float t)
    {
        Color sunColor = Color.FromArgb(217, 138, 22); // warm golden sun in light mode
        Color glyphColor = Lerp(Accent, sunColor, t);

        // Sinar matahari ramping dan proporsional (tidak menyentuh tepi thumb 22px)
        if (t > 0.08f)
        {
            float rayT = Math.Clamp((t - 0.08f) / 0.92f, 0f, 1f);
            float rot = (1 - rayT) * -35f;
            float rInner = 5.4f;
            float rOuter = 7.4f;
            using var pen = new Pen(WithAlpha(sunColor, (int)(rayT * 255)), 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            for (int i = 0; i < 8; i++)
            {
                double a = (i * 45 + rot) * Math.PI / 180.0;
                var p1 = new PointF(c.X + (float)Math.Cos(a) * rInner, c.Y + (float)Math.Sin(a) * rInner);
                var p2 = new PointF(c.X + (float)Math.Cos(a) * rOuter, c.Y + (float)Math.Sin(a) * rOuter);
                g.DrawLine(pen, p1, p2);
            }
        }

        // Core: bulan sabit di gelap -> lingkaran matahari hangat kecil di terang
        float r = 5.4f - t * 1.8f; // 5.4 -> 3.6
        using var path = new GraphicsPath();
        path.AddEllipse(c.X - r, c.Y - r, r * 2, r * 2);
        if (t < 0.95f)
        {
            float off = t * 10f;
            var cut = new GraphicsPath();
            cut.AddEllipse(c.X - r + 4.2f + off, c.Y - r - 4.2f - off, r * 1.55f, r * 1.55f);
            using var region = new Region(path);
            region.Exclude(new Region(cut));
            using var b = new SolidBrush(glyphColor);
            g.FillRegion(b, region);
            cut.Dispose();
        }
        else
        {
            using var b = new SolidBrush(sunColor);
            g.FillEllipse(b, c.X - r, c.Y - r, r * 2, r * 2);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _anim.Dispose();
        base.Dispose(disposing);
    }
}
