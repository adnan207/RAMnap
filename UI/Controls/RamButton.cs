using System.Drawing.Drawing2D;
using System.Drawing.Text;
namespace Ramnap.UI.Controls;

using static Ramnap.UI.Theme;

internal sealed class RamButton : Button
    {
        public bool Primary;
        private bool _hover, _down;

        public RamButton()
        {
            Font = new Font("Segoe UI", 9.5f);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = PanelColor;
            FlatAppearance.MouseOverBackColor = PanelColor;
            FlatAppearance.MouseDownBackColor = PanelColor;
            DoubleBuffered = true;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _down = false; Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            var rect = new Rectangle(1, 1, Width - 2, Height - 2);
            if (rect.Width <= 4 || rect.Height <= 4) return;

            using (var bgBrush = new SolidBrush(BackColor)) g.FillRectangle(bgBrush, ClientRectangle);

            Color fill, fore;
            if (!Enabled) { fill = Color.FromArgb(44, 44, 44); fore = Color.FromArgb(192, 192, 192); }
            else if (Primary) { fill = _down ? Color.FromArgb(205, 155, 55) : _hover ? Color.FromArgb(243, 200, 95) : Accent; fore = Color.FromArgb(30, 24, 8); }
            else { fill = _down ? Color.FromArgb(38, 38, 38) : _hover ? Color.FromArgb(68, 68, 68) : Color.FromArgb(52, 52, 52); fore = Ink; }

            using var path = RoundedRectPath(rect, 8);
            using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
            if (!Primary)
            {
                using var pen = new Pen(Color.FromArgb(95, 95, 95));
                g.DrawPath(pen, path);
            }
            if (Focused)
            {
                using var pen = new Pen(Ink, 2f);
                g.DrawPath(pen, path);
            }
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var textBrush = new SolidBrush(fore);
            g.DrawString(Text, Font, textBrush, rect, fmt);
        }
    }
