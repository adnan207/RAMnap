using System.Drawing.Drawing2D;
using System.Drawing.Text;
namespace Ramnap.UI.Controls;
using static Ramnap.UI.Theme;

/// <summary>Tombol 29px rounded dengan animasi hover/press 60fps halus.
/// Primary = aksen-soft (hover penuh aksen), Ghost = transparan, SegmentedActive = pill netral.</summary>
internal sealed class RamButton : Button
{
    public bool Primary;
    public bool Ghost;
    public bool SegmentedActive;
    public bool SegmentedItem;
    public Color? DotColor;
    public bool ReduceMotion { get; set; }
    private bool _hover, _down;
    private float _hoverT, _pressT;
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 16 };

    public RamButton()
    {
        Font = new Font(UiFamily, 9f, FontStyle.Regular);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Surface;
        FlatAppearance.MouseOverBackColor = Surface;
        FlatAppearance.MouseDownBackColor = Surface;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        Height = 30;
        _anim.Tick += (_, _) =>
        {
            float ht = _hover ? 1f : 0f;
            float pt = _down ? 1f : 0f;
            _hoverT += (ht - _hoverT) * 0.20f;
            _pressT += (pt - _pressT) * 0.28f;
            if (Math.Abs(ht - _hoverT) < 0.008f) _hoverT = ht;
            if (Math.Abs(pt - _pressT) < 0.008f) _pressT = pt;
            Invalidate();
            if (_hoverT == ht && _pressT == pt) _anim.Stop();
        };
    }

    protected override void OnPaintBackground(PaintEventArgs pevent) { }

    private void KickAnim()
    {
        if (ReduceMotion) { _hoverT = _hover ? 1f : 0f; _pressT = _down ? 1f : 0f; Invalidate(); }
        else _anim.Start();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; KickAnim(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _down = false; KickAnim(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _down = true; KickAnim(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _down = false; KickAnim(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        if (Width <= 6 || Height <= 6) return;
        Color parentBg = Parent != null && Parent.BackColor.A == 255 ? Parent.BackColor : BackColor;
        using (var bb = new SolidBrush(parentBg)) g.FillRectangle(bb, ClientRectangle);

        float inset = _pressT * 0.8f;
        var rect = new RectangleF(0.5f + inset, 0.5f + inset, Width - 2f - inset * 2f, Height - 2f - inset * 2f);

        Color fill, fore, border;
        if (!Enabled)
        {
            fill = Ghost || SegmentedItem ? Color.Transparent : (Light ? Elevated : Surface);
            fore = Ink3;
            border = Ghost || SegmentedItem ? Color.Transparent : WithAlpha(Border, 170);
        }
        else if (SegmentedActive)
        {
            fill = Light ? Surface : Hover;
            fore = Ink;
            border = Light ? WithAlpha(Border, 190) : Color.Transparent;
        }
        else if (SegmentedItem)
        {
            if (Primary)
            {
                fill = Lerp(AccentSoft, WithAlpha(Accent, 52), _hoverT);
                fore = Accent;
                border = AccentBorder;
            }
            else
            {
                fill = WithAlpha(Light ? Surface : Hover, (int)(_hoverT * 185));
                fore = Lerp(Ink2, Ink, _hoverT);
                border = Color.Transparent;
            }
        }
        else if (Primary)
        {
            fill = Lerp(AccentSoft, Accent, _hoverT);
            fore = Lerp(Accent, Color.FromArgb(18, 18, 20), _hoverT);
            border = Lerp(AccentBorder, Accent, _hoverT);
        }
        else if (Ghost)
        {
            fill = WithAlpha(Hover, (int)(_hoverT * 215));
            fore = Lerp(Ink2, Ink, _hoverT);
            border = Color.Transparent;
        }
        else
        {
            fill = Lerp(Surface, Hover, _hoverT);
            fore = Ink;
            border = Lerp(Border, Ink3, _hoverT * 0.65f);
        }

        float radius = (SegmentedActive || SegmentedItem) ? 7f : 9f;
        using var path = RoundedRectPath(rect, radius);
        if (fill.A > 0) { using var b = new SolidBrush(fill); g.FillPath(b, path); }
        if (border.A > 0) { using var p = new Pen(border, 1f); g.DrawPath(p, path); }
        if (Focused && ShowFocusCues)
        {
            using var p = new Pen(WithAlpha(Accent, 180), 1.5f);
            using var fp = RoundedRectPath(new RectangleF(1.5f, 1.5f, Width - 4f, Height - 4f), Math.Max(4f, radius - 1f));
            g.DrawPath(p, fp);
        }

        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        if (DotColor is Color dc)
        {
            var sz = g.MeasureString(Text, Font);
            float dotSize = 8f;
            float gap = 7f;
            float contentW = dotSize + gap + sz.Width;
            float startX = rect.X + (rect.Width - contentW) / 2f;
            using (var db = new SolidBrush(dc))
                g.FillEllipse(db, startX, rect.Y + (rect.Height - dotSize) / 2f, dotSize, dotSize);
            using var tb = new SolidBrush(fore);
            fmt.Alignment = StringAlignment.Near;
            g.DrawString(Text, Font, tb, new RectangleF(startX + dotSize + gap, rect.Y, Math.Max(4f, rect.Right - (startX + dotSize + gap)), rect.Height), fmt);
        }
        else
        {
            using var tb = new SolidBrush(fore);
            g.DrawString(Text, Font, tb, rect, fmt);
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
