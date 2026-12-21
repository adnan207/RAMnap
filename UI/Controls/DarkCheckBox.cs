using System.Drawing.Drawing2D;
using System.Drawing.Text;
namespace Ramnap.UI.Controls;

using static Ramnap.UI.Theme;

internal sealed class DarkCheckBox : CheckBox
    {
        private bool _hover;

        public DarkCheckBox()
        {
            Font = new Font("Segoe UI", 9.5f);
            BackColor = PanelColor;
            DoubleBuffered = true;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.SetClip(ClientRectangle);
            using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);

            if (Focused)
            {
                using var path = RoundedRectPath(new Rectangle(0, 0, Width - 1, Height - 1), 4);
                using var pen = new Pen(Color.FromArgb(150, 150, 150));
                g.DrawPath(pen, path);
            }

            int box = 16;
            var boxRect = new Rectangle(1, (Height - box) / 2, box, box);
            bool on = CheckState == CheckState.Checked;
            Color fill = on ? Color.FromArgb(52, 44, 24) : _hover ? Color.FromArgb(51, 51, 51) : Color.FromArgb(38, 38, 38);
            Color border = on ? Accent : _hover ? Ink : Color.FromArgb(122, 122, 122);
            using (var path = RoundedRectPath(boxRect, 4))
            {
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                using var pen = new Pen(border);
                g.DrawPath(pen, path);
            }
            if (on)
            {
                using var pen = new Pen(Accent, 2f);
                g.DrawLine(pen, boxRect.X + 3.5f, boxRect.Y + 8.5f, boxRect.X + 6.5f, boxRect.Y + 11.5f);
                g.DrawLine(pen, boxRect.X + 6.5f, boxRect.Y + 11.5f, boxRect.X + 12.5f, boxRect.Y + 4.5f);
            }
            else if (CheckState == CheckState.Indeterminate)
            {
                using var pen = new Pen(Ink, 2f);
                g.DrawLine(pen, boxRect.X + 3.5f, boxRect.Y + 8f, boxRect.X + 12.5f, boxRect.Y + 8f);
            }

            using var fmt = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
            using var textBrush = new SolidBrush(Enabled ? ForeColor : Color.FromArgb(165, 165, 165));
            g.DrawString(Text, Font, textBrush, new RectangleF(21, 0, Math.Max(0, Width - 21), Height), fmt);
        }
    }
