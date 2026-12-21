using System.Drawing.Drawing2D;
using System.Drawing.Text;
namespace Ramnap.UI.Controls;

using static Ramnap.UI.Theme;

internal sealed class NavTabButton : Button
    {
        private bool _isActiveTab;
        private bool _hover, _down;

        public bool IsActiveTab
        {
            get => _isActiveTab;
            set { if (_isActiveTab != value) { _isActiveTab = value; Invalidate(); } }
        }

        public NavTabButton()
        {
            Font = new Font("Segoe UI", 9f);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Color.FromArgb(26, 26, 26);
            DoubleBuffered = true;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; _down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _down = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            var rect = new Rectangle(2, 2, Width - 4, Height - 4);
            if (rect.Width <= 4 || rect.Height <= 4) return;

            using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);
            bool raised = _hover || _down || Focused;
            if (raised)
            {
                Color fill = _down ? Color.FromArgb(38, 38, 44) : Color.FromArgb(48, 48, 54);
                using var path = RoundedRectPath(rect, 6);
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                if (Focused)
                {
                    using var pen = new Pen(Color.FromArgb(150, 150, 150));
                    g.DrawPath(pen, path);
                }
            }

            Color fore = _isActiveTab ? Accent : raised ? Ink : ForeColor;
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var textBrush = new SolidBrush(fore);
            g.SetClip(rect);
            g.DrawString(Text, Font, textBrush, rect, fmt);
            g.ResetClip();
        }
    }
