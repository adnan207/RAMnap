using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Ramnap.Core;
using Ramnap.Native;

namespace Ramnap.UI;

internal sealed class MainForm : Form
{
    private static readonly Color Bg = Color.FromArgb(30, 30, 30);
    private static readonly Color Panel = Color.FromArgb(42, 42, 42);
    private static readonly Color HeroBg = Color.FromArgb(34, 52, 54);
    private static readonly Color CardBg = Color.FromArgb(48, 52, 54);
    private static readonly Color Ink = Color.FromArgb(238, 238, 238);
    private static readonly Color Muted = Color.FromArgb(178, 178, 178);
    private static readonly Color Accent = Color.FromArgb(232, 184, 75);
    private static readonly Color StAktif = Color.FromArgb(123, 196, 127);
    private static readonly Color StSleep = Color.FromArgb(127, 179, 213);

    private readonly SnapshotService _service = new();
    private readonly AppSettings _settings;
    private readonly RamEngine _engine;
    private readonly System.Windows.Forms.Timer _timer = new();
    private IntPtr _fgHook;
    private NativeMethods.WinEventDelegate? _fgProc;
    private readonly NotifyIcon _tray = new();
    private readonly ListView _list = new();
    private readonly Panel _listEdge = new() { BackColor = Color.FromArgb(36, 36, 36), Visible = false };
    private readonly ListEmptyPainter _emptyPainter = new();
    private readonly ImageList _icons = new() { ImageSize = new Size(20, 20), ColorDepth = ColorDepth.Depth32Bit };
    private readonly Dictionary<string, int> _iconByKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ListViewItem> _itemsByKey = new(StringComparer.OrdinalIgnoreCase);
    private Font _boldFont = new("Segoe UI", 10f, FontStyle.Bold);
    private readonly TextBox _log = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.None,
        WordWrap = false, BorderStyle = BorderStyle.None
    };
    private readonly List<string> _logLines = ["Belum ada aktivitas. Aksi yang kamu lakukan akan tercatat di sini."];
    private ListViewItem? _emptyItem;
    private readonly HeroPanel _heroPanel = new();
    private readonly Label _lblSelected = new();
    private readonly RamButton _btnSleep = new();
    private readonly RamButton _btnResume = new();
    private readonly RamButton _btnTrim = new();
    private readonly RamButton _btnEco = new();
    private readonly RamButton _btnLock = new();
    private readonly DarkCheckBox _chkAuto = new();
    private readonly DarkCheckBox _chkUrgent = new();
    private readonly DarkNumericUpDown _numIdle = new();
    private readonly DarkNumericUpDown _numThreshold = new();
    private readonly TableLayoutPanel _root = new();
    private readonly Dictionary<string, NavTabButton> _tabs = new(StringComparer.OrdinalIgnoreCase);
    private Snapshot? _snapshot;
    private string? _selectedKey;
    private string _view = "Dashboard";
    private bool _exitRequested;
    private bool _wasMinimized;
    private bool _balloonShown;
    private readonly bool _startHidden;

    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RAMnap", "settings.json");

    public MainForm(bool startHidden = false)
    {
        _startHidden = startHidden;
        _settings = LoadSettings();
        _engine = new RamEngine(_settings);
        _engine.LogAdded += AddLog;

        Text = "RAMnap";
        ClientSize = new Size(1020, 640);
        MinimumSize = new Size(800, 520);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg;
        ForeColor = Ink;
        Font = new Font("Segoe UI", 9.5f);
        Icon = LoadAppIcon();

        _icons.Images.Add(new Bitmap(20, 20));

        var nav = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(26, 26, 26) };
        var brand = new PictureBox
        {
            Image = LoadBrandImage(),
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(102, 34), Location = new Point(14, 5),
            BackColor = Color.Transparent
        };
        nav.Controls.Add(brand);
        var tabRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, Width = 500, BackColor = Color.Transparent,
            WrapContents = false, Padding = new Padding(0, 7, 12, 0)
        };
        foreach (var (key, label) in new[]
        {
            ("Dashboard", "\u2302 Dashboard"), ("Proses", "\u2261 Proses"),
            ("Riwayat", "\u21BA Riwayat"), ("Pengaturan", "\u2699 Pengaturan")
        })
        {
            using var boldMeasure = new Font("Segoe UI", 9f, FontStyle.Bold);
            int tabWidth = TextRenderer.MeasureText(label, boldMeasure).Width + 28;
            var b = new NavTabButton
            {
                Text = label, AutoSize = false, Width = tabWidth, Height = 30,
                Margin = new Padding(1, 0, 1, 0), Padding = new Padding(10, 0, 10, 0)
            };
            b.Click += (_, _) => SetView(key);
            _tabs[key] = b;
            tabRow.Controls.Add(b);
        }
        nav.Controls.Add(tabRow);

        var hero = _heroPanel;
        hero.Dock = DockStyle.Fill;
        hero.RefreshClicked = () => Safe(Tick);


        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.HideSelection = false;
        _list.BackColor = Color.FromArgb(36, 36, 36);
        _list.ForeColor = Ink;
        _list.Font = new Font("Segoe UI", 9.5f);
        _list.OwnerDraw = true;
        _list.DrawColumnHeader += List_DrawColumnHeader;
        _list.DrawItem += List_DrawItem;
        _list.DrawSubItem += List_DrawSubItem;
        _list.SmallImageList = _icons;
        _list.Columns.Add("App", 180);
        _list.Columns.Add("Di RAM", 88);
        _list.Columns.Add("Proses", 76);
        _list.Columns.Add("Status", 176);
        _list.Columns.Add("Keterangan", 200);
        _list.Resize += (_, _) =>
        {
            _list.Columns[4].Width = Math.Max(120, _list.DisplayRectangle.Width - (180 + 88 + 76 + 176));
        };
        typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(_list, true);
        _boldFont = new Font(_list.Font, FontStyle.Bold);
        _emptyPainter.List = _list;
        _list.SelectedIndexChanged += (_, _) =>
        {
            _selectedKey = _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag as string : null;
            UpdateActionButtons();
        };

        var actions = new Panel { Dock = DockStyle.Fill, BackColor = Panel };
        _lblSelected.Text = "Pilih app di tabel untuk bertindak ke app itu.";
        _lblSelected.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
        _lblSelected.Dock = DockStyle.Top;
        _lblSelected.Height = 26;
        _lblSelected.Padding = new Padding(16, 6, 16, 0);
        var buttonsPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = Panel, WrapContents = true,
            Padding = new Padding(16, 10, 16, 6)
        };
        void AddBtn(RamButton b, string text, Action onClick, bool primary = false)
        {
            b.Text = text;
            b.Primary = primary;
            b.AutoSize = true;
            b.Height = 36;
            b.Padding = new Padding(8, 0, 8, 0);
            b.Margin = new Padding(0, 6, 5, 0);
            b.Click += (_, _) => Safe(onClick);
            buttonsPanel.Controls.Add(b);
        }
        AddBtn(_btnSleep, "\u263E Tidurkan", () => WithSelected(g => _engine.SuspendGroup(g, manual: true)), primary: true);
        AddBtn(_btnResume, "\u25B6 Bangunkan", () => WithSelected(g => { int n = _engine.ResumeGroup(g); AddLog($"{g.DisplayName}: {n} proses dibangunkan."); }));
        AddBtn(_btnTrim, "\u2702 Trim", () => WithSelected(g => { int n = _engine.TrimGroup(g, includeRoot: true); AddLog($"{g.DisplayName}: {n} proses di-trim (halaman idle didorong keluar RAM)."); }));
        AddBtn(_btnEco, "\u25D0 Mode hemat", () => WithSelected(g => { var rt = _engine.RuntimeFor(g.Key); _engine.SetEco(g, !rt.EcoApplied); }));
        AddBtn(_btnLock, "Kunci", () => WithSelected(g =>
        {
            if (_engine.IsLocked(g.Key)) { _settings.LockedGroups.RemoveAll(k => k.Equals(g.Key, StringComparison.OrdinalIgnoreCase)); AddLog($"{g.DisplayName} dibuka kuncinya."); }
            else { _settings.LockedGroups.Add(g.Key); AddLog($"{g.DisplayName} terkunci: tidak akan ditidurkan otomatis."); }
            SaveSettings();
        }));
        void AddGlobal(string text, Action onClick)
        {
            var b = new RamButton { Text = text, AutoSize = true, Height = 36, Padding = new Padding(8, 0, 8, 0), Margin = new Padding(12, 6, 0, 0) };
            b.Click += (_, _) => Safe(onClick);
            buttonsPanel.Controls.Add(b);
        }
        AddGlobal("\u263E Tidurkan diam", () => { Tick(); if (_snapshot != null) _engine.DeepSleepIdleNow(_snapshot); });
        AddGlobal("\u2600 Bangunkan semua", () => { if (_snapshot != null) _engine.ResumeAll(_snapshot); });
        buttonsPanel.Resize += (_, _) => Safe(() =>
        {
            if (_view != "Dashboard" || _root.RowStyles.Count < 4 || WindowState != FormWindowState.Normal) return;
            int bottom = 0;
            foreach (Control c in buttonsPanel.Controls) bottom = Math.Max(bottom, c.Bottom + c.Margin.Bottom);
            int needed = _lblSelected.Height + buttonsPanel.Padding.Top + bottom + buttonsPanel.Padding.Bottom + 8;
            if (Math.Abs(_root.RowStyles[3].Height - needed) > 0.5f) _root.RowStyles[3].Height = needed;
        });
        actions.Controls.Add(buttonsPanel);
        actions.Controls.Add(_lblSelected);

        var settings = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 6, 16, 4), BackColor = Panel };
        var cap = new Label { Text = "Pengaturan otomatis", Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = Muted, AutoSize = false, Dock = DockStyle.Top, Height = 20 };
        _chkAuto.Text = "Auto-tidurkan background";
        _chkAuto.Checked = _settings.AutoDeepSleep;
        _chkAuto.AutoSize = false;
        _chkAuto.Width = TextRenderer.MeasureText(_chkAuto.Text, _chkAuto.Font).Width + 28;
        _chkAuto.CheckedChanged += (_, _) => { _settings.AutoDeepSleep = _chkAuto.Checked; SaveSettings(); };
        _chkUrgent.Text = "Trim darurat";
        _chkUrgent.Checked = _settings.UrgentTrim;
        _chkUrgent.AutoSize = false;
        _chkUrgent.Width = TextRenderer.MeasureText(_chkUrgent.Text, _chkUrgent.Font).Width + 28;
        _chkUrgent.CheckedChanged += (_, _) => { _settings.UrgentTrim = _chkUrgent.Checked; SaveSettings(); };
        _numIdle.Minimum = 5; _numIdle.Maximum = 600; _numIdle.Value = _settings.IdleSeconds; _numIdle.Width = 58;
        _numIdle.ValueChanged += (_, _) => { _settings.IdleSeconds = (int)_numIdle.Value; SaveSettings(); Tick(); };
        _numThreshold.Minimum = 70; _numThreshold.Maximum = 98; _numThreshold.Value = _settings.RamThresholdPercent; _numThreshold.Width = 58;
        _numThreshold.ValueChanged += (_, _) => { _settings.RamThresholdPercent = (int)_numThreshold.Value; SaveSettings(); _heroPanel.Invalidate(); };
        var row = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = Color.Transparent, WrapContents = false,
            Padding = new Padding(0, 4, 0, 0), Margin = new Padding(0)
        };
        Label Mk(string t, int marginLeft = 6) => new()
        {
            Text = t, AutoSize = true,
            Margin = new Padding(marginLeft, 4, 0, 0)
        };
        _chkAuto.Margin = new Padding(0, 2, 0, 0);
        _numIdle.Margin = new Padding(6, 0, 0, 0);
        _numThreshold.Margin = new Padding(6, 0, 0, 0);
        _chkUrgent.Margin = new Padding(22, 2, 0, 0);
        row.Controls.Add(_chkAuto);
        row.Controls.Add(Mk("setelah"));
        row.Controls.Add(_numIdle);
        row.Controls.Add(Mk("detik"));
        row.Controls.Add(_chkUrgent);
        row.Controls.Add(Mk("mulai RAM"));
        row.Controls.Add(_numThreshold);
        row.Controls.Add(Mk("%"));
        settings.Controls.Add(row);
        settings.Controls.Add(cap);

        var logPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 6, 16, 8), BackColor = Bg };
        var logCap = new Label { Text = "Catatan aktivitas", Font = new Font("Segoe UI", 9f, FontStyle.Bold), ForeColor = Muted, AutoSize = true, Dock = DockStyle.Top };
        _log.BackColor = Color.FromArgb(28, 28, 28);
        _log.ForeColor = Color.FromArgb(200, 210, 200);
        _log.Font = new Font("Consolas", 8.5f);
        _log.Text = string.Join("\r\n", _logLines);
        _log.Dock = DockStyle.Fill;
        logPanel.Controls.Add(_log);
        logPanel.Controls.Add(logCap);

        _root.Dock = DockStyle.Fill;
        _root.ColumnCount = 1;
        _root.RowCount = 6;
        _root.Margin = new Padding(0);
        _root.Padding = new Padding(0);
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 124));
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        _list.Dock = DockStyle.Fill;
        _root.BackColor = Bg;
        hero.Margin = new Padding(10, 10, 10, 5);
        _list.Margin = new Padding(10, 5, 10, 5);
        actions.Margin = new Padding(10, 5, 10, 5);
        settings.Margin = new Padding(10, 5, 10, 5);
        logPanel.Margin = new Padding(10, 5, 10, 5);
        actions.Resize += (_, _) => SetRounded(actions, 12);
        settings.Resize += (_, _) => SetRounded(settings, 12);
        logPanel.Resize += (_, _) => SetRounded(logPanel, 12);
        _root.Controls.Add(nav, 0, 0);
        _root.Controls.Add(hero, 0, 1);
        _root.Controls.Add(_list, 0, 2);
        _root.Controls.Add(actions, 0, 3);
        _root.Controls.Add(settings, 0, 4);
        _root.Controls.Add(logPanel, 0, 5);
        Controls.Add(_root);
        _listEdge.Paint += (_, e) =>
        {
            int headerH = _list.Items.Count > 0 ? Math.Clamp(_list.GetItemRect(0).Top, 0, _listEdge.Height) : 28;
            using var hb = new SolidBrush(Color.FromArgb(43, 43, 43));
            e.Graphics.FillRectangle(hb, 0, 0, _listEdge.Width, headerH);
        };
        Controls.Add(_listEdge);
        _listEdge.BringToFront();
        Resize += (_, _) => UpdateListEdge();
        _list.Resize += (_, _) => UpdateListEdge();
        SetView("Dashboard");

        SetupTray();

        _fgProc = (_, _, _, _, _, _, _) => OnForegroundTouched();
        _fgHook = NativeMethods.SetForegroundHook(_fgProc);
        _timer.Interval = Math.Max(1000, _settings.SampleSeconds * 1000);
        _timer.Tick += (_, _) => Safe(Tick);
        _timer.Start();
        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized) _wasMinimized = true;
            else if (_wasMinimized && WindowState == FormWindowState.Normal && Visible)
            {
                _wasMinimized = false;
                _list.Invalidate(true);
                Safe(Tick);
            }
        };
        Shown += (_, _) =>
        {
            _emptyPainter.ReleaseHandle();
            _emptyPainter.AssignHandle(_list.Handle);
            UpdateListEdge();
            Safe(Tick);
            if (_startHidden) Hide();
        };
    }

    private void SetView(string name)
    {
        _view = name;
        void RowPct(int i) { _root.RowStyles[i].SizeType = SizeType.Percent; _root.RowStyles[i].Height = 100; }
        void RowAbs(int i, float h) { _root.RowStyles[i].SizeType = SizeType.Absolute; _root.RowStyles[i].Height = h; }
        switch (name)
        {
            case "Proses":
                RowPct(2); RowAbs(3, 0); RowAbs(4, 0); RowAbs(5, 0); break;
            case "Riwayat":
                RowAbs(2, 0); RowAbs(3, 0); RowAbs(4, 0); RowPct(5); break;
            case "Pengaturan":
                RowAbs(2, 0); RowAbs(3, 124); RowPct(4); RowAbs(5, 0); break;
            default:
                RowPct(2); RowAbs(3, 124); RowAbs(4, 72); RowAbs(5, 78); break;
        }
        foreach (var (key, b) in _tabs)
        {
            bool active = key.Equals(name, StringComparison.OrdinalIgnoreCase);
            b.Font = new Font("Segoe UI", 9f, active ? FontStyle.Bold : FontStyle.Regular);
            b.ForeColor = active ? Accent : Muted;
            b.IsActiveTab = active;
        }
    }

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
        catch {   }
        _iconByKey[g.Key] = idx;
        return idx;
    }

    private void UpdateActionButtons()
    {
        var g = SelectedGroup();
        if (g == null)
        {
            _lblSelected.Text = "Pilih app di tabel untuk bertindak ke app itu.";
            foreach (var b in new[] { _btnSleep, _btnResume, _btnTrim, _btnEco, _btnLock }) b.Enabled = false;
            return;
        }
        var rt = _engine.RuntimeFor(g.Key);
        bool sleeping = rt.SuspendedPids.Count > 0;
        _lblSelected.Text = $"{g.DisplayName}, {g.WorkingSetMb:F0} MB di RAM";
        _btnSleep.Enabled = !sleeping && !g.IsForeground;
        _btnResume.Enabled = sleeping;
        _btnTrim.Enabled = !sleeping;
        _btnEco.Enabled = true;
        _btnEco.Text = rt.EcoApplied ? "\u25D0 Eco: ON" : "\u25D0 Mode hemat";
        _btnLock.Enabled = true;
        _btnLock.Text = _engine.IsLocked(g.Key) ? "Buka kunci" : "Kunci";
    }

    private GroupInfo? SelectedGroup()
    {
        if (_snapshot == null || _selectedKey == null) return null;
        return _snapshot.Groups.FirstOrDefault(x => x.Key.Equals(_selectedKey, StringComparison.OrdinalIgnoreCase));
    }

    private static GraphicsPath RoundedRectPath(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        if (rect.Width < d || rect.Height < d) { path.AddRectangle(rect); return path; }
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void SetRounded(Control c, int radius)
    {
        if (c.Width <= radius * 2 || c.Height <= radius * 2) return;
        using var path = RoundedRectPath(new Rectangle(0, 0, c.Width, c.Height), radius);
        c.Region = new Region(path);
    }

    private sealed class HeroPanel : Panel
    {
        public string Title = "RAM Terpakai";
        public string Detail = "Memuat data\u2026";
        public int Threshold = 90;
        public int CountAktif, CountSleep, CountDiam;

        private int _percent;
        private double _displayPercent;
        private double _fromPercent;
        private long _animStart;
        private bool _firstFrame = true;
        private readonly System.Windows.Forms.Timer _animTimer = new() { Interval = 33 };
        private readonly bool _reducedMotion = !NativeMethodsReader.ClientAreaAnimationEnabled();

        public int Percent
        {
            get => _percent;
            set
            {
                _percent = Math.Clamp(value, 0, 100);
                if (_firstFrame || _reducedMotion) { _firstFrame = false; _displayPercent = _percent; return; }
                if (Math.Abs(_displayPercent - _percent) < 0.01) { _displayPercent = _percent; return; }
                _fromPercent = _displayPercent;
                _animStart = Environment.TickCount64;
                _animTimer.Start();
            }
        }
        public Action? RefreshClicked;

        private static readonly Font TitleFont = new("Segoe UI", 19f, FontStyle.Bold);
        private static readonly Font DetailFont = new("Segoe UI", 9.5f);
        private static readonly Font ValueFont = new("Segoe UI", 16f, FontStyle.Bold);
        private static readonly Font CaptionFont = new("Segoe UI", 8.5f);
        private static readonly Font RefreshFont = new("Segoe UI", 16f, FontStyle.Bold);
        private Rectangle _refreshRect;

        public HeroPanel()
        {
            DoubleBuffered = true;
            TabStop = true;
            AccessibleName = "RAM terpakai. Tekan Enter untuk memperbarui.";
            _animTimer.Tick += (_, _) =>
            {
                double t = Math.Clamp((Environment.TickCount64 - _animStart) / 300.0, 0, 1);
                if (t < 1)
                {
                    double eased = 1 - Math.Pow(1 - t, 3);
                    _displayPercent = _fromPercent + (_percent - _fromPercent) * eased;
                }
                else _displayPercent = _percent;
                Invalidate();
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!_reducedMotion && Visible) _animTimer.Start();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (_reducedMotion) return;
            if (Visible) _animTimer.Start(); else _animTimer.Stop();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            _animTimer.Stop();
            _animTimer.Dispose();
            base.OnHandleDestroyed(e);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width > 32 && Height > 32)
            {
                using var path = MainForm.RoundedRectPath(new Rectangle(0, 0, Width, Height), 16);
                Region = new Region(path);
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color baseColor = Color.FromArgb(24, 24, 24);
            float frac = Math.Clamp((float)(_displayPercent / 100.0), 0f, 1f);
            bool over = _displayPercent >= Threshold;
            Color wash = over ? Color.FromArgb(52, 40, 16) : Color.FromArgb(26, 58, 62);
            Color washMid = over ? Color.FromArgb(38, 30, 12) : Color.FromArgb(20, 44, 48);
            using (var brush = new LinearGradientBrush(ClientRectangle, wash, baseColor, LinearGradientMode.Horizontal)
            {
                InterpolationColors = new ColorBlend
                {
                    Positions = [0f, Math.Max(0.01f, frac * 0.85f), Math.Max(0.02f, frac), 1f],
                    Colors = [wash, washMid, baseColor, baseColor]
                }
            })
                g.FillRectangle(brush, ClientRectangle);
            int edgeX = (int)Math.Round(Width * frac);
            if (edgeX >= 2 && edgeX < Width)
            {
                Color edge = over ? Accent : Color.FromArgb(110, 170, 170);
                using var pen = new Pen(edge, 2f);
                g.DrawLine(pen, edgeX - 1, 0, edgeX - 1, Height);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_refreshRect.Contains(e.Location)) RefreshClicked?.Invoke();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = _refreshRect.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode is Keys.Enter or Keys.Space)
            {
                RefreshClicked?.Invoke();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            int w = Width, h = Height;
            if (w < 200 || h < 60) return;

            using var centerFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var leftFmt = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

            int gap = 10, refreshS = 48, statW = 90, statH = 56;
            int statsTotalW = statW * 3 + gap * 3 + refreshS;
            int statsX = w - statsTotalW - 16;
            int leftBlockW = Math.Max(180, statsX - 36);
            int statY = (h - statH) / 2;
            var captions = new[] { "Aktif", "Deep-sleep", "Diam" };
            var values = new[] { CountAktif.ToString(), CountSleep.ToString(), CountDiam.ToString() };
            for (int i = 0; i < 3; i++)
            {
                int x = statsX + i * (statW + gap);
                if (i > 0)
                {
                    using var pen = new Pen(Color.FromArgb(64, 64, 64));
                    g.DrawLine(pen, x - gap / 2, statY + 6, x - gap / 2, statY + statH - 6);
                }
                var r = new Rectangle(x, statY, statW, statH);
                using (var brush = new SolidBrush(Ink))
                    g.DrawString(values[i], ValueFont, brush, new RectangleF(r.X, r.Y + 2, r.Width, 28), centerFmt);
                using (var brush = new SolidBrush(Muted))
                    g.DrawString(captions[i], CaptionFont, brush, new RectangleF(r.X, r.Y + 32, r.Width, 18), centerFmt);
            }
            _refreshRect = new Rectangle(statsX + 3 * statW + 3 * gap, statY + (statH - refreshS) / 2, refreshS, refreshS);
            using (var path = MainForm.RoundedRectPath(_refreshRect, 8))
            {
                using (var brush = new SolidBrush(Color.FromArgb(48, 52, 54)))
                    g.FillPath(brush, path);
                if (Focused)
                {
                    using var pen = new Pen(Ink, 2f);
                    g.DrawPath(pen, path);
                }
            }
            using (var brush = new SolidBrush(Ink))
                g.DrawString("\u21BB", RefreshFont, brush, _refreshRect, centerFmt);

            int titleX = 16;
            string title = $"{(int)Math.Round(_displayPercent)}% {Title}";
            using (var brush = new SolidBrush(Ink))
                g.DrawString(title, TitleFont, brush, new RectangleF(titleX, 7, leftBlockW, 37), leftFmt);
            using (var brush = new SolidBrush(Muted))
                g.DrawString(Detail, DetailFont, brush, new RectangleF(titleX + 1, 45, leftBlockW, 22), leftFmt);

            int barX = titleX, barY = h - 27, barW = Math.Max(80, leftBlockW), barH = 19;
            int barCY = barY + barH / 2;
            var trackRect = new Rectangle(barX, barY, barW, barH);
            bool overBar = _displayPercent >= Threshold;
            Color gradLeft = overBar ? Color.FromArgb(120, 92, 40) : Color.FromArgb(30, 110, 124);
            Color gradRight = Color.FromArgb(176, 128, 62);
            int fillW = (int)Math.Round(barW * _displayPercent / 100.0);
            using (var trackPath = MainForm.RoundedRectPath(trackRect, barH / 2))
            {
                using (var brush = new SolidBrush(Color.FromArgb(32, 36, 38)))
                    g.FillPath(brush, trackPath);
                using var clip = MainForm.RoundedRectPath(trackRect, barH / 2);
                var state = g.Save();
                g.SetClip(clip);
                using (var grad = new LinearGradientBrush(trackRect, gradLeft, gradRight, LinearGradientMode.Horizontal))
                {
                    grad.InterpolationColors = new ColorBlend
                    {
                        Positions = [0f, 0.7f, 1f],
                        Colors = [gradLeft, gradLeft, gradRight]
                    };
                    g.FillRectangle(grad, new Rectangle(barX, barY, Math.Min(fillW, barW), barH));
                    using var dim = new SolidBrush(Color.FromArgb(120, 30, 32, 34));
                    g.FillRectangle(dim, new Rectangle(barX + Math.Min(fillW, barW), barY, barW, barH));
                }
                if (!_reducedMotion)
                {
                    double phase = Environment.TickCount64 / 1000.0 * (Math.PI * 2 / 6.0);
                    float wavelength = Math.Max(90f, barW / 2.5f);
                    var wavePts = new List<PointF>();
                    for (int x = 0; x <= barW; x += 6)
                    {
                        float y = barCY + (float)Math.Sin(x / wavelength * Math.PI * 2 + phase) * 4.5f;
                        wavePts.Add(new PointF(barX + x, y));
                    }
                    using var wavePath = new GraphicsPath();
                    wavePath.AddLines([.. wavePts]);
                    using (var dimPen = new Pen(Color.FromArgb(60, 170, 200, 205), 1.5f))
                        g.DrawPath(dimPen, wavePath);
                    var fillState = g.Save();
                    g.SetClip(new Rectangle(barX, barY, Math.Min(fillW, barW), barH));
                    using (var glowPen = new Pen(Color.FromArgb(70, 170, 235, 240), 4f))
                        g.DrawPath(glowPen, wavePath);
                    using (var wavePen = new Pen(Color.FromArgb(200, 215, 250, 252), 1.8f))
                        g.DrawPath(wavePen, wavePath);
                    g.Restore(fillState);
                }
                g.Restore(state);
                using (var border = new Pen(Color.FromArgb(78, 84, 86), 1f))
                    g.DrawPath(border, trackPath);
            }
            int tickX = barX + (int)Math.Round(barW * Math.Clamp(Threshold, 0, 100) / 100.0);
            using (var pen = new Pen(Ink, 2f))
                g.DrawLine(pen, tickX, barY - 3, tickX, barY + barH + 3);

            if (fillW > 6)
            {
                int badgeR = 15;
                int badgeX = Math.Clamp(barX + fillW, barX + badgeR, barX + barW - badgeR);
                double secs = Environment.TickCount64 / 1000.0;
                double pulse = _reducedMotion ? 0 : 0.5 + 0.5 * Math.Sin(secs * Math.PI * 2 / 5.0);
                Color glowColor = overBar ? Accent : Color.FromArgb(110, 220, 230);
                for (int i = 3; i >= 1; i--)
                {
                    int gr = badgeR + 3 + i * 3 + (int)Math.Round(pulse * 2);
                    using var gb = new SolidBrush(Color.FromArgb(10 + i * 6, glowColor));
                    g.FillEllipse(gb, badgeX - gr, barCY - gr, gr * 2, gr * 2);
                }
                var badgeRect = new Rectangle(badgeX - badgeR, barCY - badgeR, badgeR * 2, badgeR * 2);
                using (var bb = new SolidBrush(Color.FromArgb(16, 38, 44)))
                    g.FillEllipse(bb, badgeRect);
                using (var bp = new Pen(glowColor, 2.5f))
                    g.DrawEllipse(bp, badgeRect);
                using var tf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
                using var tb = new SolidBrush(Ink);
                using var badgeFont = new Font("Segoe UI", 8f, FontStyle.Bold);
                var textRect = new Rectangle(badgeX - 22, badgeRect.Y, 44, badgeRect.Height);
                g.DrawString($"{(int)Math.Round(_displayPercent)}%", badgeFont, tb, textRect, tf);
            }
        }

    }

    private static class NativeMethodsReader
    {
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref bool pvParam, uint fWinIni);

        public static bool ClientAreaAnimationEnabled()
        {
            bool enabled = true;
            try { SystemParametersInfo(0x1042, 0, ref enabled, 0); } catch { }
            return enabled;
        }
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

    private sealed class ListEmptyPainter : NativeWindow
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

    private sealed class NavTabButton : Button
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
                using var path = MainForm.RoundedRectPath(rect, 6);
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

    private sealed class DarkCheckBox : CheckBox
    {
        private bool _hover;

        public DarkCheckBox()
        {
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Panel;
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
                using var path = MainForm.RoundedRectPath(new Rectangle(0, 0, Width - 1, Height - 1), 4);
                using var pen = new Pen(Color.FromArgb(150, 150, 150));
                g.DrawPath(pen, path);
            }

            int box = 16;
            var boxRect = new Rectangle(1, (Height - box) / 2, box, box);
            bool on = CheckState == CheckState.Checked;
            Color fill = on ? Color.FromArgb(52, 44, 24) : _hover ? Color.FromArgb(51, 51, 51) : Color.FromArgb(38, 38, 38);
            Color border = on ? Accent : _hover ? Ink : Color.FromArgb(122, 122, 122);
            using (var path = MainForm.RoundedRectPath(boxRect, 4))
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

    private sealed class DarkNumericUpDown : Panel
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
            using var path = MainForm.RoundedRectPath(rect, 4);
            using (var brush = new SolidBrush(FieldBg)) g.FillPath(brush, path);
            using var pen = new Pen(Color.FromArgb(90, 90, 90));
            g.DrawPath(pen, path);
        }

        private sealed class SpinnerButton : Button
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

    private sealed class RamButton : Button
    {
        public bool Primary;
        private bool _hover, _down;

        public RamButton()
        {
            Font = new Font("Segoe UI", 9.5f);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Panel;
            FlatAppearance.MouseOverBackColor = Panel;
            FlatAppearance.MouseDownBackColor = Panel;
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

            using var path = MainForm.RoundedRectPath(rect, 8);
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

    private void SetupTray()
    {
        _tray.Icon = LoadAppIcon();
        _tray.Text = "RAMnap";
        _tray.Visible = true;

        var menu = new ContextMenuStrip();
        menu.Items.Add("Buka Dashboard", null, (_, _) => ShowFromTray());
        menu.Items.Add("Tidurkan yang diam", null, (_, _) => Safe(() => { Tick(); if (_snapshot != null) _engine.DeepSleepIdleNow(_snapshot); }));
        menu.Items.Add("Bangunkan semua", null, (_, _) => Safe(() => { Tick(); if (_snapshot != null) _engine.ResumeAll(_snapshot); }));
        menu.Items.Add("Keluar", null, (_, _) => { _exitRequested = true; Close(); });
        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => ShowFromTray();
    }

    private static Icon LoadAppIcon()
    {
        using var s = typeof(MainForm).Assembly.GetManifestResourceStream("RAMnap.ico");
        if (s == null) return SystemIcons.Application;
        using var tmp = new Icon(s, 64, 64);
        return (Icon)tmp.Clone();
    }

    private static Bitmap? LoadBrandImage()
    {
        using var s = typeof(MainForm).Assembly.GetManifestResourceStream("RAMnap-brand.png");
        return s == null ? null : new Bitmap(s);
    }

    private void OnForegroundTouched()
    {
        if (IsDisposed) return;
        uint pid = NativeMethods.GetForegroundPid();
        if (pid == 0) return;
        try { BeginInvoke(() => Safe(() => { if (_engine.WakeForForegroundPid(pid)) Tick(); })); }
        catch {   }
    }

    private void ShowFromTray()
    {
        Visible = true;
        WindowState = FormWindowState.Normal;
        Activate();
        _list.Invalidate(true);
        Safe(Tick);
    }

    private List<GroupInfo> _runtimeGroups() => _snapshot?.Groups ?? [];

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_exitRequested && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            if (!_balloonShown)
            {
                _balloonShown = true;
                try { _tray.ShowBalloonTip(3000, "RAMnap tetap berjalan di tray", "Klik ikon tray untuk membuka dashboard.", ToolTipIcon.Info); }
                catch {   }
            }
            return;
        }
        if (_snapshot != null) _engine.ResumeAll(_snapshot);
        NativeMethods.RemoveHook(_fgHook);
        _timer.Stop();
        _tray.Visible = false;
        _tray.Icon?.Dispose();
        _tray.Dispose();
        SaveSettings();
        base.OnFormClosing(e);
    }

    private void Tick()
    {
        _snapshot = _service.Capture();
        _engine.Evaluate(_snapshot);
        if (Visible && WindowState == FormWindowState.Normal) RefreshList();
        UpdateRamLabel();
        UpdateActionButtons();
    }

    private void UpdateRamLabel()
    {
        if (_snapshot == null) return;
        double totalGb = _snapshot.TotalPhysicalBytes / 1024.0 / 1024.0 / 1024.0;
        double availGb = _snapshot.AvailableBytes / 1024.0 / 1024.0 / 1024.0;
        double usedGb = totalGb - availGb;
        _heroPanel.Percent = (int)_snapshot.MemoryLoadPercent;
        _heroPanel.Title = "RAM Terpakai";
        _heroPanel.Detail = $"{usedGb:F1}/{totalGb:F0} GB terpakai, {availGb:F1} GB tersedia";
        _heroPanel.Threshold = _settings.RamThresholdPercent;
        _tray.Text = $"RAMnap, RAM {_snapshot.MemoryLoadPercent}%";
        _heroPanel.Invalidate();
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

    private void WithSelected(Action<GroupInfo> action)
    {
        var g = SelectedGroup();
        if (g == null) { AddLog("Pilih app di tabel dulu, baru tekan tombolnya."); return; }
        action(g);
        Tick();
    }

    private void AddLog(string line)
    {
        if (InvokeRequired) { BeginInvoke(() => AddLog(line)); return; }
        _logLines.Add(line);
        while (_logLines.Count > 200) _logLines.RemoveAt(0);
        _log.Text = string.Join("\r\n", _logLines);
        _log.SelectionStart = _log.Text.Length;
        _log.ScrollToCaret();
    }

    private void Safe(Action action)
    {
        try { action(); }
        catch (Exception ex) { AddLog($"Error: {ex.Message}"); }
    }

    private AppSettings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath));
                if (s != null) return s;
            }
        }
        catch {   }
        return new AppSettings();
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch {   }
    }
}
