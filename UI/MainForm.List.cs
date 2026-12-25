using Ramnap.Core;
using Ramnap.UI.Controls;

namespace Ramnap.UI;

using static Ramnap.UI.Theme;

internal sealed partial class MainForm
{
    private string L(string id, string en) => _lang == "en" ? en : id;

    private (string Kind, string Status, string Note, bool IsSleeping) Describe(GroupInfo g)
    {
        var rt = _engine.RuntimeFor(g.Key);
        bool idle = g.CpuPercent < 2.0 && g.IoBytesPerSec < 100_000;
        string activeTxt = g.IsForeground ? T("st_active") : T("lbl_active");

        if (rt.SuspendedPids.Count > 0)
            return ("sleep", T("st_sleep"), L("Dibekukan, otomatis bangun saat dibuka", "Frozen, wakes automatically when opened"), true);
        if (g.IsForeground)
            return ("active", activeTxt, L("Di depan, tidak disentuh", "In foreground, untouched"), false);
        if (g.HasVisibleWindow && !_engine.IsLocked(g.Key) && !RamEngine.IsServerGroup(g))
            return ("open", T("st_open"), L("Terlihat, ditidurkan setelah di-minimize", "Visible, sleeps after minimize"), false);
        if (_engine.IsLocked(g.Key))
            return (idle ? "idle" : "active", idle ? T("st_idle") + L(" (terkunci)", " (locked)") : activeTxt + L(" (terkunci)", " (locked)"),
                L("Dikunci olehmu", "Locked by you"), false);
        if (g.Key is "snippingtool" or "screenclippinghost")
            return (idle ? "idle" : "active", idle ? T("st_idle") : activeTxt, L("Utility screenshot Windows, selalu siap", "Windows screenshot utility, always ready"), false);
        if (g.Key is "spotify")
            return (idle ? "idle" : "active", idle ? T("st_idle") : activeTxt, L("Dilindungi, musik aman", "Protected, music keeps playing"), false);
        if (g.Key is "brave" or "chrome" or "msedge")
            return (idle ? "idle" : "active", idle ? T("st_idle") : activeTxt, L("Dilindungi, network hidup", "Protected, network stays live"), false);
        if (RamEngine.IsServerGroup(g))
            return (idle ? "idle" : "active", idle ? T("st_idle") : activeTxt, L("Server aktif, tidak dibekukan", "Active server, never frozen"), false);
        if (!idle)
            return ("active", activeTxt, $"CPU {F1(g.CpuPercent)}%, I/O {FormatIo(g.IoBytesPerSec)}", false);
        if (_settings.AutoDeepSleep && rt.IdleSince is { } since)
        {
            int remain = Math.Max(0, _settings.IdleSeconds - (int)(DateTime.Now - since).TotalSeconds);
            return ("idle", T("st_idle"), remain > 0
                ? L($"Otomatis deep-sleep dalam {remain} dtk", $"Auto deep-sleep in {remain}s")
                : L("Deep-sleep sebentar lagi\u2026", "Deep-sleeping imminently\u2026"), false);
        }
        return ("idle", T("st_idle"), L("Tidak ada aktivitas", "No activity"), false);
    }

    private static string FormatIo(double bytesPerSec) =>
        bytesPerSec >= 1024 * 1024 ? $"{F1(bytesPerSec / 1024 / 1024)} MB/s" : $"{F0(bytesPerSec / 1024)} KB/s";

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
                    var canvas = new Bitmap(38, 48);
                    using (var gr = Graphics.FromImage(canvas))
                    {
                        gr.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        gr.DrawImage(bmp, 0, 5, 38, 38);
                    }
                    _icons.Images.Add(canvas);
                    idx = _icons.Images.Count - 1;
                }
            }
        }
        catch (Exception ex)
        {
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
        using var bg = new SolidBrush(Canvas);
        e.Graphics.FillRectangle(bg, e.Bounds);
        var f = Ui(8.25f, FontStyle.Bold);
        bool right = e.ColumnIndex is 1 or 2;
        int padL = e.ColumnIndex == 0 ? 20 : 10;
        int padR = e.ColumnIndex == 4 ? 16 : 10;
        var rect = new Rectangle(e.Bounds.X + padL, e.Bounds.Y, Math.Max(0, e.Bounds.Width - padL - padR), e.Bounds.Height);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix
            | (right ? TextFormatFlags.Right : TextFormatFlags.Left);
        TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", f, rect, Ink3, flags);
        using var pen = new Pen(Divider);
        e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
    }

    private int _hoverRowIndex = -1;

    private void List_MouseMove(object? sender, MouseEventArgs e)
    {
        var hit = _list.HitTest(e.Location);
        int idx = hit.Item?.Index ?? -1;
        if (idx != _hoverRowIndex)
        {
            _hoverRowIndex = idx;
            _list.Invalidate();
        }
    }

    private void List_DrawItem(object? sender, DrawListViewItemEventArgs e)
    {
        if (e.Item == null) return;
        var item = e.Item;
        var gr = e.Graphics;
        gr.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(Canvas)) gr.FillRectangle(bg, e.Bounds);

        bool hovered = item.Index == _hoverRowIndex && !item.Selected;
        if (item.Selected)
        {
            var card = new RectangleF(e.Bounds.X + 8, e.Bounds.Y + 3, Math.Max(20, e.Bounds.Width - 16), Math.Max(12, e.Bounds.Height - 6));
            using (var cp = RoundedRectPath(card, 9f))
            {
                using var b = new SolidBrush(Elevated); gr.FillPath(b, cp);
                using var p = new Pen(WithAlpha(Border, 180), 1f); gr.DrawPath(p, cp);
            }
            var bar = new RectangleF(e.Bounds.X + 10, e.Bounds.Y + 11, 3.5f, Math.Max(8, e.Bounds.Height - 22));
            using (var bp = RoundedRectPath(bar, 2f))
            {
                using var b = new SolidBrush(Accent); gr.FillPath(b, bp);
            }
        }
        else if (hovered)
        {
            var card = new RectangleF(e.Bounds.X + 8, e.Bounds.Y + 3, Math.Max(20, e.Bounds.Width - 16), Math.Max(12, e.Bounds.Height - 6));
            using var cp = RoundedRectPath(card, 9f);
            using var b = new SolidBrush(WithAlpha(Hover, 115)); gr.FillPath(b, cp);
        }

        if (!item.Selected && !hovered)
        {
            using var sep = new Pen(WithAlpha(Divider, 180));
            gr.DrawLine(sep, e.Bounds.Left + 14, e.Bounds.Bottom - 1, e.Bounds.Right - 14, e.Bounds.Bottom - 1);
        }
    }

    private void List_DrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
    {
        if (e.Item == null || e.SubItem == null) return;
        var g = e.Item.Tag is string key ? _snapshot?.Groups.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) : null;
        DrawCell(e.Graphics, e.Bounds, e.SubItem.Text, e.ColumnIndex, g, e.Item);
    }

    private void DrawCell(Graphics graphics, Rectangle bounds, string text, int columnIndex, GroupInfo? g, ListViewItem? item = null)
    {
        switch (columnIndex)
        {
            case 0:
            {
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                bool isSelected = item?.Selected == true;
                var iconBox = new RectangleF(bounds.X + 22, bounds.Y + (bounds.Height - 28) / 2f, 28, 28);
                using (var p = RoundedRectPath(iconBox, 8f))
                {
                    using var b = new SolidBrush(isSelected ? Surface : Elevated); graphics.FillPath(b, p);
                    using var pen = new Pen(Divider); graphics.DrawPath(pen, p);
                }
                int imgIdx = item?.ImageIndex ?? -1;
                if (imgIdx >= 0 && imgIdx < _icons.Images.Count)
                {
                    var img = _icons.Images[imgIdx];
                    if (img != null)
                    {
                        int s = 20;
                        graphics.DrawImage(img,
                            new Rectangle((int)(iconBox.X + (28 - s) / 2f), (int)(iconBox.Y + (28 - s) / 2f), s, s),
                            new Rectangle(0, 5, 38, 38), GraphicsUnit.Pixel);
                    }
                }
                bool bold = g?.IsForeground == true;
                Font font = bold ? _boldFont : _list.Font;
                var rect = new Rectangle(bounds.X + 58, bounds.Y, Math.Max(0, bounds.Width - 64), bounds.Height);
                TextRenderer.DrawText(graphics, text, font, rect, Ink,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (g != null && _engine.IsLocked(g.Key))
                {
                    int nameW = TextRenderer.MeasureText(text, font).Width;
                    int lx = rect.X + Math.Min(nameW, rect.Width - 16) + 6;
                    int ly = bounds.Y + bounds.Height / 2 - 4;
                    if (lx + 12 < bounds.Right)
                    {
                        using var pen = new Pen(Accent, 1.4f);
                        graphics.DrawArc(pen, lx + 2, ly - 5, 8, 8, 180, 180);
                        graphics.DrawRectangle(pen, lx + 1, ly - 1, 10, 8);
                    }
                }
                return;
            }
            case 1:
            {
                double maxMb = _snapshot != null && _snapshot.Groups.Count > 0 ? Math.Max(100, _snapshot.Groups.Max(x => x.WorkingSetMb)) : 100;
                double ratio = g != null ? Math.Clamp(g.WorkingSetMb / maxMb, 0, 1) : 0;
                var valRect = new Rectangle(bounds.X + 6, bounds.Y + 6, bounds.Width - 16, 18);
                TextRenderer.DrawText(graphics, text, Mono(9.4f, FontStyle.Bold), valRect, Ink,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                var barRect = new RectangleF(bounds.Right - 72, bounds.Bottom - 10, 62, 3.5f);
                using (var p = RoundedRectPath(barRect, 2f))
                {
                    using var b = new SolidBrush(Divider); graphics.FillPath(b, p);
                    float fw = (float)Math.Round(barRect.Width * ratio);
                    if (fw > 1f)
                    {
                        var fillRect = new RectangleF(barRect.X, barRect.Y, Math.Max(4f, fw), 3.5f);
                        using var fb = new SolidBrush(g != null ? _colorByKey.GetValueOrDefault(g.Key, Accent) : Accent);
                        using var fp = RoundedRectPath(fillRect, 2f);
                        graphics.FillPath(fb, fp);
                    }
                }
                return;
            }
            case 2:
            {
                var rect = new Rectangle(bounds.X + 4, bounds.Y, bounds.Width - 14, bounds.Height);
                TextRenderer.DrawText(graphics, text, Mono(9.4f), rect, Ink2,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                return;
            }
            case 3:
            {
                if (g == null) return;
                var (kind, status, _, _) = Describe(g);
                DrawBadge(graphics, new Rectangle(bounds.X + 8, bounds.Y + (bounds.Height - 22) / 2, Math.Max(40, bounds.Width - 14), 22), kind, status, g, _colorByKey.GetValueOrDefault(g.Key, Accent));
                return;
            }
            default:
            {
                var rect = new Rectangle(bounds.X + 4, bounds.Y, Math.Max(0, bounds.Width - 20), bounds.Height);
                TextRenderer.DrawText(graphics, text, Ui(9f), rect, Ink2,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                return;
            }
        }
    }

    private void DrawBadge(Graphics g, Rectangle bounds, string kind, string text, GroupInfo? grp, Color groupColor)
    {
        Color fore = kind switch { "active" => StActive, "sleep" => StSleep, "idle" => StIdle, _ => StOpen };
        var font = Ui(8.25f, FontStyle.Bold);
        int textW = TextRenderer.MeasureText(text, font).Width;
        int iconW = kind == "idle" ? 20 : 16;
        int w = Math.Min(bounds.Width, textW + iconW + 16);
        var rect = new Rectangle(bounds.X, bounds.Y, w, bounds.Height);
        using (var path = RoundedRectPath(rect, rect.Height / 2))
        {
            using var b = new SolidBrush(WithAlpha(fore, 34));
            g.FillPath(b, path);
            using var p = new Pen(WithAlpha(fore, 90), 1f);
            g.DrawPath(p, path);
        }
        int cx = rect.X + 10, cy = rect.Y + rect.Height / 2;
        switch (kind)
        {
            case "active":
            {
                float pulse = _settings.ReduceMotion ? 0 : (float)((Math.Sin(Environment.TickCount64 / 333.0 * Math.PI * 2) + 1) / 2);
                using (var b = new SolidBrush(fore)) g.FillEllipse(b, cx - 3, cy - 3, 6, 6);
                using (var p = new Pen(WithAlpha(StActive, 65 + (int)(75 * pulse)), 1.2f + pulse))
                    g.DrawEllipse(p, cx - 5 - pulse, cy - 5 - pulse, 10 + 2 * pulse, 10 + 2 * pulse);
                break;
            }
            case "open":
            {
                using var p = new Pen(fore, 1.5f);
                g.DrawEllipse(p, cx - 3, cy - 3, 6, 6);
                break;
            }
            case "idle":
            {
                double ratio = 1;
                if (grp != null)
                {
                    var rt = _engine.RuntimeFor(grp.Key);
                    if (rt.IdleSince is { } since && _settings.AutoDeepSleep)
                    {
                        int remain = Math.Max(0, _settings.IdleSeconds - (int)(DateTime.Now - since).TotalSeconds);
                        ratio = Math.Clamp(remain / (double)Math.Max(1, _settings.IdleSeconds), 0, 1);
                        text = $"{remain}s";
                        textW = TextRenderer.MeasureText(text, font).Width;
                    }
                }
                using (var p = new Pen(WithAlpha(StIdle, 70), 1.6f))
                    g.DrawEllipse(p, cx - 5, cy - 5, 10, 10);
                using (var p = new Pen(StIdle, 1.6f))
                    g.DrawArc(p, cx - 5, cy - 5, 10, 10, -90, (int)(360 * ratio));
                break;
            }
            default: // sleep - bulan sabit
            {
                using var region = new Region(new Rectangle(cx - 4, cy - 5, 9, 10));
                var cut = new Region(new Rectangle(cx - 1, cy - 7, 8, 9));
                region.Exclude(cut);
                using (var b = new SolidBrush(fore)) g.FillRegion(b, region);
                cut.Dispose(); region.Dispose();
                break;
            }
        }
        var textRect = new Rectangle(rect.X + iconW + 2, rect.Y, Math.Max(10, rect.Width - iconW - 10), rect.Height);
        TextRenderer.DrawText(g, text, font, textRect, fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void RefreshList()
    {
        if (_snapshot == null) return;
        _list.BeginUpdate();
        try
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _snapshot.Groups.Count; i++)
            {
                var g = _snapshot.Groups[i];
                seen.Add(g.Key);
                var (_, status, note, _) = Describe(g);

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
                item.SubItems[0].Text = g.DisplayName;
                item.SubItems[1].Text = $"{N0((int)g.WorkingSetMb)} MB";
                item.SubItems[2].Text = g.Count.ToString();
                item.SubItems[3].Text = status;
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
                _emptyItem = new ListViewItem(L("(belum ada app terdeteksi)", "(no apps detected)")) { Tag = null };
                while (_emptyItem.SubItems.Count < 5) _emptyItem.SubItems.Add("");
                _emptyItem.SubItems[4].Text = L("Tunggu sebentar, atau klik segarkan untuk memperbarui.", "Wait a moment, or click refresh to update.");
                _list.Items.Add(_emptyItem);
            }
            else if (_snapshot.Groups.Count > 0 && _emptyItem != null)
            {
                _list.Items.Remove(_emptyItem);
                _emptyItem = null;
            }

            if (_selectedKey == null && _snapshot.Groups.Count > 0)
                _selectedKey = _snapshot.Groups[0].Key;
            if (_selectedKey != null && _list.SelectedItems.Count == 0)
            {
                foreach (ListViewItem it in _list.Items)
                    if (it.Tag is string k && k.Equals(_selectedKey, StringComparison.OrdinalIgnoreCase)) { it.Selected = true; break; }
            }
        }
        finally { _list.EndUpdate(); }
        _list.Invalidate();
        UpdateListEdge();
    }

    private void RenderInspector()
    {
        var g = SelectedGroup();
        if (g == null || _inspectorFlow == null) return;
        var (kind, status, _, sleeping) = Describe(g);
        Color gc = _colorByKey.GetValueOrDefault(g.Key, Accent);

        try
        {
            int idx = IconIndexFor(g);
            var img = idx >= 0 && idx < _icons.Images.Count ? _icons.Images[idx] : null;
            _inspIco.Image = img;
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[Inspector] ikon: {ex.Message}"); }

        _inspName.Text = g.DisplayName;
        _inspMb.Text = $"{N0((int)g.WorkingSetMb)} MB";
        var rt = _engine.RuntimeFor(g.Key);
        string badgeText = status;
        if (kind == "idle" && rt.IdleSince is { } since && _settings.AutoDeepSleep)
        {
            int remain = Math.Max(0, _settings.IdleSeconds - (int)(DateTime.Now - since).TotalSeconds);
            badgeText = $"{remain}s";
        }
        Color fore = kind switch { "active" => StActive, "sleep" => StSleep, "idle" => StIdle, _ => StOpen };
        _inspBadge.Text = badgeText;
        _inspBadge.Width = TextRenderer.MeasureText(badgeText, _inspBadge.Font).Width + 32;
        _inspBadge.BackColor = Surface;
        _inspBadge.ForeColor = fore;
        _inspBadge.Region = null;
        _inspBadge.Location = new Point(0, 24);
        _inspBadge.Invalidate();

        _spark.Data.Clear();
        if (_histByKey.TryGetValue(g.Key, out var q)) foreach (double v in q) _spark.Data.Enqueue(v);
        _spark.LineColor = gc;
        _spark.Invalidate();

        if (_specValLabels.TryGetValue("sp_proc", out var vProc)) vProc.Text = g.Count.ToString();
        if (_specValLabels.TryGetValue("sp_cpu", out var vCpu)) vCpu.Text = $"{F1(g.CpuPercent)}%";
        if (_specValLabels.TryGetValue("sp_threads", out var vTh)) vTh.Text = g.ThreadCountTotal > 0 ? g.ThreadCountTotal.ToString() : "—";
        if (_specValLabels.TryGetValue("sp_handles", out var vHa)) vHa.Text = g.HandleCountTotal > 0 ? N0(g.HandleCountTotal) : "—";
        if (_specValLabels.TryGetValue("sp_saved", out var vSa)) vSa.Text = $"{N0((int)_savedByKey.GetValueOrDefault(g.Key))} MB";
        if (_specValLabels.TryGetValue("sp_idle", out var vId))
            vId.Text = sleeping ? T("st_sleep")
                : kind == "idle" && rt.IdleSince is { } s2 ? $"{Math.Max(0, _settings.IdleSeconds - (int)(DateTime.Now - s2).TotalSeconds)}s"
                : "—";

        _btnChildren.Text = $"{T("sp_children").ToUpperInvariant()}  {(_childrenOpen ? "▾" : "▸")}";
        _childList.Visible = _childrenOpen;
        RenderChildren(g, gc);
        _inspectorFlow.Invalidate();
    }

    private void RenderChildren(GroupInfo g, Color gc)
    {
        foreach (Control c in _childList.Controls) c.Dispose();
        _childList.Controls.Clear();
        var procs = g.Processes.OrderByDescending(p => p.WorkingSet).Take(10).ToList();
        double maxMb = Math.Max(10, procs.Select(p => p.WorkingSet / 1024.0 / 1024.0).DefaultIfEmpty(10).Max());
        _childList.AutoScrollMinSize = new Size(0, procs.Count * 23);
        _childList.HorizontalScroll.Maximum = 0;
        _childList.HorizontalScroll.Visible = false;
        int w = Math.Max(140, _childList.ClientSize.Width - 2);
        int rowIdx = 0;
        foreach (var p in procs)
        {
            double mb = p.WorkingSet / 1024.0 / 1024.0;
            var row = new Panel { Width = w, Height = 18, Location = new Point(0, rowIdx * 23), BackColor = Surface };
            rowIdx++;
            var name = new Label
            {
                Text = $"{p.Name}", Font = Mono(8.25f), ForeColor = Ink2, AutoSize = false,
                Location = new Point(0, 1), Width = Math.Max(50, w - 126), Height = 16,
            };
            float ratio = (float)Math.Clamp(mb / maxMb, 0, 1);
            var bar = new Panel { BackColor = Surface, Tag = "keep", Location = new Point(w - 118, 7), Width = 48, Height = 5 };
            bar.Paint += (_, pe) =>
            {
                pe.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var tp = RoundedRectPath(new RectangleF(0, 0, bar.Width, 4), 2f);
                using (var tb = new SolidBrush(Divider)) pe.Graphics.FillPath(tb, tp);
                float fw = Math.Max(4f, bar.Width * ratio);
                using var fp = RoundedRectPath(new RectangleF(0, 0, fw, 4), 2f);
                using (var fb = new SolidBrush(gc)) pe.Graphics.FillPath(fb, fp);
            };
            var mbLbl = new Label
            {
                Text = $"{N0((int)mb)} MB", Font = Mono(8.25f), ForeColor = Ink, AutoSize = false, TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(w - 64, 1), Width = 62, Height = 16
            };
            row.Controls.Add(name); row.Controls.Add(bar); row.Controls.Add(mbLbl);
            _childList.Controls.Add(row);
        }
    }
}
