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
            Color parentBg = Parent != null && Parent.BackColor.A == 255 ? Parent.BackColor : Surface;
            using (var bg = new SolidBrush(parentBg)) g.FillRectangle(bg, ClientRectangle);

            if (Focused && ShowFocusCues)
            {
                using var path = RoundedRectPath(new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f), 6f);
                using var pen = new Pen(WithAlpha(Accent, 160), 1f);
                g.DrawPath(pen, path);
            }

            int box = 16;
            var boxRect = new RectangleF(1f, (Height - box) / 2f, box, box);
            bool on = CheckState == CheckState.Checked;
            Color fill = on ? AccentSoft : _hover ? Hover : Elevated;
            Color border = on ? Accent : _hover ? Ink3 : Border;
            using (var path = RoundedRectPath(boxRect, 5f))
            {
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                using var pen = new Pen(border, 1f);
                g.DrawPath(pen, path);
            }
            if (on)
            {
                using var pen = new Pen(Accent, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawLine(pen, boxRect.X + 3.8f, boxRect.Y + 8.3f, boxRect.X + 6.7f, boxRect.Y + 11.4f);
                g.DrawLine(pen, boxRect.X + 6.7f, boxRect.Y + 11.4f, boxRect.X + 12.2f, boxRect.Y + 4.8f);
            }
            else if (CheckState == CheckState.Indeterminate)
            {
                using var pen = new Pen(Ink, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(pen, boxRect.X + 4f, boxRect.Y + 8f, boxRect.X + 12f, boxRect.Y + 8f);
            }

            using var fmt = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
            using var textBrush = new SolidBrush(Enabled ? Ink : Ink3);
            g.DrawString(Text, Font, textBrush, new RectangleF(24f, 0f, Math.Max(0f, Width - 24f), Height), fmt);
        }
    }
