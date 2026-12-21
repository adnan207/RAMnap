using System.Drawing.Drawing2D;
using System.Drawing.Text;
namespace Ramnap.UI.Controls;

using static Ramnap.UI.Theme;

internal sealed class DarkNumericUpDown : Panel
    {
        private static readonly Color FieldBg = Color.FromArgb(36, 36, 36);
        private readonly TextBox _text = new();
        private readonly SpinnerButton _up = new(true);
        private readonly SpinnerButton _down = new(false);
        private decimal _value, _min, _max = 100;

        public event EventHandler? ValueChanged;

        public decimal Minimum { get => _min; set { _min = value; _value = Clamp(_value); SyncText(); } }
        public decimal Maximum { get => _max; set { _max = value; _value = Clamp(_value); SyncText(); } }
        public decimal Value
        {
            get => _value;
            set { _value = Clamp(value); SyncText(); ValueChanged?.Invoke(this, EventArgs.Empty); }
        }

        public DarkNumericUpDown()
        {
            Height = 28;
            Font = new Font("Segoe UI", 9.5f);
            BackColor = FieldBg;
            _text.BorderStyle = BorderStyle.None;
            _text.BackColor = FieldBg;
            _text.ForeColor = Ink;
            _text.Font = Font;
            _text.TabStop = true;
            _text.Leave += (_, _) => CommitText();
            _text.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter) { CommitText(); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Up) { Value += 1; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Down) { Value -= 1; e.SuppressKeyPress = true; }
            };
            _up.Click += (_, _) => Value += 1;
            _down.Click += (_, _) => Value -= 1;
            Controls.Add(_text);
            Controls.Add(_up);
            Controls.Add(_down);
            Resize += (_, _) => LayoutParts();
            LayoutParts();
        }

        private decimal Clamp(decimal v) => Math.Min(_max, Math.Max(_min, v));

        private void SyncText()
        {
            string s = _value.ToString("0");
            if (_text.Text != s) _text.Text = s;
        }

        private void CommitText()
        {
            if (decimal.TryParse(_text.Text, out decimal v)) Value = v;
            else SyncText();
        }

        private void LayoutParts()
        {
            _text.SetBounds(5, 3, Math.Max(10, Width - 28), Math.Max(10, Height - 6));
            int bw = 17, bh = Math.Max(8, (Height - 4) / 2);
            _up.SetBounds(Width - 2 - bw, 2, bw, bh);
            _down.SetBounds(Width - 2 - bw, 2 + bh, bw, Height - 4 - bh);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using var path = RoundedRectPath(rect, 4);
            using (var brush = new SolidBrush(FieldBg)) g.FillPath(brush, path);
            using var pen = new Pen(Color.FromArgb(90, 90, 90));
            g.DrawPath(pen, path);
        }

    internal sealed class SpinnerButton : Button
        {
            private readonly bool _upGlyph;
            private bool _hover, _downP;

            public SpinnerButton(bool up)
            {
                _upGlyph = up;
                Font = new Font("Segoe UI", 6.5f);
                FlatStyle = FlatStyle.Flat;
                FlatAppearance.BorderSize = 0;
                TabStop = false;
                DoubleBuffered = true;
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _downP = false; Invalidate(); }
            protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _downP = true; Invalidate(); }
            protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _downP = false; Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                Color fill = _downP ? Color.FromArgb(70, 70, 70) : _hover ? Color.FromArgb(64, 64, 64) : Color.FromArgb(52, 52, 52);
                using (var brush = new SolidBrush(fill)) g.FillRectangle(brush, ClientRectangle);
                using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                using var brush2 = new SolidBrush(Ink);
                g.DrawString(_upGlyph ? "\u25B2" : "\u25BC", Font, brush2, ClientRectangle, fmt);
            }
        }
    }
