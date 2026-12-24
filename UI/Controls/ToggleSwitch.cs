using System.Drawing.Drawing2D;
using System.Drawing.Text;
namespace Ramnap.UI.Controls;
using static Ramnap.UI.Theme;

/// <summary>Switch 34x18 dengan transisi geser 60fps ease-out-quart dan lerp warna.</summary>
internal sealed class ToggleSwitch : Button
{
    private bool _checked;
    private float _t; // 0 off -> 1 on
    private float _hoverT;
    private bool _hover;
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 16 };
    public event EventHandler? CheckedChanged;
    public bool ReduceMotion { get; set; }

    private float _tFrom, _hFrom;
    private long _tStart, _hStart;

    public bool Value
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            if (ReduceMotion || !IsHandleCreated || !Visible) { _t = value ? 1f : 0f; Invalidate(); }
            else { _tFrom = _t; _tStart = Environment.TickCount64; _anim.Start(); }
        }
    }

    public ToggleSwitch()
    {
        Width = 34; Height = 18; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        TabStop = true; DoubleBuffered = true; BackColor = Surface;
        Cursor = Cursors.Hand;
        AccessibleName = "Sakelar";
        _anim.Tick += (_, _) =>
        {
            long now = Environment.TickCount64;
            double pt = Math.Clamp((now - _tStart) / 320.0, 0, 1);
            double et = pt < 0.5 ? 4 * pt * pt * pt : 1 - Math.Pow(-2 * pt + 2, 3) / 2;
            float target = _checked ? 1f : 0f;
            _t = _tFrom + (target - _tFrom) * (float)et;

            double ph = Math.Clamp((now - _hStart) / 200.0, 0, 1);
            double eh = ph < 0.5 ? 2 * ph * ph : 1 - Math.Pow(-2 * ph + 2, 2) / 2;
            float hTarget = _hover ? 1f : 0f;
            _hoverT = _hFrom + (hTarget - _hFrom) * (float)eh;

            Invalidate();
            if (pt >= 1.0 && ph >= 1.0) _anim.Stop();
        };
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        if (ReduceMotion) { _hoverT = 1f; Invalidate(); } else { _hFrom = _hoverT; _hStart = Environment.TickCount64; _anim.Start(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        if (ReduceMotion) { _hoverT = 0f; Invalidate(); } else { _hFrom = _hoverT; _hStart = Environment.TickCount64; _anim.Start(); }
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        _checked = !_checked;
        if (ReduceMotion) { _t = _checked ? 1f : 0f; Invalidate(); } else { _tFrom = _t; _tStart = Environment.TickCount64; _anim.Start(); }
        CheckedChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        Color parentBg = Parent != null && Parent.BackColor.A == 255 ? Parent.BackColor : BackColor;
        using (var bb = new SolidBrush(parentBg)) g.FillRectangle(bb, ClientRectangle);

        var rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
        Color track = Lerp(Elevated, Accent, _t);
        Color border = Lerp(Lerp(Border, Ink3, _hoverT * 0.5f), Accent, _t);
        using (var path = RoundedRectPath(rect, rect.Height / 2f))
        {
            using var b = new SolidBrush(track); g.FillPath(b, path);
            using var p = new Pen(border, 1f); g.DrawPath(p, path);
        }
        float d = Height - 6f;
        float travel = Width - 6f - d;
        float kx = 3f + travel * _t;
        var knob = new RectangleF(kx, 3f, d, d);
        Color knobColor = Lerp(Ink2, Color.FromArgb(18, 18, 20), _t);
        using (var b = new SolidBrush(knobColor))
            g.FillEllipse(b, knob);
        if (Focused)
        {
            using var p = new Pen(WithAlpha(Accent, 180), 1.5f);
            using var path = RoundedRectPath(new RectangleF(1f, 1f, Width - 3f, Height - 3f), (Height - 3f) / 2f);
            g.DrawPath(p, path);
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
