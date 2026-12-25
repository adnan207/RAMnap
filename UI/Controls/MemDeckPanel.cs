using System.Drawing.Drawing2D;
using System.Drawing.Text;
namespace Ramnap.UI.Controls;
using static Ramnap.UI.Theme;

/// <summary>Satu potongan RAM untuk deck: grup app atau kernel.</summary>
internal sealed record DeckSlice(string Key, string Name, double Mb, Color Color, bool IsKernel, bool Sleeping);

/// <summary>Precision linear memory deck prototype: reel persen NumberFlow,
/// strip statistik, peta DDR5 32 slot + garis trim, bar alokasi bertumpuk,
/// dan waveform tekanan live 60 titik. Semua digambar ulang dari token tema.</summary>
internal sealed class MemDeckPanel : Panel
{
    public double Percent;
    public double TotalMb = 16384;
    public double UsedMb;
    public double KernelMb;
    public string SubText = "";
    public string ChipText = "Stabil";
    public int ChipKind; // 0 stabil, 1 padat, 2 darurat
    public int CountActive, CountSleep, CountIdle;
    public double SavedGb;
    public int Threshold = 90;
    private bool _reduceMotion;
    public bool ReduceMotion
    {
        get => _reduceMotion;
        set
        {
            if (_reduceMotion == value) return;
            _reduceMotion = value;
            if (value) { _anim.Stop(); _displayPct = Percent; Invalidate(); }
            else if (Visible) _anim.Start();
        }
    }
    public string LblRamUsed = "RAM Terpakai", LblActive = "Aktif", LblSleep = "Deep-sleep", LblIdle = "Diam", LblSaved = "Dihemat";
    public string DdrLabel = "DDR5 Module Map · 32 slot × 0.5 GB";
    public string WaveLabel = "60s Live Memory Pressure Waveform";
    public List<DeckSlice> Slices = [];
    public readonly Queue<double> Wave = new();
    public event Action<string>? SliceClicked;

    private double _displayPct = -1;
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 16 };
    private readonly ToolTip _tip = new();
    private int _hoverSlot = -1, _hoverSeg = -1;
    private Rectangle[] _slotRects = [];
    private RectangleF[] _segRects = [];

    private static readonly Font ReelFont = Mono(30f, FontStyle.Bold);
    private static readonly Font ReelPctFont = Mono(15f, FontStyle.Bold);
    private static readonly Font MetaTitleFont = Ui(10.5f, FontStyle.Bold);
    private static readonly Font Mono10 = Mono(8.6f);
    private static readonly Font StatValFont = Mono(12f, FontStyle.Bold);
    private static readonly Font StatLblFont = Ui(8.25f);
    private static readonly Font SmallFont = Ui(8.25f);

    public MemDeckPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
        BackColor = Surface;
        Height = 236;
        _anim.Tick += (_, _) =>
        {
            if (!Visible) return;
            bool moving = false;
            if (_displayPct < 0 || ReduceMotion) { _displayPct = Percent; }
            else if (Math.Abs(_displayPct - Percent) > 0.05)
            {
                _displayPct += (Percent - _displayPct) * 0.18;
                if (Math.Abs(_displayPct - Percent) <= 0.05) _displayPct = Percent;
                moving = true;
            }
            if (moving || !ReduceMotion) Invalidate();
        };
        MouseMove += OnHover;
        MouseLeave += (_, _) => { _tip.Hide(this); _hoverSlot = _hoverSeg = -1; Invalidate(); Cursor = Cursors.Default; };
        MouseClick += (_, e) =>
        {
            if (_hoverSlot >= 0 && _hoverSlot < _slotRects.Length)
            {
                var own = SlotOwner(_hoverSlot);
                if (own != null && !own.IsKernel) SliceClicked?.Invoke(own.Key);
            }
            else if (_hoverSeg >= 0 && _hoverSeg < _segRects.Length)
            {
                var s = Slices.ElementAtOrDefault(_hoverSeg);
                if (s != null && !s.IsKernel) SliceClicked?.Invoke(s.Key);
            }
        };
    }

    public void Kick() { if (Visible && !ReduceMotion) _anim.Start(); }
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (Visible && !ReduceMotion) _anim.Start(); else _anim.Stop(); }
    protected override void Dispose(bool disposing) { if (disposing) { _anim.Dispose(); _tip.Dispose(); } base.Dispose(disposing); }

    private List<DeckSlice> SlotOwners()
    {
        int n = Width < 680 ? 16 : 32;
        double slotMb = TotalMb <= 0 ? 512 : TotalMb / n;
        int target = Math.Clamp((int)Math.Round(UsedMb / Math.Max(1, TotalMb) * n), 0, n);
        var owners = new List<DeckSlice>();
        foreach (var s in Slices)
        {
            int slots = s.Mb > 0 ? Math.Max(1, (int)Math.Round(s.Mb / slotMb)) : 0;
            for (int i = 0; i < slots && owners.Count < target; i++) owners.Add(s);
        }
        while (owners.Count < target) owners.Add(new DeckSlice("kernel", "Windows & Kernel", KernelMb, DdrKernel, true, false));
        return owners;
    }

    private DeckSlice? SlotOwner(int i)
    {
        var o = SlotOwners();
        return i >= 0 && i < o.Count ? o[i] : null;
    }

    private void OnHover(object? sender, MouseEventArgs e)
    {
        int slot = -1, seg = -1;
        for (int i = 0; i < _slotRects.Length; i++) if (_slotRects[i].Contains(e.Location)) slot = i;
        for (int i = 0; i < _segRects.Length; i++) if (i < Slices.Count && _segRects[i].Contains(e.Location)) seg = i;
        if (slot != _hoverSlot || seg != _hoverSeg) Invalidate();
        _hoverSlot = slot; _hoverSeg = seg;
        Cursor = (slot >= 0 && SlotOwner(slot) is { IsKernel: false }) || seg >= 0 ? Cursors.Hand : Cursors.Default;
        string? tip = null;
        if (slot >= 0)
        {
            int n = _slotRects.Length;
            double slotMb = TotalMb / Math.Max(1, n);
            double a = slot * slotMb / 1024.0, b = (slot + 1) * slotMb / 1024.0;
            var own = SlotOwner(slot);
            tip = $"{F1(a)}–{F1(b)} GB · {(own == null ? "—" : own.Name)}";
        }
        else if (seg >= 0 && seg < Slices.Count)
        {
            var s = Slices[seg];
            tip = $"{s.Name}: {N0((int)s.Mb)} MB";
        }
        if (tip != null) _tip.Show(tip, this, e.X + 12, e.Y + 14, 1600);
        else _tip.Hide(this);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        using (var b = new SolidBrush(Surface)) g.FillRectangle(b, ClientRectangle);
        if (Width < 200) return;
        if (_displayPct < 0) _displayPct = Percent;

        DrawRowA(g);
        DrawDdr(g);
        DrawAlloc(g);
        DrawWave(g);
    }

    // Reel integer ala prototype: digit hanya berguling saat digitnya berubah
    // (transisi 420ms ease-out), bukan fraksi kontinu dari nilai float.
    private int _reelShown = -1, _reelFrom;
    private long _reelRollStart;

    private (int From, int To, float P) ReelColumn(int fromVal, int toVal, int divisor)
    {
        int from = (fromVal / divisor) % 10, to = (toVal / divisor) % 10;
        if (ReduceMotion || from == to) return (to, to, 1f);
        int delta = to - from;
        if (delta == -9) delta = 1;        // 9 -> 0 gulung maju
        else if (delta == 9) delta = -1;   // 0 -> 9 gulung mundur
        if (Math.Abs(delta) != 1) return (to, to, 1f);
        double t = Math.Clamp((Environment.TickCount64 - _reelRollStart) / 420.0, 0, 1);
        float p = (float)(1 - Math.Pow(1 - t, 3));
        return (from, to, p);
    }

    private void DrawRowA(Graphics g)
    {
        int x = 20, y = 14;
        int pctInt = Math.Clamp((int)Math.Round(Percent), 0, 99);
        if (_reelShown < 0) { _reelShown = pctInt; _reelFrom = pctInt; _reelRollStart = Environment.TickCount64; }
        else if (pctInt != _reelShown)
        {
            _reelFrom = _reelShown;
            _reelShown = pctInt;
            _reelRollStart = Environment.TickCount64;
        }
        float digitW = 26, digitH = 54;
        using var clipPath = new GraphicsPath();
        clipPath.AddRectangle(new RectangleF(x, y, digitW, digitH));
        clipPath.AddRectangle(new RectangleF(x + digitW, y, digitW, digitH));
        var st = g.Save(); g.SetClip(clipPath);
        using (var b = new SolidBrush(Ink))
        {
            var tensCol = ReelColumn(_reelFrom, _reelShown, 10);
            var onesCol = ReelColumn(_reelFrom, _reelShown, 1);
            DrawReelDigit(g, x, y, digitW, digitH, tensCol.From, tensCol.To, tensCol.P, b);
            DrawReelDigit(g, x + digitW, y, digitW, digitH, onesCol.From, onesCol.To, onesCol.P, b);
        }
        g.Restore(st);
        using (var b = new SolidBrush(Ink3))
            g.DrawString("%", ReelPctFont, b, x + digitW * 2 + 2, y + digitH - 26);

        int mx = x + (int)(digitW * 2) + 32;
        using (var b = new SolidBrush(Ink))
            g.DrawString(LblRamUsed, MetaTitleFont, b, mx, y + 6);
        // chip status with subtle 1px border matching prototype
        float titleW = g.MeasureString(LblRamUsed, MetaTitleFont).Width;
        Color chipBg = ChipKind == 2 ? WithAlpha(StDanger, 34) : ChipKind == 1 ? WithAlpha(StIdle, 34) : WithAlpha(StActive, 34);
        Color chipBd = ChipKind == 2 ? WithAlpha(StDanger, 88) : ChipKind == 1 ? WithAlpha(StIdle, 88) : WithAlpha(StActive, 88);
        Color chipFg = ChipKind == 2 ? StDanger : ChipKind == 1 ? StIdle : StActive;
        float chipW = g.MeasureString(ChipText, Ui(7.9f, FontStyle.Bold)).Width + 14;
        var chipRect = new RectangleF(mx + titleW + 6, y + 6, chipW, 18);
        using (var p = RoundedRectPath(chipRect, chipRect.Height / 2f))
        {
            using var b = new SolidBrush(chipBg); g.FillPath(b, p);
            using var pen = new Pen(chipBd, 1f); g.DrawPath(pen, p);
            using var f = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var tb = new SolidBrush(chipFg);
            g.DrawString(ChipText, Ui(7.9f, FontStyle.Bold), tb, chipRect, f);
        }
        using (var b = new SolidBrush(Ink2))
            g.DrawString(SubText, Mono10, b, mx, y + 29);

        // Strip statistik kanan (4 sel bersih tanpa divider vertikal; Dihemat tanpa titik)
        var cells = new (string Val, string Lbl, Color? Dot, Color ValColor)[]
        {
            (CountActive.ToString(), LblActive, StActive, Ink),
            (CountSleep.ToString(), LblSleep, StSleep, Ink),
            (CountIdle.ToString(), LblIdle, StIdle, Ink),
            ($"~{F1(SavedGb)} GB", LblSaved, null, Accent),
        };
        float totalW = 0;
        var widths = new float[cells.Length];
        for (int i = 0; i < cells.Length; i++)
        {
            float lblExtra = cells[i].Dot.HasValue ? 12f : 0f;
            widths[i] = Math.Max(g.MeasureString(cells[i].Val, StatValFont).Width, g.MeasureString(cells[i].Lbl, StatLblFont).Width + lblExtra) + 32;
            totalW += widths[i];
        }
        float cx = Width - 20 - totalW;
        float cy = y + 8;
        for (int i = 0; i < cells.Length; i++)
        {
            float cellX = cx + 16;
            using (var b = new SolidBrush(cells[i].ValColor))
                g.DrawString(cells[i].Val, StatValFont, b, cellX, cy);
            if (cells[i].Dot is Color dotCol)
            {
                using (var b = new SolidBrush(dotCol))
                    g.FillEllipse(b, cellX + 1, cy + 25, 6, 6);
                using (var b = new SolidBrush(Ink2))
                    g.DrawString(cells[i].Lbl, StatLblFont, b, cellX + 10, cy + 21);
            }
            else
            {
                using (var b = new SolidBrush(Ink2))
                    g.DrawString(cells[i].Lbl, StatLblFont, b, cellX, cy + 21);
            }
            cx += widths[i];
        }
    }

    private void DrawReelDigit(Graphics g, float x, float y, float w, float h, int from, int to, float p, Brush brush)
    {
        using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap };
        if (p >= 1f || from == to)
        {
            g.DrawString(to.ToString(), ReelFont, brush, new RectangleF(x, y, w, h), fmt);
            return;
        }
        int delta = to - from;
        if (delta == -9) delta = 1;
        else if (delta == 9) delta = -1;
        float dir = delta > 0 ? 1 : -1;
        // maju: digit lama naik keluar, baru masuk dari bawah; mundur sebaliknya
        g.DrawString(from.ToString(), ReelFont, brush, new RectangleF(x, y - dir * p * h, w, h), fmt);
        g.DrawString(to.ToString(), ReelFont, brush, new RectangleF(x, y + dir * (1 - p) * h, w, h), fmt);
    }

    private void DrawDdr(Graphics g)
    {
        int y = 76;
        using (var b = new SolidBrush(Ink3))
            g.DrawString(DdrLabel, SmallFont, b, 20, y);
        // legenda: dua grup terbesar non-kernel + Deep-sleep + Kernel
        var legend = new List<DeckSlice>();
        legend.AddRange(Slices.Where(s => !s.IsKernel && !s.Sleeping).Take(2));
        var sleepSlice = Slices.FirstOrDefault(s => s.Sleeping);
        if (sleepSlice != null) legend.Add(new DeckSlice("sleep", "Deep-sleep", sleepSlice.Mb, StSleep, false, true));
        legend.Add(new DeckSlice("kernel", "Kernel", KernelMb, DdrKernel, true, false));
        float lx = Width - 20;
        for (int i = legend.Count - 1; i >= 0; i--)
        {
            var s = legend[i];
            float w = g.MeasureString(s.Name, SmallFont).Width + 16;
            lx -= w;
            using (var b = new SolidBrush(s.Color)) g.FillRectangle(b, lx, y + 3, 7, 7);
            using (var b = new SolidBrush(Ink2)) g.DrawString(s.Name, SmallFont, b, lx + 11, y);
            lx -= 10;
        }
        float legendStartX = lx;

        int gy = y + 32;
        int cols = Width < 680 ? 16 : 32;
        float gap = 4, x0 = 20, wTotal = Width - 40;
        float slotW = (wTotal - gap * (cols - 1)) / cols;
        float slotH = cols == 32 ? 22 : 34;
        var owners = SlotOwners();
        _slotRects = new Rectangle[cols];
        for (int i = 0; i < cols; i++)
        {
            var r = new RectangleF(x0 + i * (slotW + gap), gy, slotW, slotH);
            _slotRects[i] = Rectangle.Round(r);
            var own = i < owners.Count ? owners[i] : null;
            using var p = RoundedRectPath(r, 4f);
            using (var b = new SolidBrush(own?.Color ?? DdrFree)) g.FillPath(b, p);
            if (own == null) { using var pen = new Pen(DdrFreeBorder); g.DrawPath(pen, p); }
            bool pulseEdge = own != null && i >= owners.Count - 2 && !ReduceMotion;
            if (pulseEdge)
            {
                double ph = (Math.Sin(Environment.TickCount64 / 900.0) + 1) / 2;
                using var b = new SolidBrush(WithAlpha(Color.White, (int)(36 + ph * 44)));
                g.FillPath(b, p);
            }
            if (i == _hoverSlot) { using var pen = new Pen(Ink, 1.5f); g.DrawPath(pen, p); }
        }
        // garis trim + label melayang rapi di atas garis
        float trimX = x0 + wTotal * Math.Clamp(Threshold, 0, 100) / 100f;
        using (var pen = new Pen(StDanger, 1.5f)) g.DrawLine(pen, trimX, gy - 3, trimX, gy + slotH + 3);
        using (var b = new SolidBrush(StDanger))
        {
            string lbl = $"{Threshold}% Trim";
            var sz = g.MeasureString(lbl, Mono(7.1f, FontStyle.Bold));
            float trimLblX = Math.Clamp(trimX - sz.Width / 2, x0, Width - 20 - sz.Width);
            g.DrawString(lbl, Mono(7.1f, FontStyle.Bold), b, trimLblX, gy - 16);
        }
        _ddrBottom = gy + slotH;
        _trimLabelBelow = false;
    }
    private float _ddrBottom;

    private bool _trimLabelBelow;

    private void DrawAlloc(Graphics g)
    {
        float y = _ddrBottom + (_trimLabelBelow ? 28 : 14);
        float x0 = 20, w = Width - 40;
        var rect = new RectangleF(x0, y, w, 8);
        using (var p = RoundedRectPath(rect, 4f))
        {
            using var b = new SolidBrush(Elevated); g.FillPath(b, p);
            using var pen = new Pen(Divider); g.DrawPath(pen, p);
        }
        double total = Math.Max(1, TotalMb);
        float cx = x0;
        _segRects = new RectangleF[Slices.Count];
        var st = g.Save();
        using (var p = RoundedRectPath(rect, 4f)) g.SetClip(p);
        for (int i = 0; i < Slices.Count; i++)
        {
            var s = Slices[i];
            float sw = Math.Max(2f, (float)(s.Mb / total * w));
            if (cx + sw > x0 + w) sw = Math.Max(0, x0 + w - cx);
            _segRects[i] = new RectangleF(cx, y, sw, 8);
            using (var b = new SolidBrush(s.Color)) g.FillRectangle(b, cx, y, sw, 8);
            cx += sw;
        }
        // shimmer sweep pelan (dimatikan bila reduce motion)
        if (!ReduceMotion)
        {
            float phase = (float)(Environment.TickCount64 % 6000) / 6000f;
            float sx = x0 - w * 0.35f + phase * w * 1.7f;
            using var grad = new LinearGradientBrush(new RectangleF(sx, y, w * 0.35f, 8),
                Color.Transparent, Color.Transparent, 0f);
            grad.InterpolationColors = new ColorBlend
            {
                Positions = [0f, 0.5f, 1f],
                Colors = [Color.Transparent, WithAlpha(Color.White, 36), Color.Transparent]
            };
            g.FillRectangle(grad, sx, y, w * 0.35f, 8);
        }
        g.Restore(st);
        // ruler (lebar 64px agar "16 GB" / "32 GB" tidak terpotong di tepi kanan)
        float totalGb = (float)(TotalMb / 1024);
        using var fmtC = new StringFormat { Alignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        using var fmtL = new StringFormat { Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap };
        using var fmtR = new StringFormat { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap };
        using (var b = new SolidBrush(Ink3))
        {
            for (int i = 0; i <= 4; i++)
            {
                float gx = x0 + w * i / 4f;
                string lbl = $"{totalGb * i / 4:F0} GB";
                var f = i == 0 ? fmtL : i == 4 ? fmtR : fmtC;
                float lw = 64f;
                float rx = i == 0 ? x0 : i == 4 ? Width - 20 - lw : gx - lw / 2f;
                g.DrawString(lbl, Mono(7.1f), b, new RectangleF(rx, y + 11, lw, 14), f);
            }
        }
        _allocBottom = y + 24;
    }
    private float _allocBottom;

    private void DrawWave(Graphics g)
    {
        var rect = new RectangleF(20, _allocBottom + 4, Width - 40, Height - _allocBottom - 12);
        if (rect.Height < 16) return;
        using var p = RoundedRectPath(rect, 10f);
        using (var b = new SolidBrush(Elevated)) g.FillPath(b, p);
        using (var pen = new Pen(Divider)) g.DrawPath(pen, p);

        var data = Wave.ToArray();
        if (data.Length < 2) return;
        var st = g.Save(); g.SetClip(p);
        using (var pen = new Pen(Divider, 1f))
        {
            foreach (float f in new[] { 0.33f, 0.66f })
            {
                float gy = rect.Y + rect.Height * f;
                g.DrawLine(pen, rect.X, gy, rect.Right, gy);
            }
        }
        float Y(double v) => rect.Bottom - 6 - (float)((v - 30) / 70.0) * (rect.Height - 14);
        float dx = (rect.Width - 6) / (data.Length - 1);
        using var path = new GraphicsPath();
        for (int i = 0; i < data.Length; i++)
        {
            float x = rect.X + i * dx, yy = Y(data[i]);
            if (i == 0) path.StartFigure();
            else
            {
                float px = rect.X + (i - 1) * dx, py = Y(data[i - 1]), mx = (px + x) / 2;
                path.AddBezier(px, py, mx, py, mx, yy, x, yy);
            }
        }
        using (var pen = new Pen(Accent, 1.6f)) g.DrawPath(pen, path);
        using var fill = (GraphicsPath)path.Clone();
        fill.AddLine(rect.X + (data.Length - 1) * dx, Y(data[^1]), rect.X + (data.Length - 1) * dx, rect.Bottom);
        fill.AddLine(rect.X + (data.Length - 1) * dx, rect.Bottom, rect.X, rect.Bottom);
        fill.CloseFigure();
        using (var b = new SolidBrush(WithAlpha(Accent, 23))) g.FillPath(b, fill);
        // beacon kepala live
        if (!ReduceMotion)
        {
            float ph = (float)((Math.Sin(Environment.TickCount64 / 250.0) + 1) / 2);
            float hx = rect.X + (data.Length - 1) * dx, hy = Y(data[^1]);
            using (var b = new SolidBrush(WithAlpha(Accent, (int)(71 * (1 - ph)))))
                g.FillEllipse(b, hx - (3 + ph * 3.5f), hy - (3 + ph * 3.5f), (3 + ph * 3.5f) * 2, (3 + ph * 3.5f) * 2);
            using (var b = new SolidBrush(Accent)) g.FillEllipse(b, hx - 2.5f, hy - 2.5f, 5, 5);
        }
        g.Restore(st);
        // label digambar terakhir agar garis tidak menimpanya
        var tagSize = g.MeasureString(WaveLabel, Mono(7.1f));
        using (var b = new SolidBrush(WithAlpha(Elevated, 220)))
        {
            using var tp = RoundedRectPath(new Rectangle((int)(rect.X + 5), (int)(rect.Y + 3), (int)(tagSize.Width + 6), (int)(tagSize.Height + 2)), 3);
            g.FillPath(b, tp);
        }
        using (var b = new SolidBrush(Ink3)) g.DrawString(WaveLabel, Mono(7.1f), b, rect.X + 8, rect.Y + 5);
    }
}
