using System.Drawing.Drawing2D;
using System.Drawing.Text;
namespace Ramnap.UI.Controls;
using static Ramnap.UI.Theme;

/// <summary>Stepper pipih prototype (− nilai +) untuk detik idle / ambang trim.</summary>
internal sealed class Stepper : Panel
{
    private readonly Label _val = new() { TextAlign = ContentAlignment.MiddleCenter };
    private int _value, _min, _max = 100, _step = 1;
    public event EventHandler? ValueChanged;
    public int Step { get => _step; set => _step = Math.Max(1, value); }
    public int Min { get => _min; set { _min = value; SetValue(_value, raise: false); } }
    public int Max { get => _max; set { _max = value; SetValue(_value, raise: false); } }
    public string Suffix = "";

    public int Value
    {
        get => _value;
        set => SetValue(value, raise: true);
    }

    private void SetValue(int v, bool raise)
    {
        int clamped = _max >= _min ? Math.Clamp(v, _min, _max) : v;
        bool changed = clamped != _value;
        _value = clamped;
        _val.Text = _value + Suffix;
        if (raise && changed) ValueChanged?.Invoke(this, EventArgs.Empty);
        Invalidate();
    }

    public Stepper()
    {
        Height = 26; Width = 88; DoubleBuffered = true; BackColor = Elevated;
        Font = Mono(11.5f);
        _val.Font = Mono(11.5f); _val.ForeColor = Ink; _val.BackColor = Elevated;
        var down = new StepButton(false) { Dock = DockStyle.Left, Width = 24 };
        var up = new StepButton(true) { Dock = DockStyle.Right, Width = 24 };
        down.Click += (_, _) => Value -= Step;
        up.Click += (_, _) => Value += Step;
        _val.Dock = DockStyle.Fill;
        Controls.Add(_val); Controls.Add(up); Controls.Add(down);
    }

    public void RefreshTheme()
    {
        BackColor = Elevated;
        _val.BackColor = Elevated;
        _val.ForeColor = Ink;
        foreach (Control c in Controls)
        {
            if (c is StepButton) { c.BackColor = Elevated; c.Invalidate(); }
        }
        Invalidate(true);
    }

    protected override void OnBackColorChanged(EventArgs e)
    {
        base.OnBackColorChanged(e);
        if (_val != null)
        {
            _val.BackColor = Elevated;
            _val.ForeColor = Ink;
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        SetRounded(this, 8);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color parentBg = Parent != null && Parent.BackColor.A == 255 ? Parent.BackColor : Surface;
        using (var bb = new SolidBrush(parentBg)) g.FillRectangle(bb, ClientRectangle);
        var rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
        using var path = RoundedRectPath(rect, 8f);
        using (var b = new SolidBrush(Elevated)) g.FillPath(b, path);
        using var p = new Pen(Border, 1f);
        g.DrawPath(p, path);
        if (_val.BackColor != Elevated) _val.BackColor = Elevated;
        if (_val.ForeColor != Ink) _val.ForeColor = Ink;
    }

    private sealed class StepButton : Button
    {
        private readonly bool _up; private bool _hover;
        private float _hoverT;
        private readonly System.Windows.Forms.Timer _anim = new() { Interval = 16 };
        public StepButton(bool up)
        {
            _up = up; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
            BackColor = Elevated; TabStop = false; DoubleBuffered = true; Cursor = Cursors.Hand;
            Font = Ui(11f);
            _anim.Tick += (_, _) =>
            {
                float t = _hover ? 1f : 0f;
                _hoverT += (t - _hoverT) * 0.28f;
                if (Math.Abs(t - _hoverT) < 0.01f) { _hoverT = t; _anim.Stop(); }
                Invalidate();
            };
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; _anim.Start(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _anim.Start(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            using (var bb = new SolidBrush(Elevated)) g.FillRectangle(bb, ClientRectangle);
            if (_hoverT > 0.01f)
            {
                using var p = RoundedRectPath(new RectangleF(2f, 2f, Width - 4f, Height - 4f), 6f);
                using var b = new SolidBrush(WithAlpha(Hover, (int)(_hoverT * 240)));
                g.FillPath(b, p);
            }
            using var f = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var b2 = new SolidBrush(_hover ? Ink : Ink2);
            g.DrawString(_up ? "+" : "−", Font, b2, ClientRectangle, f);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) _anim.Dispose();
            base.Dispose(disposing);
        }
    }
}
