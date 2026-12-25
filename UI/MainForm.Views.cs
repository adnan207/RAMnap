using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Ramnap.Core;
using Ramnap.UI.Controls;

namespace Ramnap.UI;

using static Ramnap.UI.Theme;

internal sealed partial class MainForm
{
    private RamButton MakePill(string textKey, string filterKey, Dictionary<string, NavTabButton> store, Action onClick)
    {
        var b = new NavTabButton { Text = T(textKey), Height = 26, AutoSize = false, Tag = "pill:" + filterKey };
        b.Font = Ui(8.6f);
        b.Click += (_, _) => onClick();
        store[filterKey] = b;
        return WrapPill(b);
    }

    // Pill segmented: tombol teks dibungkus panel elevated; aktif digambar MainForm lewat Primary di RamButton.
    private RamButton WrapPill(NavTabButton inner)
    {
        var b = new RamButton { Text = inner.Text, Height = 24, AutoSize = true, Padding = new Padding(9, 0, 9, 0), Margin = new Padding(0) };
        b.Click += (_, _) => inner.PerformClick();
        return b;
    }

    private Panel BuildPillBar(Dictionary<string, RamButton> pills)
    {
        var back = new Panel { BackColor = Elevated, Tag = "elevated", Height = 32, Padding = new Padding(3) };
        back.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color parentBg = back.Parent != null && back.Parent.BackColor.A == 255 ? back.Parent.BackColor : Surface;
            using (var bg = new SolidBrush(parentBg)) e.Graphics.FillRectangle(bg, back.ClientRectangle);
            using var p = RoundedRectPath(new RectangleF(0.5f, 0.5f, back.Width - 2f, back.Height - 2f), 10f);
            using (var fb = new SolidBrush(Elevated)) e.Graphics.FillPath(fb, p);
            using var pen = new Pen(Border, 1f); e.Graphics.DrawPath(pen, p);
        };
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, BackColor = Elevated, Tag = "elevated", Padding = new Padding(0), Margin = new Padding(0) };
        foreach (var b in pills.Values)
        {
            b.SegmentedItem = true;
            b.Height = 26;
            b.Margin = new Padding(0, 0, 2, 0);
            flow.Controls.Add(b);
        }
        back.Controls.Add(flow);
        int total = 6;
        foreach (var b in pills.Values) { b.PerformLayout(); total += b.PreferredSize.Width + b.Margin.Horizontal; }
        back.Width = total;
        back.Height = 32;
        return back;
    }

    private void StyleListView(ListView lv)
    {
        lv.View = View.Details;
        lv.FullRowSelect = true;
        lv.HideSelection = false;
        lv.BorderStyle = BorderStyle.None;
        lv.Font = Ui(9.5f);
        lv.BackColor = Canvas;
        lv.ForeColor = Ink;
        lv.Dock = DockStyle.Fill;
        typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.SetValue(lv, true);
    }

    private void DrawHeaderGeneric(Graphics g, Rectangle bounds, string? text, bool right, int padL)
    {
        using var bg = new SolidBrush(Surface);
        g.FillRectangle(bg, bounds);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix
            | (right ? TextFormatFlags.Right : TextFormatFlags.Left);
        TextRenderer.DrawText(g, text ?? "", Ui(8.25f, FontStyle.Bold),
            new Rectangle(bounds.X + padL, bounds.Y, Math.Max(0, bounds.Width - padL - 10), bounds.Height), Ink3, flags);
        using var pen = new Pen(Border);
        g.DrawLine(pen, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
    }

    // ================= Tab Proses =================

    private readonly Dictionary<string, RamButton> _procPillBtns = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, RamButton> _histPillBtns = new(StringComparer.OrdinalIgnoreCase);

    private void BuildProcView()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Canvas, Tag = "canvas", Margin = new Padding(0), Padding = new Padding(0) };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 53));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _viewProc.Controls.Add(root);

        var toolbar = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Tag = "surface", Padding = new Padding(20, 12, 20, 0) };
        toolbar.Paint += (_, e) => { using var p = new Pen(Border); e.Graphics.DrawLine(p, 0, toolbar.Height - 1, toolbar.Width, toolbar.Height - 1); };
        foreach (var (filter, key) in new[] { ("all", "flt_all"), ("active", "lbl_active"), ("open", "flt_open"), ("idle", "lbl_idle"), ("sleep", "lbl_sleep"), ("system", "lbl_system") })
        {
            var b = new RamButton { Text = T(key), Height = 24, AutoSize = true, Padding = new Padding(9, 0, 9, 0), Margin = new Padding(0), Tag = "pillbtn:proc:" + filter, Primary = filter == "all" };
            string f = filter;
            b.Click += (_, _) => SetProcFilter(f);
            _procPillBtns[f] = b;
        }
        var pillBar = BuildPillBar(_procPillBtns);
        pillBar.Location = new Point(20, 10);
        toolbar.Controls.Add(pillBar);

        _searchProc.BorderStyle = BorderStyle.None;
        _searchProc.BackColor = Elevated; _searchProc.ForeColor = Ink;
        _searchProc.Font = Ui(9f); _searchProc.Dock = DockStyle.Fill;
        _searchProc.TextChanged += (_, _) => RefreshProcList();
        var searchBox = new Panel
        {
            Width = 240, Height = 30, BackColor = Surface, Tag = "surface",
            Padding = new Padding(10, 6, 10, 4), Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        searchBox.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var p = RoundedRectPath(new RectangleF(0.5f, 0.5f, searchBox.Width - 2f, searchBox.Height - 2f), 9f);
            using (var fb = new SolidBrush(Elevated)) e.Graphics.FillPath(fb, p);
            using var pen = new Pen(Border, 1f); e.Graphics.DrawPath(pen, p);
        };
        searchBox.Controls.Add(_searchProc);
        searchBox.Resize += (_, _) => searchBox.Invalidate();
        toolbar.Controls.Add(searchBox);
        toolbar.Resize += (_, _) => searchBox.Location = new Point(Math.Max(20, toolbar.Width - searchBox.Width - 20), 11);
        searchBox.Location = new Point(Math.Max(20, toolbar.Width - searchBox.Width - 20), 11);
        root.Controls.Add(toolbar, 0, 0);

        StyleListView(_listProc);
        _listProc.OwnerDraw = true;
        _listProc.DrawColumnHeader += (_, e) => DrawHeaderGeneric(e.Graphics, e.Bounds, e.Header?.Text, e.ColumnIndex == 3, e.ColumnIndex == 0 ? 20 : 10);
        _listProc.DrawItem += Proc_DrawItem;
        _listProc.DrawSubItem += Proc_DrawSubItem;
        _listProc.MouseMove += (_, e) =>
        {
            var hit = _listProc.HitTest(e.Location);
            int idx = hit.Item?.Index ?? -1;
            if (idx != _procHoverIndex) { _procHoverIndex = idx; _listProc.Invalidate(); }
        };
        _listProc.MouseLeave += (_, _) => { if (_procHoverIndex >= 0) { _procHoverIndex = -1; _listProc.Invalidate(); } };
        _listProc.Columns.Add(T("pcol_proc"), 230);
        _listProc.Columns.Add("PID", 82);
        _listProc.Columns.Add(T("pcol_group"), 140);
        _listProc.Columns.Add(T("col_ram"), 110);
        _listProc.Columns.Add(T("col_status"), 140);
        _listProc.Columns.Add(T("pcol_act"), 120);
        _listProc.Resize += (_, _) =>
        {
            int rest = _listProc.DisplayRectangle.Width - (82 + 140 + 110 + 140 + 120);
            _listProc.Columns[0].Width = Math.Max(120, rest);
        };
        _listProc.MouseClick += (_, e) =>
        {
            var hit = _listProc.HitTest(e.Location);
            if (hit.Item == null) return;
            int idx = hit.Item.Index;
            if (_procActionRects.TryGetValue(idx, out var r) && r.Contains(e.Location) && _procActionKeys.TryGetValue(idx, out string? key))
            {
                Safe(() =>
                {
                    var g = _snapshot?.Groups.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
                    if (g == null) return;
                    var (_, _, _, sleeping) = Describe(g);
                    if (sleeping) _engine.ResumeGroup(g); else _engine.SuspendGroup(g, manual: true);
                    Tick();
                    RefreshProcList();
                });
            }
        };
        root.Controls.Add(_listProc, 0, 1);
    }

    private void SetProcFilter(string f)
    {
        _procFilter = f;
        foreach (var (k, b) in _procPillBtns) { b.Primary = k == f; b.Invalidate(); }
        RefreshProcList();
    }

    private sealed record ProcRow(string Name, int Pid, string Group, double Mb, string Kind, string Status, string? GroupKey);

    private void RefreshProcList()
    {
        if (_snapshot == null || _listProc.IsDisposed) return;
        // Terjemahkan ulang label kolom
        _listProc.Columns[0].Text = T("pcol_proc");
        _listProc.Columns[2].Text = T("pcol_group");
        _listProc.Columns[3].Text = T("col_ram");
        _listProc.Columns[4].Text = T("col_status");
        _listProc.Columns[5].Text = T("pcol_act");
        foreach (var (k, b) in _procPillBtns)
        {
            b.Text = k switch
            {
                "all" => T("flt_all"), "active" => T("lbl_active"), "open" => T("flt_open"),
                "idle" => T("lbl_idle"), "sleep" => T("lbl_sleep"), _ => T("lbl_system"),
            };
            b.Primary = k == _procFilter;
        }

        var rows = new List<ProcRow>();
        foreach (var g in _snapshot.Groups)
        {
            var (kind, status, _, _) = Describe(g);
            foreach (var p in g.Processes)
                rows.Add(new ProcRow(p.Name, p.Pid, g.DisplayName, p.WorkingSet / 1024.0 / 1024.0, kind, status, g.Key));
        }
        var systemNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "explorer", "dwm", "svchost", "searchhost", "msmpeng", "ctfmon", "runtimebroker", "audiodg", "csrss", "winlogon", "services", "lsass", "textinputhost", "shellexperiencehost", "fontdrvhost", "sihost" };
        var sysRows = _snapshot.ByPid.Values
            .Where(p => systemNames.Contains(p.Name))
            .Select(p => new ProcRow(p.Name, p.Pid, "Windows", p.WorkingSet / 1024.0 / 1024.0, "open", T("lbl_system"), null))
            .ToList();

        IEnumerable<ProcRow> filtered = _procFilter switch
        {
            "system" => sysRows,
            "all" => rows.Concat(sysRows),
            _ => rows.Where(r => r.Kind == _procFilter),
        };
        string q = _searchProc.Text.Trim().ToLowerInvariant();
        if (q.Length > 0)
            filtered = filtered.Where(r => r.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                || r.Group.Contains(q, StringComparison.OrdinalIgnoreCase) || r.Pid.ToString().Contains(q));
        var list = filtered.OrderByDescending(r => r.Mb).ToList();

        _listProc.BeginUpdate();
        try
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < list.Count; i++)
            {
                var r = list[i];
                string key = $"{r.Pid}:{r.Name}";
                seen.Add(key);
                if (!_procItems.TryGetValue(key, out var item))
                {
                    item = new ListViewItem(r.Name) { Tag = r };
                    while (item.SubItems.Count < 6) item.SubItems.Add("");
                    _procItems[key] = item;
                    _listProc.Items.Insert(i, item);
                }
                else
                {
                    item.Tag = r;
                    int cur = _listProc.Items.IndexOf(item);
                    if (cur != i) { _listProc.Items.Remove(item); _listProc.Items.Insert(i, item); }
                }
                item.SubItems[0].Text = r.Name;
                item.SubItems[1].Text = r.Pid.ToString();
                item.SubItems[2].Text = r.Group;
                item.SubItems[3].Text = $"{N0((int)r.Mb)} MB";
                item.SubItems[4].Text = r.Status;
                item.SubItems[5].Text = "";
            }
            foreach (var key in _procItems.Keys.ToList())
            {
                if (seen.Contains(key)) continue;
                _listProc.Items.Remove(_procItems[key]);
                _procItems.Remove(key);
            }
            if (list.Count == 0 && _procItems.Count == 0)
            {
                // baris kosong informatif
                if (_listProc.Items.Count == 0)
                {
                    var empty = new ListViewItem(T("proc_empty")) { Tag = null };
                    while (empty.SubItems.Count < 6) empty.SubItems.Add("");
                    _listProc.Items.Add(empty);
                }
            }
            else if (list.Count > 0 && _listProc.Items.Count > 0 && _listProc.Items[0].Tag == null)
            {
                _listProc.Items.Clear();
            }
        }
        finally { _listProc.EndUpdate(); }
        _procActionRects.Clear(); _procActionKeys.Clear();
        _listProc.Invalidate();
    }

    private int _procHoverIndex = -1;

    private void Proc_DrawItem(object? sender, DrawListViewItemEventArgs e)
    {
        var item = e.Item;
        if (item == null) return;
        bool selected = item.Selected;
        bool hovered = item.Index == _procHoverIndex && !selected;
        Color rowBg = selected ? Elevated : hovered ? WithAlpha(Hover, Light ? 160 : 120) : Canvas;
        using var bg = new SolidBrush(Canvas);
        e.Graphics.FillRectangle(bg, e.Bounds);
        if (selected || hovered)
        {
            using var hb = new SolidBrush(rowBg);
            e.Graphics.FillRectangle(hb, e.Bounds);
        }
        using var sep = new Pen(Divider);
        e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        if (item.Tag is not ProcRow r)
        {
            TextRenderer.DrawText(e.Graphics, item.Text, Ui(9f), new Rectangle(e.Bounds.X + 20, e.Bounds.Y, 300, e.Bounds.Height), Ink3,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            return;
        }

        // Gambar SELURUH kolom langsung di DrawItem supaya hover/repaint parsial ListView
        // tidak pernah menghapus kolom PID, Group, In RAM, Status, atau Actions.
        int x = e.Bounds.X;
        for (int col = 0; col < _listProc.Columns.Count; col++)
        {
            int w = _listProc.Columns[col].Width;
            var cell = new Rectangle(x, e.Bounds.Y, w, e.Bounds.Height);
            DrawProcCell(e.Graphics, cell, col, r, item.Index);
            x += w;
        }
    }

    private void Proc_DrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
    {
        // Semua kolom sudah digambar di Proc_DrawItem agar tidak ada flicker/subitem hilang.
    }

    private void DrawProcCell(Graphics g, Rectangle cell, int colIndex, ProcRow r, int itemIndex)
    {
        switch (colIndex)
        {
            case 0:
                TextRenderer.DrawText(g, r.Name, Mono(9f), new Rectangle(cell.X + 20, cell.Y, Math.Max(10, cell.Width - 28), cell.Height), Ink,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                break;
            case 1:
                TextRenderer.DrawText(g, r.Pid.ToString(), Mono(9f), new Rectangle(cell.X + 6, cell.Y, cell.Width - 12, cell.Height), Ink3,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                break;
            case 2:
                TextRenderer.DrawText(g, r.Group, Ui(9f), new Rectangle(cell.X + 6, cell.Y, cell.Width - 12, cell.Height), Ink2,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                break;
            case 3:
                TextRenderer.DrawText(g, $"{N0((int)r.Mb)} MB", Mono(9.4f, FontStyle.Bold), new Rectangle(cell.X + 6, cell.Y, cell.Width - 16, cell.Height), Ink,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPrefix);
                break;
            case 4:
            {
                var grp = r.GroupKey != null ? _snapshot?.Groups.FirstOrDefault(gg => gg.Key.Equals(r.GroupKey, StringComparison.OrdinalIgnoreCase)) : null;
                DrawBadge(g, new Rectangle(cell.X + 8, cell.Y + (cell.Height - 22) / 2, Math.Max(40, cell.Width - 14), 22), r.Kind, r.Status, grp, grp != null ? _colorByKey.GetValueOrDefault(grp.Key, Accent) : StOpen);
                break;
            }
            case 5:
            {
                if (r.GroupKey != null)
                {
                    string txt = r.Kind == "sleep" ? T("act_wake") : T("act_sleep");
                    var btn = new RectangleF(cell.Right - 76, cell.Y + (cell.Height - 24) / 2f, 66, 24);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var p = RoundedRectPath(btn, 8f))
                    {
                        using var b = new SolidBrush(Surface); g.FillPath(b, p);
                        using var pen = new Pen(Border, 1f); g.DrawPath(pen, p);
                    }
                    TextRenderer.DrawText(g, txt, Ui(8.25f), Rectangle.Round(btn), Ink,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                    _procActionRects[itemIndex] = Rectangle.Round(btn);
                    _procActionKeys[itemIndex] = r.GroupKey;
                }
                else
                {
                    var labelRect = new Rectangle(cell.Right - 76, cell.Y + (cell.Height - 24) / 2, 66, 24);
                    TextRenderer.DrawText(g, T("lbl_system"), Ui(8.25f), labelRect, Ink3,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
                break;
            }
        }
    }

    // ================= Tab Riwayat =================

    private void BuildHistView()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = Canvas, Tag = "canvas", Margin = new Padding(0), Padding = new Padding(0) };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 152));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _viewHist.Controls.Add(root);

        var kpis = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, BackColor = Surface, Tag = "surface", Margin = new Padding(0), Padding = new Padding(0) };
        for (int i = 0; i < 4; i++) kpis.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        var hkLabels = new[] { _hkSaved, _hkSleep, _hkTrim, _hkAvg };
        var hkKeys = new[] { "hk_saved", "hk_sleep", "hk_trim", "hk_avg" };
        for (int i = 0; i < 4; i++)
        {
            var cell = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Tag = "surface", Padding = new Padding(20, 10, 8, 4) };
            var v = hkLabels[i];
            v.Font = Mono(15f, FontStyle.Bold); v.ForeColor = Ink; v.Dock = DockStyle.Top; v.Height = 26; v.Text = "—";
            var k = new Label { Text = T(hkKeys[i]), Tag = "i18n:" + hkKeys[i], Font = Ui(8.6f), ForeColor = Ink2, Dock = DockStyle.Fill };
            cell.Controls.Add(k); cell.Controls.Add(v);
            kpis.Controls.Add(cell, i, 0);
        }
        kpis.Paint += (_, e) =>
        {
            using var p = new Pen(Border);
            e.Graphics.DrawLine(p, 0, kpis.Height - 1, kpis.Width, kpis.Height - 1);
            for (int i = 1; i < 4; i++)
            {
                int x = kpis.Width * i / 4;
                using var d = new Pen(Divider); e.Graphics.DrawLine(d, x, 0, x, kpis.Height - 1);
            }
        };
        kpis.Resize += (_, _) => kpis.Invalidate();
        root.Controls.Add(kpis, 0, 0);

        var chartPanel = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Tag = "surface", Padding = new Padding(20, 10, 20, 12) };
        chartPanel.Paint += (_, e) => { using var p = new Pen(Border); e.Graphics.DrawLine(p, 0, chartPanel.Height - 1, chartPanel.Width, chartPanel.Height - 1); };
        chartPanel.Resize += (_, _) => chartPanel.Invalidate();
        var chartHead = new Panel { Dock = DockStyle.Top, Height = 28, BackColor = Surface };
        var chartTitle = new Label { Text = T("hist_chart_t"), Tag = "i18n:hist_chart_t", Font = Ui(9f, FontStyle.Bold), ForeColor = Ink2, AutoSize = true, Location = new Point(0, 4) };
        var btnExport = new RamButton { Text = T("btn_export"), Tag = "i18n:btn_export", Primary = true, AutoSize = true, Padding = new Padding(10, 0, 10, 0), Dock = DockStyle.Right };
        btnExport.Click += (_, _) => Safe(ExportCsv);
        chartHead.Controls.Add(chartTitle); chartHead.Controls.Add(btnExport);
        _histChart.Dock = DockStyle.Fill;
        chartPanel.Controls.Add(_histChart);
        chartPanel.Controls.Add(chartHead);
        root.Controls.Add(chartPanel, 0, 1);

        var toolbar = new Panel { Dock = DockStyle.Fill, BackColor = Canvas, Tag = "canvas", Padding = new Padding(20, 11, 20, 0) };
        foreach (var (filter, key) in new[] { ("all", "flt_all"), ("sleep", "act_sleep"), ("wake", "act_wake"), ("trim", "act_trim") })
        {
            var b = new RamButton { Text = T(key), Height = 24, AutoSize = true, Padding = new Padding(9, 0, 9, 0), Margin = new Padding(0), Primary = filter == "all" };
            string f = filter;
            b.Click += (_, _) => SetHistFilter(f);
            _histPillBtns[f] = b;
        }
        var histPillBar = BuildPillBar(_histPillBtns);
        histPillBar.Location = new Point(20, 11);
        toolbar.Controls.Add(histPillBar);
        root.Controls.Add(toolbar, 0, 2);

        StyleListView(_listHist);
        _listHist.OwnerDraw = true;
        _listHist.DrawColumnHeader += (_, e) => DrawHeaderGeneric(e.Graphics, e.Bounds, e.Header?.Text, false, e.ColumnIndex == 0 ? 20 : 10);
        _listHist.DrawItem += (_, e) =>
        {
            if (e.Item == null) return;
            using var bg = new SolidBrush(e.Item.Selected ? Elevated : Canvas);
            e.Graphics.FillRectangle(bg, e.Bounds);
            using var sep = new Pen(Divider);
            e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        };
        _listHist.DrawSubItem += (_, e) =>
        {
            if (e.Item == null || e.SubItem == null) return;
            var b = e.Bounds;
            int i = e.ColumnIndex;
            var fore = i == 0 ? Ink3 : Ink2;
            var font = i == 0 ? Mono(9f) : Ui(9f);
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, font,
                new Rectangle(b.X + (i == 0 ? 20 : 10), b.Y, Math.Max(10, b.Width - 24), b.Height), fore,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        _listHist.Columns.Add(T("hcol_time"), 94);
        _listHist.Columns.Add(T("hcol_type"), 86);
        _listHist.Columns.Add(T("hcol_msg"), 500);
        _listHist.Resize += (_, _) =>
        {
            int rest = _listHist.DisplayRectangle.Width - (94 + 86);
            _listHist.Columns[2].Width = Math.Max(120, rest);
        };
        root.Controls.Add(_listHist, 0, 3);
    }

    private void SetHistFilter(string f)
    {
        _histFilter = f;
        foreach (var (k, b) in _histPillBtns) { b.Primary = k == f; b.Invalidate(); }
        _histRenderedCount = -1;
        RefreshHistory();
    }

    private static string ClassifyLog(string msg)
    {
        string m = msg.ToLowerInvariant();
        if (m.Contains("deep-sleep") || m.Contains("dibekukan") || m.Contains("ditidurkan")) return "sleep";
        if (m.Contains("dibangunkan") || m.Contains("bangunkan")) return "wake";
        if (m.Contains("trim")) return "trim";
        return "system";
    }

    private List<(string Time, string Type, string Msg)> ParsedLogs()
    {
        var result = new List<(string, string, string)>();
        foreach (string line in _logLines)
        {
            string time = "", msg = line;
            if (line.StartsWith("[") && line.Contains("] "))
            {
                int end = line.IndexOf("] ");
                time = line[1..end];
                msg = line[(end + 2)..];
            }
            result.Add((time, ClassifyLog(msg), msg));
        }
        return result;
    }

    private void RefreshHistory()
    {
        if (_listHist.IsDisposed) return;
        _listHist.Columns[0].Text = T("hcol_time");
        _listHist.Columns[1].Text = T("hcol_type");
        _listHist.Columns[2].Text = T("hcol_msg");
        foreach (var (k, b) in _histPillBtns)
        {
            b.Text = k switch { "all" => T("flt_all"), "sleep" => T("act_sleep"), "wake" => T("act_wake"), _ => T("act_trim") };
            b.Primary = k == _histFilter;
        }

        _hkSaved.Text = $"{F1(_savedTotalMb / 1024.0)} GB";
        _hkSleep.Text = _saveEvents.Count(e => e.Kind == "sleep").ToString();
        _hkTrim.Text = _saveEvents.Count(e => e.Kind == "trim").ToString();
        _hkAvg.Text = _deck.Wave.Count > 0 ? $"{_deck.Wave.Average():F0}%" : "—";

        // bucket per jam, 12 jam terakhir
        var now = DateTime.Now;
        var buckets = new double[12];
        foreach (var ev in _saveEvents)
        {
            int h = 11 - (int)(now.Date.AddHours(now.Hour) - ev.At.Date.AddHours(ev.At.Hour)).TotalHours;
            if (h >= 0 && h < 12) buckets[h] += ev.Mb;
        }
        _histChart.Buckets = buckets;
        _histChart.HourStart = now.Date.AddHours(now.Hour - 11);
        _histChart.Invalidate();

        var logs = ParsedLogs();
        var rows = (_histFilter == "all" ? logs : logs.Where(l => l.Type == _histFilter)).Reverse().ToList();
        _listHist.BeginUpdate();
        try
        {
            _listHist.Items.Clear();
            foreach (var r in rows)
            {
                var item = new ListViewItem(r.Time);
                item.SubItems.Add(r.Type);
                item.SubItems.Add(r.Msg);
                _listHist.Items.Add(item);
            }
            if (rows.Count == 0)
            {
                var item = new ListViewItem("") { };
                item.SubItems.Add("");
                item.SubItems.Add(T("hist_empty"));
                _listHist.Items.Add(item);
            }
        }
        finally { _listHist.EndUpdate(); }
        _histRenderedCount = _logLines.Count;
        _listHist.Invalidate();
    }

    private void ExportCsv()
    {
        using var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "ramnap-history.csv" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Time,Type,Message");
        foreach (var l in ParsedLogs())
            sb.AppendLine($"\"{l.Time}\",\"{l.Type}\",\"{l.Msg.Replace("\"", "\"\"")}\"");
        File.WriteAllText(dlg.FileName, sb.ToString());
        EnqueueLogUi($"CSV diekspor: {Path.GetFileName(dlg.FileName)}");
    }

    // ================= Tab Pengaturan =================

    private void BuildSettingsShell()
    {
        _settingsFlow.Dock = DockStyle.Fill;
        _settingsFlow.BackColor = Canvas;
        _settingsFlow.Tag = "canvas";
        _settingsFlow.FlowDirection = FlowDirection.TopDown;
        _settingsFlow.WrapContents = false;
        _settingsFlow.AutoScroll = true;
        _settingsFlow.Padding = new Padding(24, 18, 24, 28);
        _viewSettings.Controls.Add(_settingsFlow);
        _settingsFlow.Resize += (_, _) =>
        {
            int w = SettingsContentWidth();
            foreach (Control c in _settingsFlow.Controls)
            {
                c.Width = w;
                FixRowWidths(c, w);
            }
        };
    }

    private int SettingsContentWidth() => Math.Max(300, _settingsFlow.ClientSize.Width - _settingsFlow.Padding.Horizontal - (SystemInformation.VerticalScrollBarWidth + 4));

    private Panel SetSection(string key)
    {
        var panel = new Panel { AutoSize = false, Height = 4, BackColor = Canvas, Tag = "canvas", Margin = new Padding(0, 4, 0, 0) };
        _settingsFlow.Controls.Add(panel);
        var cap = new Label
        {
            Text = T(key).ToUpperInvariant(), Tag = "i18n:" + key,
            Font = Ui(8.25f, FontStyle.Bold), ForeColor = Ink3, UseMnemonic = false,
            Dock = DockStyle.Top, Height = 22, Margin = new Padding(0, 0, 0, 10)
        };
        cap.Paint += (_, e) => { using var p = new Pen(Border); e.Graphics.DrawLine(p, 0, cap.Height - 1, cap.Width, cap.Height - 1); };
        cap.Resize += (_, _) => cap.Invalidate();
        _settingsFlow.Controls.Add(cap);
        var body = new Panel { BackColor = Surface, Margin = new Padding(0, 0, 0, 20) };
        _settingsFlow.Controls.Add(body);
        return body;
    }

    private void SetSectionHeight(Panel body, int h)
    {
        body.Height = h;
        int w = SettingsContentWidth();
        body.Width = w;
        foreach (Control c in _settingsFlow.Controls) c.Width = w;
        FixRowWidths(body, w);
    }

    private static void FixRowWidths(Control parent, int w)
    {
        foreach (Control c in parent.Controls)
        {
            if (c is ThemeCard) c.Width = Math.Max(160, (w - 14) / 2);
            else if (c.Tag is string tg && tg == "fullrow") c.Width = w;
            if (c.HasChildren) FixRowWidths(c, w);
        }
    }

    private Panel SetRow(Panel body, int y, int height, string labelText, Control right, string? subText = null)
    {
        const int padX = 16;
        var row = new Panel { Location = new Point(0, y), Height = height, BackColor = Surface, Tag = "fullrow" };
        row.Width = body.Width;
        var lbl = new Label { Text = labelText, Font = Ui(9.75f, FontStyle.Bold), ForeColor = Ink, UseMnemonic = false, AutoSize = true, Location = new Point(padX, subText == null ? 7 : 3) };
        if (subText != null)
        {
            var sub = new Label { Text = subText, Font = Ui(8.6f), ForeColor = Ink2, UseMnemonic = false, AutoSize = true, Location = new Point(padX, 23) };
            row.Controls.Add(sub);
        }
        row.Controls.Add(lbl);
        right.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        row.Controls.Add(right);
        row.Resize += (_, _) => right.Location = new Point(Math.Max(padX, row.Width - right.Width - padX), Math.Max(0, (row.Height - right.Height) / 2));
        right.Location = new Point(Math.Max(padX, row.Width - right.Width - padX), Math.Max(0, (row.Height - right.Height) / 2));
        body.Controls.Add(row);
        return row;
    }

    private void BuildSettingsView()
    {
        _settingsFlow.Controls.Clear();
        _setStSec = _setStTrim = null;
        _setSwProtect = _setSwMotion = null;
        int w = SettingsContentWidth();

        // Tema
        var themeBody = SetSection("set_theme");
        var themeFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, BackColor = Surface };
        var cardDark = new ThemeCard(false) { Width = Math.Max(160, (w - 14) / 2), Height = 98, Margin = new Padding(0, 0, 14, 0) };
        var cardLight = new ThemeCard(true) { Width = Math.Max(160, (w - 14) / 2), Height = 98, Margin = new Padding(0) };
        cardDark.Title = T("set_theme_dark"); cardDark.Desc = T("set_theme_dark_d"); cardDark.Active = !_settings.ThemeName.Equals("light", StringComparison.OrdinalIgnoreCase);
        cardLight.Title = T("set_theme_light"); cardLight.Desc = T("set_theme_light_d"); cardLight.Active = _settings.ThemeName.Equals("light", StringComparison.OrdinalIgnoreCase);
        cardDark.Click += (_, _) => SetTheme("dark");
        cardLight.Click += (_, _) => SetTheme("light");
        themeFlow.Controls.Add(cardDark); themeFlow.Controls.Add(cardLight);
        themeBody.Controls.Add(themeFlow);
        SetSectionHeight(themeBody, 98);

        // Aksen
        var accentBody = SetSection("set_accent");
        var accentFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, BackColor = Surface };
        foreach (var (key, name, hex) in new[]
        {
            ("amber", "Lamp Amber", Light ? "#C27810" : "#E6A94C"),
            ("teal", "Sage Teal", Light ? "#217A6E" : "#3FA89A"),
            ("cobalt", "Steel Cobalt", Light ? "#2F63C9" : "#5B8DEF"),
            ("terracotta", "Terracotta", Light ? "#B54F35" : "#DC7A5E")
        })
        {
            var b = new RamButton
            {
                Text = name,
                DotColor = ColorTranslator.FromHtml(hex),
                AutoSize = true,
                Padding = new Padding(22, 0, 14, 0),
                Margin = new Padding(0, 0, 10, 0),
                Primary = _settings.AccentName == key
            };
            string k = key;
            b.Click += (_, _) => SetAccent(k);
            accentFlow.Controls.Add(b);
        }
        accentBody.Controls.Add(accentFlow);
        SetSectionHeight(accentBody, 34);

        // Bahasa
        var langBody = SetSection("set_lang");
        var langFlow = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, BackColor = Surface };
        var bId = new RamButton { Text = "Bahasa Indonesia", AutoSize = true, Padding = new Padding(12, 0, 12, 0), Margin = new Padding(0, 0, 8, 0), Primary = _lang == "id" };
        var bEn = new RamButton { Text = "English", AutoSize = true, Padding = new Padding(12, 0, 12, 0), Margin = new Padding(0), Primary = _lang == "en" };
        bId.Click += (_, _) => SetLanguage("id");
        bEn.Click += (_, _) => SetLanguage("en");
        langFlow.Controls.Add(bId); langFlow.Controls.Add(bEn);
        SetRow(langBody, 0, 42, T("set_lang_lbl"), langFlow, T("set_lang_sub"));
        SetSectionHeight(langBody, 42);

        // Otomasi & whitelist
        var autoBody = SetSection("set_auto");
        _setStSec = new Stepper { Min = 10, Max = 600, Step = 10 };
        _setStSec.Value = _settings.IdleSeconds;
        _setStSec.ValueChanged += (_, _) => { if (_syncingSteppers) return; _settings.IdleSeconds = _setStSec.Value; SaveSettings(); SyncSteppers(_setStSec, _stSec, _setStSec.Value); Safe(Tick); };
        SetRow(autoBody, 0, 34, T("set_idle"), _setStSec);

        _setStTrim = new Stepper { Min = 60, Max = 98, Step = 5 };
        _setStTrim.Value = _settings.RamThresholdPercent;
        _setStTrim.ValueChanged += (_, _) => { if (_syncingSteppers) return; _settings.RamThresholdPercent = _setStTrim.Value; SaveSettings(); SyncSteppers(_setStTrim, _stTrim, _setStTrim.Value); _deck.Invalidate(); };
        SetRow(autoBody, 38, 34, T("set_thresh"), _setStTrim);

        _setSwProtect = new ToggleSwitch { Value = _settings.ProtectAudio };
        _setSwProtect.CheckedChanged += (_, _) => { _settings.ProtectAudio = _setSwProtect.Value; SaveSettings(); };
        SetRow(autoBody, 76, 34, T("set_protect"), _setSwProtect);

        // whitelist input dengan border rounded + tombol Add selalu terlihat di kanan
        var wlY = 120;
        var wlRow = new Panel { Location = new Point(0, wlY), Width = w, Height = 32, BackColor = Surface, Tag = "fullrow" };
        var wlAdd = new RamButton { Text = T("set_wl_add"), Primary = true, AutoSize = true, Height = 30, Padding = new Padding(16, 0, 16, 0), Anchor = AnchorStyles.Top | AnchorStyles.Right };
        var wlWrap = new Panel { Location = new Point(16, 1), Height = 30, BackColor = Surface, Tag = "wlinput", Padding = new Padding(10, 6, 10, 4) };
        wlWrap.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var p = RoundedRectPath(new RectangleF(0.5f, 0.5f, wlWrap.Width - 2f, wlWrap.Height - 2f), 8f);
            using (var b = new SolidBrush(Elevated)) e.Graphics.FillPath(b, p);
            using var pen = new Pen(Border, 1f); e.Graphics.DrawPath(pen, p);
        };
        var wlInput = new TextBox
        {
            Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Elevated, ForeColor = Ink,
            Font = Ui(9f), PlaceholderText = T("set_wl_ph"), Tag = "elevated"
        };
        wlWrap.Controls.Add(wlInput);
        wlWrap.Resize += (_, _) => wlWrap.Invalidate();
        void LayoutWl()
        {
            int btnW = wlAdd.PreferredSize.Width;
            wlAdd.Location = new Point(Math.Max(16, wlRow.Width - btnW - 16), 1);
            wlWrap.Width = Math.Max(140, wlRow.Width - btnW - 16 - 16 - 10);
        }
        wlRow.Controls.Add(wlWrap);
        wlRow.Controls.Add(wlAdd);
        wlRow.Resize += (_, _) => LayoutWl();
        LayoutWl();
        wlAdd.Click += (_, _) =>
        {
            string v = wlInput.Text.Trim();
            if (v.Length == 0) return;
            var g = _snapshot?.Groups.FirstOrDefault(x => x.Key.Equals(v, StringComparison.OrdinalIgnoreCase) || x.DisplayName.Equals(v, StringComparison.OrdinalIgnoreCase));
            if (g == null) { EnqueueLogUi(L($"'{v}' tidak ditemukan di proses berjalan.", $"'{v}' not found among running groups.")); return; }
            if (!_settings.LockedGroups.Contains(g.Key, StringComparer.OrdinalIgnoreCase)) _settings.LockedGroups.Add(g.Key);
            SaveSettings();
            wlInput.Clear();
            BuildSettingsView();
        };
        autoBody.Controls.Add(wlRow);
        var chips = new FlowLayoutPanel { Location = new Point(0, wlY + 38), Width = w, Height = 34, WrapContents = true, BackColor = Surface, Tag = "fullrow" };
        foreach (string key in _settings.LockedGroups.ToList())
        {
            string label = _snapshot?.Groups.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.DisplayName ?? key;
            var chip = new WhitelistChip(label) { Margin = new Padding(0, 0, 6, 6) };
            string kk = key;
            chip.RemoveClicked += (_, _) =>
            {
                _settings.LockedGroups.RemoveAll(x => x.Equals(kk, StringComparison.OrdinalIgnoreCase));
                SaveSettings();
                BuildSettingsView();
            };
            chips.Controls.Add(chip);
        }
        autoBody.Controls.Add(chips);
        SetSectionHeight(autoBody, wlY + (_settings.LockedGroups.Count > 0 ? 78 : 42));

        // Pembaruan di section sendiri agar lega dan tidak bertabrakan dengan whitelist
        var updBody = SetSection("set_update");
        var updRow = BuildUpdateRow();
        updRow.Dock = DockStyle.None;
        updRow.Location = new Point(0, 4);
        updRow.Width = w;
        updRow.Tag = "fullrow";
        updBody.Controls.Add(updRow);
        SetSectionHeight(updBody, 44);

        // Gerakan & performa
        var motionBody = SetSection("set_motion");
        _setSwMotion = new ToggleSwitch { Value = _settings.ReduceMotion };
        _setSwMotion.CheckedChanged += (_, _) => { _settings.ReduceMotion = _setSwMotion.Value; _themeToggle.ReduceMotion = _setSwMotion.Value; SaveSettings(); _deck.ReduceMotion = _setSwMotion.Value; _deck.Invalidate(); };
        SetRow(motionBody, 4, 46, T("set_reduce"), _setSwMotion, T("set_reduce_sub"));
        var btnReset = new RamButton { Text = T("set_reset_btn"), AutoSize = true, Padding = new Padding(14, 0, 14, 0) };
        btnReset.Click += (_, _) => Safe(ResetDefaults);
        SetRow(motionBody, 52, 36, T("set_reset"), btnReset);
        SetSectionHeight(motionBody, 96);

        ApplyThemeWalk(_settingsFlow);
        _settingsFlow.Invalidate();
    }

    private void ResetDefaults()
    {
        _settings.AutoDeepSleep = true;
        _settings.UrgentTrim = true;
        _settings.IdleSeconds = 60;
        _settings.RamThresholdPercent = 90;
        _settings.LockedGroups.Clear();
        _settings.ThemeName = "dark";
        _settings.AccentName = "amber";
        _settings.Language = "id";
        _settings.ReduceMotion = false;
        _settings.ProtectAudio = true;
        SaveSettings();
        _swAuto.Value = true; _swTrim.Value = true;
        _stSec.Value = 60; _stTrim.Value = 90;
        SetTheme("dark");
        SetLanguage("id");
        _deck.ReduceMotion = false;
        BuildSettingsView();
        EnqueueLogUi(L("Pengaturan direset.", "Settings reset."));
    }
}

/// <summary>Bar chart riwayat: batang aksen per jam, tooltip jam + MB.</summary>
internal sealed class HistChartPanel : Panel
{
    public double[] Buckets = new double[12];
    public DateTime HourStart = DateTime.Now.Date;
    private readonly ToolTip _tip = new();
    private int _hover = -1;

    public HistChartPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
        MouseMove += OnMove;
        MouseLeave += (_, _) => { _tip.Hide(this); _hover = -1; Invalidate(); };
    }

    private Rectangle BarRect(int i)
    {
        int n = Math.Max(1, Buckets.Length);
        float w = Width, h = Height - 26;
        float bw = (w - 12) / n;
        double max = Math.Max(10, Buckets.Length > 0 ? Buckets.Max() : 10);
        float bh = (float)(Buckets[i] / max) * (h - 8);
        return new Rectangle((int)(6 + i * bw + 5), (int)(6 + (h - bh)), (int)(bw - 10), (int)bh);
    }

    private void OnMove(object? s, MouseEventArgs e)
    {
        int found = -1;
        for (int i = 0; i < Buckets.Length; i++) if (BarRect(i).Contains(e.Location)) found = i;
        if (found != _hover) { _hover = found; Invalidate(); }
        if (found >= 0) _tip.Show($"{HourStart.AddHours(found):HH}:00 · {Buckets[found]:F0} MB", this, e.X + 12, e.Y + 14, 1600);
        else _tip.Hide(this);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        using (var b = new SolidBrush(Surface)) g.FillRectangle(b, ClientRectangle);
        if (Buckets.Length == 0 || Width < 40) return;
        float baseY = Height - 20;
        using (var pen = new Pen(Divider)) g.DrawLine(pen, 6, baseY, Width - 6, baseY);
        for (int i = 0; i < Buckets.Length; i++)
        {
            var r = BarRect(i);
            if (r.Height <= 0) continue;
            using var p = RoundedRectPath(r, 4);
            using var b = new SolidBrush(i == _hover ? Accent : WithAlpha(Accent, 200));
            g.FillPath(b, p);
        }
        var f = Mono(7.1f);
        using var tb = new SolidBrush(Ink3);
        for (int i = 0; i < Buckets.Length; i += 3)
        {
            var r = BarRect(i);
            string lbl = $"{HourStart.AddHours(i):HH}";
            var sz = g.MeasureString(lbl, f);
            g.DrawString(lbl, f, tb, r.X + r.Width / 2 - sz.Width / 2, baseY + 4);
        }
    }
}

/// <summary>Kartu tema Pengaturan: strip swatch + nama + keterangan.</summary>
internal sealed class ThemeCard : Panel
{
    private readonly bool _light;
    public string Title = "", Desc = "";
    public bool Active;
    public ThemeCard(bool light)
    {
        _light = light;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        BackColor = Surface;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        Color parentBg = Parent != null && Parent.BackColor.A == 255 ? Parent.BackColor : Surface;
        using (var clr = new SolidBrush(parentBg)) g.FillRectangle(clr, ClientRectangle);
        var rect = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
        using (var p = RoundedRectPath(rect, 12f))
        {
            using var b = new SolidBrush(Surface); g.FillPath(b, p);
            using var pen = new Pen(Active ? Accent : Border, Active ? 1.5f : 1f); g.DrawPath(pen, p);
        }
        string[] cols = _light ? new[] { "#F1F3F4", "#FFFFFF", "#C27810", "#217A6E" } : new[] { "#121214", "#19191D", "#E6A94C", "#3FA89A" };
        var sw = new Rectangle(12, 12, Width - 24, 38);
        using (var clip = RoundedRectPath(sw, 5))
        {
            var st = g.Save(); g.SetClip(clip);
            for (int i = 0; i < 4; i++)
            {
                using var b = new SolidBrush(ColorTranslator.FromHtml(cols[i]));
                g.FillRectangle(b, sw.X + sw.Width * i / 4, sw.Y, sw.Width / 4 + 1, sw.Height);
            }
            g.Restore(st);
            using var pen = new Pen(WithAlpha(Color.Gray, 60)); g.DrawPath(pen, clip);
        }
        using (var b = new SolidBrush(Ink))
            g.DrawString(Title, Ui(9.75f, FontStyle.Bold), b, 12, 56);
        using (var b = new SolidBrush(Ink2))
            g.DrawString(Desc, Ui(8.6f), b, 12, 72);
    }
}

/// <summary>Chip whitelist di Pengaturan (nama + tombol ×).</summary>
internal sealed class WhitelistChip : Panel
{
    public event EventHandler? RemoveClicked;
    private readonly Label _lbl;
    public WhitelistChip(string text)
    {
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; Height = 26; BackColor = Surface;
        _lbl = new Label { Text = text, Font = Ui(9f), ForeColor = Ink, AutoSize = true, Location = new Point(10, 5) };
        var x = new Button
        {
            Text = "×", Width = 20, Height = 20, Location = new Point(0, 3),
            FlatStyle = FlatStyle.Flat, FlatAppearance = { BorderSize = 0, MouseOverBackColor = Surface, MouseDownBackColor = Surface },
            ForeColor = Ink3, Font = Ui(10f), BackColor = Surface, TabStop = false
        };
        x.Click += (_, _) => RemoveClicked?.Invoke(this, EventArgs.Empty);
        Controls.Add(_lbl); Controls.Add(x);
        Resize += (_, _) => { x.Location = new Point(Width - 22, 3); Invalidate(); };
        Paint += (_, e) =>
        {
            using var p = RoundedRectPath(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2);
            using var pen = new Pen(Border); e.Graphics.DrawPath(pen, p);
        };
        DoubleBuffered = true;
    }
}
