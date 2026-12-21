using System.Drawing.Drawing2D;
using System.Drawing.Text;
namespace Ramnap.UI.Controls;

internal sealed class ListEmptyPainter : NativeWindow
    {
        public ListView? List;

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x000F || List == null || List.Items.Count == 0 || List.IsDisposed) return;
            int y = List.GetItemRect(List.Items.Count - 1).Bottom + 1;
            if (y >= List.ClientSize.Height) return;
            using var g = List.CreateGraphics();
            using var brush = new SolidBrush(List.BackColor);
            g.FillRectangle(brush, 0, y, List.ClientSize.Width, List.ClientSize.Height - y);
        }
    }
