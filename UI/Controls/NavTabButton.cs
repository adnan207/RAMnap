using System.Drawing.Drawing2D;
using System.Drawing.Text;
namespace Ramnap.UI.Controls;
using static Ramnap.UI.Theme;

/// <summary>Tab titlebar: teks dengan hover pill lembut dan transisi warna 60fps.</summary>
internal sealed class NavTabButton : Button
{
    private bool _isActiveTab;
    private bool _hover;
    private float _hoverT;
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 16 };
    public bool ReduceMotion { get; set; }

    public bool IsActiveTab
    {
        get => _isActiveTab;
        set { if (_isActiveTab != value) { _isActiveTab = value; Invalidate(); } }
    }

    public NavTabButton()
    {
        Font = new Font(UiFamily, 9.4f, FontStyle.Regular);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Surface;
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        TabStop = false;
        _anim.Tick += (_, _) =>
        {
            float target = _hover ? 1f : 0f;
            _hoverT += (target - _hoverT) * 0.24f;
            if (Math.Abs(target - _hoverT) < 0.008f) _hoverT = target;
            Invalidate();
            if (_hoverT == target) _anim.Stop();
        };
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        if (ReduceMotion) { _hoverT = 1f; Invalidate(); } else _anim.Start();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        if (ReduceMotion) { _hoverT = 0f; Invalidate(); } else _anim.Start();
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        using (var bb = new SolidBrush(BackColor.A > 0 ? BackColor : Surface)) g.FillRectangle(bb, ClientRectangle);

        if (!_isActiveTab && _hoverT > 0.01f)
        {
            var pill = new RectangleF(4f, 11f, Math.Max(4f, Width - 8f), Math.Max(8f, Height - 22f));
            using var p = RoundedRectPath(pill, 8f);
            using var hb = new SolidBrush(WithAlpha(Hover, (int)(_hoverT * 155)));
            g.FillPath(hb, p);
        }

        Color fore = _isActiveTab ? Ink : Lerp(Ink2, Ink, _hoverT);
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        using var b = new SolidBrush(fore);
        g.DrawString(Text, Font, b, ClientRectangle, fmt);
        if (Focused && ShowFocusCues)
        {
            using var p = new Pen(WithAlpha(Accent, 160), 1f);
            using var fp = RoundedRectPath(new RectangleF(4f, 10f, Width - 9f, Height - 20f), 8f);
            g.DrawPath(p, fp);
        }
    }

    private static Color Lerp(Color a, Color b, float t) =>
        Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));

    protected override void Dispose(bool disposing)
    {
        if (disposing) _anim.Dispose();
        base.Dispose(disposing);
    }
}
