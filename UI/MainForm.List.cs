using Ramnap.Core;
using Ramnap.UI.Controls;

namespace Ramnap.UI;

using static Ramnap.UI.Theme;

internal sealed partial class MainForm
{
    private (string Status, string Note, bool IsSleeping) Describe(GroupInfo g)
    {
        var rt = _engine.RuntimeFor(g.Key);
        bool idle = g.CpuPercent < 2.0 && g.IoBytesPerSec < 100_000;

        if (rt.SuspendedPids.Count > 0)
            return ("\u263E Deep-sleep", "Dibekukan, otomatis bangun saat dibuka", true);
        if (g.IsForeground)
            return ("\u25C9 Sedang dipakai", "Di depan, tidak disentuh", false);
        if (g.HasVisibleWindow && !_engine.IsLocked(g.Key) && !RamEngine.IsServerGroup(g))
            return ("\u25CB Terbuka", "Terlihat, ditidurkan setelah di-minimize", false);
        if (_engine.IsLocked(g.Key))
            return (idle ? "\u25CB Diam (terkunci)" : "\u25CF Aktif (terkunci)", "Dikunci olehmu", false);
        if (g.Key is "snippingtool" or "screenclippinghost")
            return (idle ? "\u25CB Diam" : "\u25CF Aktif", "Utility screenshot Windows, selalu siap", false);
        if (g.Key is "spotify")
            return (idle ? "\u25CB Diam" : "\u25CF Aktif", "Dilindungi, musik aman", false);
        if (g.Key is "brave" or "chrome" or "msedge")
            return (idle ? "\u25CB Diam" : "\u25CF Aktif", "Dilindungi, network hidup", false);
        if (RamEngine.IsServerGroup(g))
            return (idle ? "\u25CB Diam" : "\u25CF Aktif", "Server aktif, tidak dibekukan", false);
        if (!idle)
            return ("\u25CF Aktif", $"CPU {g.CpuPercent:F1}%, I/O {FormatIo(g.IoBytesPerSec)}", false);
        if (_settings.AutoDeepSleep && rt.IdleSince is { } since)
        {
            int remain = Math.Max(0, _settings.IdleSeconds - (int)(DateTime.Now - since).TotalSeconds);
            return ("\u25CB Diam", remain > 0 ? $"Otomatis deep-sleep dalam {remain} dtk" : "Deep-sleep sebentar lagi\u2026", false);
        }
        return ("\u25CB Diam", "Tidak ada aktivitas", false);
    }

    private static string FormatIo(double bytesPerSec) =>
        bytesPerSec >= 1024 * 1024 ? $"{bytesPerSec / 1024 / 1024:F1} MB/dtk" : $"{bytesPerSec / 1024:F0} KB/dtk";

    private int IconIndexFor(GroupInfo g)
    {
        if (_iconByKey.TryGetValue(g.Key, out int idx)) return idx;
        idx = 0;
        string path = g.RootExePath;
        try
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                using var icon = Icon.ExtractAssociatedIcon(path);
                if (icon != null)
                {
                    using var bmp = icon.ToBitmap();
                    using var thumb = bmp.GetThumbnailImage(20, 20, null, IntPtr.Zero);
                    _icons.Images.Add(new Bitmap(thumb));
                    idx = _icons.Images.Count - 1;
                }
            }
        }
        catch (Exception ex)
        {
            // Ikon gagal diekstrak (file hilang/akses ditolak): tampilkan ikon kosong untuk grup ini.
            System.Diagnostics.Debug.WriteLine($"[MainForm] IconIndexFor({g.Key}) gagal untuk '{path}': {ex.Message}");
        }
        _iconByKey[g.Key] = idx;
        return idx;
    }

    private void UpdateListEdge()
    {
        if (_list.IsDisposed || _list.ClientSize.Width <= 0) { _listEdge.Visible = false; return; }
        int sbW = SystemInformation.VerticalScrollBarWidth + 6;
        _listEdge.Visible = sbW > 4;
        if (!_listEdge.Visible) return;
        var origin = _list.Parent == null ? new Point(0, 0) : _list.Parent.PointToClient(this.PointToScreen(Point.Empty));
        _listEdge.Bounds = new Rectangle(
            origin.X + _list.Location.X + _list.ClientSize.Width - 4,
            origin.Y + _list.Location.Y,
            sbW,
            _list.Height);
        _listEdge.BringToFront();
    }

    private void List_DrawColumnHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
    {
        using var bg = new SolidBrush(Color.FromArgb(43, 43, 43));
        e.Graphics.FillRectangle(bg, e.Bounds);
        using var f = new Font(_list.Font, FontStyle.Bold);
        int pad = e.ColumnIndex == 0 ? 36 : 10;
        var rect = new Rectangle(e.Bounds.X + pad, e.Bounds.Y, e.Bounds.Width - pad, e.Bounds.Height);
        TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", f, rect, Color.FromArgb(210, 210, 210),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        using var pen = new Pen(Color.FromArgb(26, 26, 26));
        e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
    }

    private void List_DrawItem(object? sender, DrawListViewItemEventArgs e)
    {
        if (e.Item == null) return;
        var item = e.Item;
        var g = _snapshot != null && item.Index < _snapshot.Groups.Count ? _snapshot.Groups[item.Index] : null;
        using var bg = new SolidBrush(item.Selected ? Color.FromArgb(51, 46, 31) : Color.FromArgb(36, 36, 36));
        e.Graphics.FillRectangle(bg, e.Bounds);

        if (item.ImageIndex >= 0 && item.ImageIndex < _icons.Images.Count)
        {
            var img = _icons.Images[item.ImageIndex];
            if (img != null)
                e.Graphics.DrawImage(img, e.Bounds.X + 8, e.Bounds.Y + (e.Bounds.Height - 20) / 2, 20, 20);
        }

        int totalWidth = 0;
        foreach (ColumnHeader col in _list.Columns) totalWidth += col.Width;
        if (totalWidth > 0)
        {
            double scale = e.Bounds.Width / (double)totalWidth;
            int x = e.Bounds.X;
            for (int i = 0; i < item.SubItems.Count && i < _list.Columns.Count; i++)
            {
                int w = (int)Math.Round(_list.Columns[i].Width * scale);
                if (i == item.SubItems.Count - 1) w = e.Bounds.Right - x;
                if (w > 0)
                    DrawCell(e.Graphics, new Rectangle(x, e.Bounds.Y, w, e.Bounds.Height), item.SubItems[i].Text, i, g);
                x += w;
            }
        }

        if (item.Selected)
        {
            using var pen = new Pen(Accent, 1.5f);
            var r = new Rectangle(e.Bounds.X + 1, e.Bounds.Y + 1, e.Bounds.Width - 2, e.Bounds.Height - 2);
            e.Graphics.DrawRectangle(pen, r);
        }
        using var sep = new Pen(Color.FromArgb(46, 46, 46));
        e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
    }

    private void List_DrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
    {
        if (e.Item == null || e.SubItem == null) return;
        var g = _snapshot != null && e.Item.Index < _snapshot.Groups.Count ? _snapshot.Groups[e.Item.Index] : null;
        DrawCell(e.Graphics, e.Bounds, e.SubItem.Text, e.ColumnIndex, g);
    }

    private void DrawCell(Graphics graphics, Rectangle bounds, string text, int columnIndex, GroupInfo? g)
    {
        if (columnIndex == 3)
        {
            Color fill, border, fore;
            if (text.Contains("Deep-sleep")) { fill = Color.FromArgb(38, 64, 84); border = Color.FromArgb(62, 106, 138); fore = Color.FromArgb(156, 200, 232); }
            else if (text.Contains("Aktif") || text.Contains("Sedang")) { fill = Color.FromArgb(30, 56, 38); border = Color.FromArgb(62, 106, 69); fore = Color.FromArgb(143, 212, 148); }
            else if (text.Contains("Terbuka")) { fill = Color.FromArgb(52, 52, 52); border = Color.FromArgb(110, 110, 110); fore = Ink; }
            else { fill = Color.FromArgb(66, 52, 20); border = Color.FromArgb(122, 97, 37); fore = Accent; }

            var f = _boldFont;
            var measured = TextRenderer.MeasureText(text, f);
            int w = Math.Min(measured.Width + 24, Math.Max(60, bounds.Width - 12));
            int h = 20;
            int x = bounds.X + 8;
            int y = bounds.Y + (bounds.Height - h) / 2;
            using var path = RoundedRectPath(new Rectangle(x, y, w, h), 9);
            using (var brush = new SolidBrush(fill)) graphics.FillPath(brush, path);
            using (var pen = new Pen(border)) graphics.DrawPath(pen, path);
            TextRenderer.DrawText(graphics, text, f, new Rectangle(x, y, w, h), fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            return;
        }

        bool bold = columnIndex == 0 && g?.IsForeground == true;
        Font font = bold ? _boldFont : _list.Font;
        int pad = columnIndex == 0 ? 36 : 10;
        int rightInset = columnIndex == 4 ? 14 : 0;
        var rect = new Rectangle(bounds.X + pad, bounds.Y, Math.Max(0, bounds.Width - pad - rightInset), bounds.Height);
        TextRenderer.DrawText(graphics, text, font, rect, Ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private void RefreshList()
    {
        if (_snapshot == null) return;
        _list.BeginUpdate();
        try
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int aktif = 0, sleep = 0, diam = 0;
            for (int i = 0; i < _snapshot.Groups.Count; i++)
            {
                var g = _snapshot.Groups[i];
                seen.Add(g.Key);
                var (status, note, sleeping) = Describe(g);
                if (sleeping) sleep++;
                else if (status.Contains("Diam")) diam++;
                else aktif++;

                if (!_itemsByKey.TryGetValue(g.Key, out var item))
                {
                    item = new ListViewItem(g.DisplayName) { Tag = g.Key };
                    while (item.SubItems.Count < 5) item.SubItems.Add("");
                    item.UseItemStyleForSubItems = false;
                    _itemsByKey[g.Key] = item;
                    _list.Items.Insert(i, item);
                }
                else
                {
                    int cur = _list.Items.IndexOf(item);
                    if (cur != i)
                    {
                        _list.Items.Remove(item);
                        _list.Items.Insert(i, item);
                    }
                }

                item.ImageIndex = IconIndexFor(g);
                item.Font = g.IsForeground ? _boldFont : _list.Font;
                item.SubItems[0].Text = g.DisplayName;
                item.SubItems[1].Text = $"{g.WorkingSetMb:F0} MB";
                item.SubItems[2].Text = g.Count.ToString();
                item.SubItems[3].Text = status;
                item.SubItems[3].ForeColor = sleeping ? StSleep
                    : status.Contains("Aktif") || status.Contains("Sedang") ? StAktif : Accent;
                item.SubItems[4].Text = note;
            }

            foreach (var key in _itemsByKey.Keys.ToList())
            {
                if (seen.Contains(key)) continue;
                _list.Items.Remove(_itemsByKey[key]);
                _itemsByKey.Remove(key);
            }

            if (_snapshot.Groups.Count == 0 && _emptyItem == null)
            {
                _emptyItem = new ListViewItem("(belum ada app terdeteksi)") { Tag = null };
                while (_emptyItem.SubItems.Count < 5) _emptyItem.SubItems.Add("");
                _emptyItem.SubItems[4].Text = "Tunggu sebentar, atau klik tombol putar di kartu RAM untuk memperbarui.";
                _list.Items.Add(_emptyItem);
            }
            else if (_snapshot.Groups.Count > 0 && _emptyItem != null)
            {
                _list.Items.Remove(_emptyItem);
                _emptyItem = null;
            }

            _heroPanel.CountAktif = aktif;
            _heroPanel.CountSleep = sleep;
            _heroPanel.CountDiam = diam;
        }
        finally { _list.EndUpdate(); }
        _list.Invalidate();
        UpdateListEdge();
    }
}
