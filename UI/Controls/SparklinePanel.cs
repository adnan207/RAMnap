using System.Drawing.Drawing2D;
using System.Drawing.Text;
namespace Ramnap.UI.Controls;
using static Ramnap.UI.Theme;

/// <summary>Sparkline inspector prototype: garis mulus Catmull-Rom→Bezier,
/// isian 9% warna grup, tanpa beacon.</summary>
internal sealed class SparklinePanel : Panel
{
    public readonly Queue<double> Data = new();
    public Color LineColor = Color.FromArgb(230, 169, 76);

    public SparklinePanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
        BackColor = Surface;
        Height = 56;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        using (var bg = new SolidBrush(Surface)) g.FillRectangle(bg, ClientRectangle);
        var rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
        if (rect.Width < 16 || rect.Height < 12) return;
        using var cardPath = RoundedRectPath(rect, 10f);
        using (var b = new SolidBrush(Elevated)) g.FillPath(b, cardPath);
        var data = Data.ToArray();
        if (data.Length >= 2)
        {
            var st = g.Save();
            g.SetClip(cardPath);
            double min = data.Min(), max = data.Max();
            double lo = Math.Max(0, min * 0.94), hi = Math.Max(lo + 20, max * 1.03);
            float Y(double v) => Height - 6 - (float)((v - lo) / (hi - lo)) * (Height - 14);
            using (var pen = new Pen(Divider))
            {
                foreach (float f in new[] { 0.33f, 0.66f })
                    g.DrawLine(pen, 0, Height * f, Width, Height * f);
            }
            float dx = (float)Width / (data.Length - 1);
            using var path = new GraphicsPath();
            for (int i = 0; i < data.Length; i++)
            {
                float x = i * dx, y = Y(data[i]);
                if (i == 0) path.StartFigure();
                else
                {
                    float px = (i - 1) * dx, py = Y(data[i - 1]), mx = (px + x) / 2;
                    path.AddBezier(px, py, mx, py, mx, y, x, y);
                }
            }
            using (var pen = new Pen(LineColor, 1.6f)) g.DrawPath(pen, path);
            using var fill = (GraphicsPath)path.Clone();
            fill.AddLine((data.Length - 1) * dx, Y(data[^1]), (data.Length - 1) * dx, Height);
            fill.AddLine((data.Length - 1) * dx, Height, 0, Height);
            fill.CloseFigure();
            using (var b = new SolidBrush(WithAlpha(LineColor, 26))) g.FillPath(b, fill);
            g.Restore(st);
        }
        using (var pen = new Pen(Border, 1f)) g.DrawPath(pen, cardPath);
    }
}
