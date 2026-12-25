using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using Ramnap.Core;
using Ramnap.Native;
using Ramnap.UI.Controls;

using static Ramnap.UI.Theme;

namespace Ramnap.UI;

internal sealed partial class MainForm : Form
{
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hWnd, string? subAppName, string? subIdList);
    [DllImport("uxtheme.dll", EntryPoint = "#135", SetLastError = true)]
    private static extern int SetPreferredAppMode(int preferredAppMode);
    [DllImport("uxtheme.dll", EntryPoint = "#136", SetLastError = true)]
    private static extern void FlushMenuThemes();
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

    private readonly SnapshotService _service = new();
    private readonly AppSettings _settings;
    private readonly RamEngine _engine;
    private readonly System.Windows.Forms.Timer _timer = new();
    private readonly System.Windows.Forms.Timer _statusPulseTimer = new() { Interval = 16 };
    private IntPtr _fgHook;
    private NativeMethods.WinEventDelegate? _fgProc;
    private readonly NotifyIcon _tray = new();
    private readonly ListView _list = new();
    private readonly Panel _listEdge = new() { BackColor = Color.FromArgb(36, 36, 36), Visible = false };
    private readonly ListEmptyPainter _emptyPainter = new();
    private readonly ImageList _icons = new() { ImageSize = new Size(38, 48), ColorDepth = ColorDepth.Depth32Bit };
    private readonly Dictionary<string, int> _iconByKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ListViewItem> _itemsByKey = new(StringComparer.OrdinalIgnoreCase);
    private Font _boldFont = new("Segoe UI", 10f, FontStyle.Bold);
    private readonly TextBox _log = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
        WordWrap = true, BorderStyle = BorderStyle.None, Padding = new Padding(0)
    };
    private readonly List<string> _logLines = [];
    private ListViewItem? _emptyItem;
    private readonly MemDeckPanel _deck = new();
    private readonly Label _lblSelectedPrefix = new();
    private readonly Label _lblSelected = new();
    private readonly RamButton _btnSleep = new();
    private readonly RamButton _btnResume = new();
    private readonly RamButton _btnTrim = new();
    private readonly RamButton _btnEco = new();
    private readonly RamButton _btnLock = new();
    private readonly ToggleSwitch _swAuto = new();
    private readonly ToggleSwitch _swTrim = new();
    private readonly Stepper _stSec = new();
    private readonly Stepper _stTrim = new();
    private bool _syncingSteppers;
    private bool _isResizing;
    private bool _isMaximizedCached;
    private bool _dwmRoundedSupported = true;

    // Titlebar
    private readonly Panel _titlebar = new();
    private readonly Panel _tabsPanel = new();
    private readonly Panel _tabInd = new() { Height = 3 };
    private readonly Dictionary<string, NavTabButton> _tabs = new(StringComparer.OrdinalIgnoreCase);
    private readonly RamButton _btnLangId = new(), _btnLangEn = new();
    private readonly ThemeToggle _themeToggle = new();
    private readonly System.Windows.Forms.Timer _tabAnim = new() { Interval = 16 };
    private float _tabFromX, _tabFromW, _tabToX, _tabToW;
    private long _tabStart;
    private bool _tabAnimInit;

    // Views
    private readonly Panel _host = new();
    private readonly Panel _viewDash = new();
    private readonly Panel _viewProc = new();
    private readonly Panel _viewHist = new();
    private readonly Panel _viewSettings = new();
    private readonly ListView _listProc = new();
    private readonly ListView _listHist = new();
    private readonly TextBox _searchProc = new();
    private readonly Dictionary<string, NavTabButton> _procPills = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, NavTabButton> _histPills = new(StringComparer.OrdinalIgnoreCase);
    private string _procFilter = "all", _histFilter = "all";
    private readonly Dictionary<string, ListViewItem> _procItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, Rectangle> _procActionRects = new();
    private readonly Dictionary<int, string> _procActionKeys = new();

    // Inspector
    private readonly Panel _inspHost = new() { AutoScroll = true };
    private readonly PictureBox _inspIco = new() { Size = new Size(34, 34), SizeMode = PictureBoxSizeMode.Zoom };
    private readonly Label _inspName = new();
    private readonly Label _inspBadge = new();
    private readonly Label _inspMb = new();
    private readonly SparklinePanel _spark = new();
    private readonly TableLayoutPanel _specGrid = new();
    private readonly Button _btnChildren = new();
    private readonly Panel _childList = new();
    private Panel? _inspPanel;
    private bool _childrenOpen = true;

    // Riwayat
    private readonly Label _hkSaved = new(), _hkSleep = new(), _hkTrim = new(), _hkAvg = new();
    private readonly HistChartPanel _histChart = new();
    private int _histRenderedCount = -1;

    // Pengaturan (dibangun ulang tiap tampil/tema/bahasa)
    private readonly FlowLayoutPanel _settingsFlow = new() { AutoScroll = true };
    private Stepper? _setStSec, _setStTrim;
    private ToggleSwitch? _setSwProtect, _setSwMotion;

    private Snapshot? _snapshot;
    private string? _selectedKey;
    private string _view = "Dashboard";
    private bool _exitRequested;
    private bool _wasMinimized;
    private bool _balloonShown;
    private readonly bool _startHidden;
    private readonly string? _startupNotice;
    private EventWaitHandle? _exitSignal;
    private RegisteredWaitHandle? _exitWait;

    private readonly string? _settingsLoadError;

    // Statistik sesi untuk deck & riwayat
    private readonly Dictionary<string, double> _prevWsMb = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _savedByKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(DateTime At, double Mb, string Kind)> _saveEvents = [];
    private readonly Dictionary<string, Queue<double>> _histByKey = new(StringComparer.OrdinalIgnoreCase);
    private double _savedTotalMb;
    private readonly Dictionary<string, Color> _colorByKey = new(StringComparer.OrdinalIgnoreCase);

    public MainForm(bool startHidden = false, string? startupNotice = null)
    {
        _startHidden = startHidden;
        _startupNotice = startupNotice;
        (_settings, _settingsLoadError) = AppSettingsStore.Load();
        Theme.Apply(_settings.ThemeName, _settings.AccentName);
        _engine = new RamEngine(_settings);
        _engine.LogAdded += AddLog;

        Text = "RAMnap";
        ClientSize = new Size(1180, 780);
        MinimumSize = new Size(980, 640);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Canvas;
        ForeColor = Ink;
        Font = Ui(9.5f);
        Icon = LoadAppIcon();
        DoubleBuffered = true;

        _icons.Images.Add(new Bitmap(38, 48));
        _boldFont = Ui(9.5f, FontStyle.Bold);

        BuildTitlebar();
        BuildDashboard();
        BuildProcView();
        BuildHistView();
        BuildSettingsShell();

        _host.Dock = DockStyle.Fill;
        _host.BackColor = Canvas;
        _host.Controls.Add(_viewSettings);
        _host.Controls.Add(_viewHist);
        _host.Controls.Add(_viewProc);
        _host.Controls.Add(_viewDash);
        foreach (Control v in _host.Controls) { v.Dock = DockStyle.Fill; v.BackColor = Canvas; }
        // Docking WinForms dimulai dari bawah z-order (terakhir ditambahkan):
        // Fill harus ditambahkan pertama agar Top dicangkul lebih dulu.
        Controls.Add(_host);
        Controls.Add(_titlebar);
        BuildResizeEdges();

        SetupTray();
        InitUpdates();

        _fgProc = (_, _, _, _, _, _, _) => OnForegroundTouched();
        _fgHook = NativeMethods.SetForegroundHook(_fgProc);

        _exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, AppSignals.ExitRequested);
        _exitWait = ThreadPool.RegisterWaitForSingleObject(_exitSignal, (_, _) =>
        {
            try { BeginInvoke(() => { _exitRequested = true; Close(); }); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[MainForm] gagal memproses sinyal --exit: {ex.Message}"); }
        }, null, Timeout.Infinite, false);
        _timer.Interval = Math.Max(1000, _settings.SampleSeconds * 1000);
        _timer.Tick += (_, _) => Safe(Tick);
        _timer.Start();
        _statusPulseTimer.Tick += (_, _) =>
        {
            if (_isResizing || _settings.ReduceMotion || !Visible || WindowState == FormWindowState.Minimized) return;
            if (_view == "Dashboard") _list.Invalidate();
            else if (_view == T("tab_proc")) _listProc.Invalidate();
        };
        _statusPulseTimer.Start();
        ResizeBegin += (_, _) => { _isResizing = true; _deck.SuspendLayout(); };
        ResizeEnd += (_, _) =>
        {
            _isResizing = false;
            _deck.ResumeLayout(true);
            RenderInspector();
            UpdateListEdge();
            Invalidate(true);
        };
        Resize += (_, _) =>
        {
            CloseThemeCurtain();
            if (WindowState == FormWindowState.Minimized) _wasMinimized = true;
            else if (_wasMinimized && WindowState == FormWindowState.Normal && Visible)
            {
                _wasMinimized = false;
                _list.Invalidate(true);
                Safe(Tick);
            }
            bool maxNow = WindowState == FormWindowState.Maximized;
            if (maxNow != _isMaximizedCached)
            {
                _isMaximizedCached = maxNow;
                ApplyWindowCorners();
            }
            else if (!_dwmRoundedSupported && !maxNow)
            {
                SetRounded(this, 14);
            }
            LayoutTabs(animate: false);
            if (!_isResizing) UpdateListEdge();
        };
        Shown += (_, _) =>
        {
            ApplyWindowCorners();
            _emptyPainter.ReleaseHandle();
            _emptyPainter.AssignHandle(_list.Handle);
            _deck.Kick();
            if (_startupNotice != null) AddLog(_startupNotice);
            if (_settingsLoadError != null) AddLog(_settingsLoadError);
            ApplyLanguage();
            ApplyThemeWalk(this);
            SetView("Dashboard");
            Safe(Tick);
            ApplyScrollThemes();
            Invalidate(true);
            Update();
            if (_startHidden) Hide();
            MaybeAutoCheckUpdates();
        };
    }

    private void ApplyWindowCorners()
    {
        if (!IsHandleCreated) return;
        bool max = WindowState == FormWindowState.Maximized;
        // DWMWA_WINDOW_CORNER_PREFERENCE (33): 2 = DWMWCP_ROUND, 1 = DWMWCP_DONOTROUND
        int cornerPref = max ? 1 : 2;
        int hr = DwmSetWindowAttribute(Handle, 33, ref cornerPref, sizeof(int));
        if (hr == 0)
        {
            _dwmRoundedSupported = true;
            Region = null;
        }
        else
        {
            _dwmRoundedSupported = false;
            if (max) Region = null;
            else SetRounded(this, 14);
        }
    }

    // ---------- Titlebar ----------

    private void BuildTitlebar()
    {
        _titlebar.Dock = DockStyle.Top;
        _titlebar.Height = 52;
        _titlebar.BackColor = Surface;
        _titlebar.Tag = "surface";
        _titlebar.Paint += (_, e) =>
        {
            using (var b = new SolidBrush(Surface)) e.Graphics.FillRectangle(b, _titlebar.ClientRectangle);
            using var p = new Pen(Border); e.Graphics.DrawLine(p, 0, _titlebar.Height - 1, _titlebar.Width, _titlebar.Height - 1);
        };
        _titlebar.Resize += (_, _) => _titlebar.Invalidate();

        var brandPanel = new Panel { Dock = DockStyle.Left, Width = 150, BackColor = Surface };
        var ico = new PictureBox { Image = LoadAppIcon()?.ToBitmap(), Size = new Size(26, 26), Location = new Point(16, 13), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Surface };
        // Satu panel digambar manual agar "RAM" tebal dan "nap" abu rapat tanpa celah.
        var brandText = new Panel { Location = new Point(48, 15), Size = new Size(84, 24), BackColor = Surface };
        var boldF = Ui(10.5f, FontStyle.Bold);
        var regF = Ui(10.5f);
        brandText.Paint += (_, e) =>
        {
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            using var b1 = new SolidBrush(Ink);
            using var b2 = new SolidBrush(Ink2);
            e.Graphics.DrawString("RAM", boldF, b1, 0, 2);
            float w = e.Graphics.MeasureString("RAM", boldF).Width;
            e.Graphics.DrawString("nap", regF, b2, w - 6, 2);
        };
        brandPanel.Controls.Add(ico); brandPanel.Controls.Add(brandText);
        _tabsPanel.Dock = DockStyle.Fill;
        _tabsPanel.BackColor = Surface;
        _tabsPanel.Paint += (_, e) => { using var b = new SolidBrush(Surface); e.Graphics.FillRectangle(b, _tabsPanel.ClientRectangle); };
        _tabInd.BackColor = Accent;
        _tabInd.Resize += (_, _) => SetRounded(_tabInd, 2);
        _tabsPanel.Controls.Add(_tabInd);
        foreach (var key in new[] { "Dashboard", "Proses", "Riwayat", "Pengaturan" })
        {
            var b = new NavTabButton
            {
                Height = 52, Tag = "tab:" + key,
                Text = key switch { "Dashboard" => T("tab_dash"), "Proses" => T("tab_proc"), "Riwayat" => T("tab_hist"), _ => T("tab_set") }
            };
            b.Click += (_, _) => SetView(key);
            _tabs[key] = b;
            _tabsPanel.Controls.Add(b);
        }
        _tabsPanel.Resize += (_, _) => LayoutTabs(animate: false);
        _titlebar.Controls.Add(_tabsPanel);
        _titlebar.Controls.Add(brandPanel);

        var right = new Panel { Dock = DockStyle.Right, Width = 368, BackColor = Surface };
        // tombol jendela di tepi kanan — lebar sama rata (46px × 3 = 138px), tinggi 51px (di atas border 1px titlebar)
        var winBtns = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 138, WrapContents = false, Padding = new Padding(0), Margin = new Padding(0), BackColor = Surface };
        var btnMin = new WinButton(WinButton.Kind.Min) { Width = 46, Height = 51 };
        var btnMax = new WinButton(WinButton.Kind.Max) { Width = 46, Height = 51 };
        var btnClose = new WinButton(WinButton.Kind.Close) { Width = 46, Height = 51 };
        btnMin.Click += (_, _) => WindowState = FormWindowState.Minimized;
        btnMax.Click += (_, _) => WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        btnClose.Click += (_, _) => Close();
        _maxBtn = btnMax;
        winBtns.Controls.Add(btnMin); winBtns.Controls.Add(btnMax); winBtns.Controls.Add(btnClose);
        right.Controls.Add(winBtns);

        var cluster = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 220, WrapContents = false, BackColor = Surface, Padding = new Padding(0, 12, 0, 0) };
        var pillBack = new Panel { Width = 62, Height = 28, Margin = new Padding(0, 0, 8, 0), BackColor = Surface, Tag = "surface" };
        pillBack.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new SolidBrush(Surface)) e.Graphics.FillRectangle(bg, pillBack.ClientRectangle);
            using var p = RoundedRectPath(new RectangleF(0.5f, 0.5f, pillBack.Width - 2f, pillBack.Height - 2f), 9f);
            using (var fb = new SolidBrush(Elevated)) e.Graphics.FillPath(fb, p);
            using var pen = new Pen(Border, 1f); e.Graphics.DrawPath(pen, p);
        };
        _btnLangId.Text = "ID"; _btnLangId.Width = 28; _btnLangId.Height = 22; _btnLangId.Location = new Point(3, 3); _btnLangId.Ghost = true; _btnLangId.Font = Ui(8f, FontStyle.Bold);
        _btnLangEn.Text = "EN"; _btnLangEn.Width = 28; _btnLangEn.Height = 22; _btnLangEn.Location = new Point(31, 3); _btnLangEn.Ghost = true; _btnLangEn.Font = Ui(8f, FontStyle.Bold);
        _btnLangId.Click += (_, _) => SetLanguage("id");
        _btnLangEn.Click += (_, _) => SetLanguage("en");
        pillBack.Controls.Add(_btnLangId); pillBack.Controls.Add(_btnLangEn);
        cluster.Controls.Add(pillBack);

        _themeToggle.Location = new Point(0, 0);
        _themeToggle.Margin = new Padding(0, -1, 8, 0);
        _themeToggle.ReduceMotion = _settings.ReduceMotion;
        _themeToggle.SnapToState(Light);
        _themeToggle.Toggled += (_, _) => SetTheme(_themeToggle.IsLight ? "light" : "dark", fromToggle: true);
        cluster.Controls.Add(_themeToggle);

        var btnRefresh = new RamButton { Text = "\u21BB", Width = 28, Height = 28, Ghost = true, Margin = new Padding(0, 0, 0, 0) };
        btnRefresh.Font = Ui(11f);
        btnRefresh.Click += (_, _) => Safe(Tick);
        cluster.Controls.Add(btnRefresh);
        right.Controls.Add(cluster);
        _titlebar.Controls.Add(right);

        // drag untuk memindah jendela borderless + dblclick gelar
        void DragStart(object? s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (WindowState == FormWindowState.Maximized) return;
            ReleaseCapture();
            SendMessage(Handle, 0xA1, 2, 0);
        }
        brandPanel.MouseDown += DragStart;
        _tabsPanel.MouseDown += DragStart;
        _titlebar.MouseDown += DragStart;
        _titlebar.DoubleClick += (_, _) => WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        brandPanel.DoubleClick += (_, _) => WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;

        _tabAnim.Tick += (_, _) =>
        {
            _tabsPanel.Invalidate();
            double p = Math.Clamp((Environment.TickCount64 - _tabStart) / 360.0, 0, 1);
            // Smooth cubic ease-in-out
            double e2 = p < 0.5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2;
            _tabInd.Location = new Point((int)(_tabFromX + (_tabToX - _tabFromX) * e2), _tabsPanel.Height - 3);
            _tabInd.Width = Math.Max(1, (int)(_tabFromW + (_tabToW - _tabFromW) * e2));
            if (p >= 1) _tabAnim.Stop();
        };
    }
    private WinButton? _maxBtn;

    private void BuildResizeEdges()
    {
        // Gunakan native Win32 WM_NCLBUTTONDOWN agar resize ditangani langsung oleh DWM
        // (60/120fps mulus tanpa tearing/kotak hitam saat digeser).
        void Edge(DockStyle dock, Cursor cursor, int hitTestCode)
        {
            var p = new Panel { BackColor = Surface, Cursor = cursor };
            p.MouseDown += (_, e) =>
            {
                if (e.Button != MouseButtons.Left || WindowState == FormWindowState.Maximized) return;
                ReleaseCapture();
                SendMessage(Handle, 0x00A1 /* WM_NCLBUTTONDOWN */, (IntPtr)hitTestCode, IntPtr.Zero);
            };
            Controls.Add(p);
            p.BringToFront();
            p.Tag = "edge:" + dock;
            PositionEdge(p, dock);
        }
        Shown += (_, _) => { foreach (Control c in Controls) if (c.Tag is string t && t.StartsWith("edge:")) PositionEdge(c, Enum.Parse<DockStyle>(t[5..])); };
        Resize += (_, _) => { foreach (Control c in Controls) if (c.Tag is string t && t.StartsWith("edge:")) PositionEdge(c, Enum.Parse<DockStyle>(t[5..])); };
        Edge(DockStyle.Left, Cursors.SizeWE, 10 /* HTLEFT */);
        Edge(DockStyle.Right, Cursors.SizeWE, 11 /* HTRIGHT */);
        Edge(DockStyle.Top, Cursors.SizeNS, 12 /* HTTOP */);
        Edge(DockStyle.Bottom, Cursors.SizeNS, 15 /* HTBOTTOM */);
    }

    private void PositionEdge(Control p, DockStyle dock)
    {
        const int t = 3;
        p.Bounds = dock switch
        {
            DockStyle.Left => new Rectangle(0, 0, t, Height),
            DockStyle.Right => new Rectangle(Width - t, 52, t, Math.Max(0, Height - 52)),
            DockStyle.Top => new Rectangle(0, 0, Width, t),
            _ => new Rectangle(0, Height - t, Width, t),
        };
    }

    private sealed class WinButton : Button
    {
        public enum Kind { Min, Max, Close }
        private readonly Kind _kind;
        private bool _hover;
        public WinButton(Kind kind)
        {
            _kind = kind; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
            BackColor = Surface; DoubleBuffered = true; TabStop = false; Margin = Padding.Empty;
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = _hover ? (_kind == Kind.Close ? Color.FromArgb(196, 43, 28) : Hover) : Surface;
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, ClientRectangle);
            Color fg = _hover && _kind == Kind.Close ? Color.White : Ink2;
            using var pen = new Pen(fg, 1.25f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            float cx = Width / 2f, cy = Height / 2f;
            switch (_kind)
            {
                case Kind.Min: g.DrawLine(pen, cx - 5f, cy, cx + 5f, cy); break;
                case Kind.Max:
                    if (Parent?.Parent is Form f && f.WindowState == FormWindowState.Maximized)
                    {
                        g.DrawRectangle(pen, cx - 4.5f, cy - 2.5f, 7f, 7f);
                        g.DrawLine(pen, cx - 2f, cy - 4.5f, cx + 4.5f, cy - 4.5f);
                        g.DrawLine(pen, cx + 4.5f, cy - 4.5f, cx + 4.5f, cy + 2f);
                    }
                    else g.DrawRectangle(pen, cx - 4.5f, cy - 4.5f, 9f, 9f);
                    break;
                default:
                    g.DrawLine(pen, cx - 4.5f, cy - 4.5f, cx + 4.5f, cy + 4.5f);
                    g.DrawLine(pen, cx + 4.5f, cy - 4.5f, cx - 4.5f, cy + 4.5f);
                    break;
            }
        }
    }

    private void LayoutTabs(bool animate)
    {
        if (_tabsPanel.ClientSize.Width <= 0) return;
        int total = 0;
        foreach (var b in _tabs.Values)
        {
            int w = TextRenderer.MeasureText(b.Text, b.Font).Width + 28;
            b.Width = w; total += w;
        }
        int x = Math.Max(8, (_tabsPanel.Width - total) / 2);
        NavTabButton? active = null;
        foreach (var (key, b) in _tabs)
        {
            b.Location = new Point(x, 0);
            b.Height = _tabsPanel.Height;
            if (key.Equals(_view, StringComparison.OrdinalIgnoreCase)) active = b;
            x += b.Width;
        }
        if (active == null) { _tabInd.Width = 0; return; }
        float toX = active.Location.X, toW = active.Width;
        if (!animate || _settings.ReduceMotion || !_tabAnimInit)
        {
            _tabAnimInit = true;
            _tabInd.Location = new Point((int)toX, _tabsPanel.Height - 3);
            _tabInd.Width = (int)toW;
            _tabFromX = toX; _tabFromW = toW;
            return;
        }
        _tabFromX = _tabInd.Location.X; _tabFromW = _tabInd.Width;
        _tabToX = toX; _tabToW = toW;
        _tabStart = Environment.TickCount64;
        _tabAnim.Start();
    }

    // ---------- Dashboard ----------

    private void BuildDashboard()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = new Padding(0), Padding = new Padding(0),
            BackColor = Canvas, Tag = "canvas"
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 236));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 118));
        _viewDash.Controls.Add(root);

        _deck.Dock = DockStyle.Fill;
        _deck.Margin = new Padding(0);
        root.Controls.Add(_deck, 0, 0);

        // Action bar (padding top/bottom 1px supaya garis border 1px utuh dari ujung ke ujung)
        var actionBar = new Panel { Dock = DockStyle.Fill, BackColor = Canvas, Tag = "canvas", Padding = new Padding(0, 1, 0, 1) };
        actionBar.Paint += (_, e) => { using var p = new Pen(Border); e.Graphics.DrawLine(p, 0, 0, actionBar.Width, 0); e.Graphics.DrawLine(p, 0, actionBar.Height - 1, actionBar.Width, actionBar.Height - 1); };
        actionBar.Resize += (_, _) => actionBar.Invalidate();
        var leftFlow = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, BackColor = Canvas, Tag = "canvas", Padding = new Padding(20, 9, 0, 0) };
        _lblSelectedPrefix.Tag = "target";
        _lblSelectedPrefix.AutoSize = true; _lblSelectedPrefix.Margin = new Padding(0, 6, 4, 0);
        _lblSelectedPrefix.Font = Ui(8.6f); _lblSelectedPrefix.ForeColor = Ink3;
        _lblSelected.Tag = "target_name";
        _lblSelected.AutoSize = true; _lblSelected.Margin = new Padding(0, 6, 10, 0);
        _lblSelected.Font = Ui(8.6f, FontStyle.Bold); _lblSelected.ForeColor = Ink;
        leftFlow.Controls.Add(_lblSelectedPrefix);
        leftFlow.Controls.Add(_lblSelected);
        void AddBtn(RamButton b, string tagKey, Action onClick)
        {
            b.Text = T(tagKey);
            b.Height = 29; b.AutoSize = true; b.Padding = new Padding(10, 0, 10, 0); b.Margin = new Padding(0, 0, 6, 0);
            b.Tag = "i18n:" + tagKey;
            b.Click += (_, _) => Safe(onClick);
            leftFlow.Controls.Add(b);
        }
        AddBtn(_btnSleep, "act_sleep", () => WithSelected(g => _engine.SuspendGroup(g, manual: true)));
        AddBtn(_btnResume, "act_wake", () => WithSelected(g => { int n = _engine.ResumeGroup(g); EnqueueLogUi($"{g.DisplayName}: {n} proses dibangunkan."); }));
        AddBtn(_btnTrim, "act_trim", () => WithSelected(g =>
        {
            double before = g.WorkingSetMb;
            int n = _engine.TrimGroup(g, includeRoot: true);
            EnqueueLogUi($"{g.DisplayName}: {n} proses di-trim.");
            Tick();
            var after = SelectedGroup();
            if (after != null) RecordSaved(g.Key, before - after.WorkingSetMb, "trim");
        }));
        AddBtn(_btnEco, "act_eco", () => WithSelected(g => { var rt = _engine.RuntimeFor(g.Key); _engine.SetEco(g, !rt.EcoApplied); }));
        AddBtn(_btnLock, "act_lock", () => WithSelected(g =>
        {
            if (_engine.IsLocked(g.Key)) { _settings.LockedGroups.RemoveAll(k => k.Equals(g.Key, StringComparison.OrdinalIgnoreCase)); EnqueueLogUi($"{g.DisplayName} dibuka kuncinya."); }
            else { _settings.LockedGroups.Add(g.Key); EnqueueLogUi($"{g.DisplayName} terkunci: tidak akan ditidurkan otomatis."); }
            SaveSettings();
        }));
        actionBar.Controls.Add(leftFlow);

        var rightFlow = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Canvas, Tag = "canvas", Padding = new Padding(0, 9, 20, 0) };
        var btnSleepIdle = new RamButton { Primary = true, AutoSize = true, Padding = new Padding(10, 0, 10, 0), Margin = new Padding(0, 0, 6, 0), Tag = "i18n:act_sleep_idle", Text = T("act_sleep_idle") };
        btnSleepIdle.Click += (_, _) => Safe(() => { Tick(); if (_snapshot != null) _engine.DeepSleepIdleNow(_snapshot); });
        var btnWakeAll = new RamButton { Ghost = true, AutoSize = true, Padding = new Padding(10, 0, 10, 0), Margin = new Padding(0, 0, 0, 0), Tag = "i18n:act_wake_all", Text = T("act_wake_all") };
        btnWakeAll.Click += (_, _) => Safe(() => { if (_snapshot != null) _engine.ResumeAll(_snapshot); });
        rightFlow.Controls.Add(btnSleepIdle); rightFlow.Controls.Add(btnWakeAll);
        actionBar.Controls.Add(rightFlow);
        root.Controls.Add(actionBar, 0, 1);

        // Split table | inspector
        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0), Padding = new Padding(0), BackColor = Canvas, Tag = "canvas" };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        root.Controls.Add(split, 0, 2);

        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.HideSelection = false;
        _list.BackColor = Canvas;
        _list.ForeColor = Ink;
        _list.BorderStyle = BorderStyle.None;
        _list.Font = Ui(9.5f);
        _list.OwnerDraw = true;
        _list.DrawColumnHeader += List_DrawColumnHeader;
        _list.DrawItem += List_DrawItem;
        _list.DrawSubItem += List_DrawSubItem;
        _list.MouseMove += List_MouseMove;
        _list.MouseLeave += (_, _) =>
        {
            if (_hoverRowIndex >= 0) { _hoverRowIndex = -1; _list.Invalidate(); }
        };
        _list.SmallImageList = _icons;
        _list.Columns.Add(T("col_app"), 196);
        _list.Columns.Add(T("col_ram"), 96);
        _list.Columns.Add(T("col_proc"), 76);
        _list.Columns.Add(T("col_status"), 162);
        _list.Columns.Add(T("col_desc"), 220);
        _list.Resize += (_, _) =>
        {
            int rest = _list.DisplayRectangle.Width - 530;
            _list.Columns[4].Width = Math.Max(0, rest);
            UpdateListEdge();
        };
        typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(_list, true);
        _emptyPainter.List = _list;
        _list.SelectedIndexChanged += (_, _) =>
        {
            _selectedKey = _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag as string : null;
            UpdateActionButtons();
            RenderInspector();
        };
        _list.Dock = DockStyle.Fill;
        _list.Margin = new Padding(0);
        split.Controls.Add(_list, 0, 0);

        BuildInspector(split);

        // Bottom dock
        var dock = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0), Padding = new Padding(0), BackColor = Surface, Tag = "surface" };
        dock.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        dock.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        dock.Paint += (_, e) => { using var p = new Pen(Border); e.Graphics.DrawLine(p, 0, 0, dock.Width, 0); };
        dock.Resize += (_, _) => dock.Invalidate();
        root.Controls.Add(dock, 0, 3);

        var autoPane = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Tag = "surface", Padding = new Padding(20, 10, 16, 8) };
        var cap = new Label { Text = T("auto_title"), Tag = "i18n:auto_title", Font = Ui(8.25f, FontStyle.Bold), ForeColor = Ink2, Dock = DockStyle.Top, Height = 18 };
        // Dock.Top WinForms menumpuk dari kontrol terakhir ditambahkan, jadi
        // urutan visual cap -> auto -> trim membutuhkan penambahan terbalik.
        autoPane.Controls.Add(BuildAutoRow(_swTrim, "auto_trim_lbl", "start_at", _stTrim, null, () => { _settings.UrgentTrim = _swTrim.Value; SaveSettings(); }, v => { _settings.RamThresholdPercent = v; SaveSettings(); SyncSteppers(_stTrim, _setStTrim, v); _deck.Invalidate(); }));
        autoPane.Controls.Add(BuildAutoRow(_swAuto, "auto_sleep_lbl", "after_lbl", _stSec, "sec_lbl", () => { _settings.AutoDeepSleep = _swAuto.Value; SaveSettings(); }, v => { _settings.IdleSeconds = v; SaveSettings(); SyncSteppers(_stSec, _setStSec, v); Safe(Tick); }));
        autoPane.Controls.Add(cap);
        dock.Controls.Add(autoPane, 0, 0);

        var logPane = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Tag = "surface", Padding = new Padding(16, 8, 16, 10) };
        logPane.Paint += (_, e) => { using var p = new Pen(Border); e.Graphics.DrawLine(p, 0, 0, 0, logPane.Height); };
        logPane.Resize += (_, _) => logPane.Invalidate();
        var logHead = new Panel { Dock = DockStyle.Top, Height = 26, BackColor = Surface };
        var logCap = new Label { Text = T("log_title"), Tag = "i18n:log_title", Font = Ui(8.25f, FontStyle.Bold), ForeColor = Ink2, AutoSize = true, Location = new Point(0, 5) };
        var btnCopy = new RamButton { Text = T("btn_copy"), Tag = "i18n:btn_copy", Ghost = true, AutoSize = true, Height = 22, Padding = new Padding(8, 0, 8, 0), Margin = new Padding(0, 2, 4, 0) };
        btnCopy.Click += (_, _) => Safe(() =>
        {
            Clipboard.SetText(string.Join("\r\n", _logLines));
            EnqueueLogUi(T("log_copied"));
        });
        var btnClear = new RamButton { Text = T("btn_clear"), Tag = "i18n:btn_clear", Ghost = true, AutoSize = true, Height = 22, Padding = new Padding(8, 0, 8, 0), Margin = new Padding(0, 2, 0, 0) };
        btnClear.Click += (_, _) => { _logLines.Clear(); _log.Clear(); _histRenderedCount = -1; };
        var logBtns = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Surface, Padding = new Padding(0), Margin = new Padding(0) };
        logBtns.Controls.Add(btnCopy); logBtns.Controls.Add(btnClear);
        logHead.Controls.Add(logCap); logHead.Controls.Add(logBtns);
        _log.BackColor = Surface;
        _log.ForeColor = Ink2;
        _log.Font = Mono(8.6f);
        _log.Dock = DockStyle.Fill;
        _log.Tag = "surface";
        _log.Text = T("log_empty");
        logPane.Controls.Add(_log);
        logPane.Controls.Add(logHead);
        dock.Controls.Add(logPane, 1, 0);

        _swAuto.Value = _settings.AutoDeepSleep;
        _swTrim.Value = _settings.UrgentTrim;
        _stSec.Min = 10; _stSec.Max = 600; _stSec.Step = 10; _stSec.Value = _settings.IdleSeconds;
        _stTrim.Min = 60; _stTrim.Max = 98; _stTrim.Step = 5; _stTrim.Value = _settings.RamThresholdPercent;
        _deck.SliceClicked += key => { _selectedKey = key; Safe(Tick); RenderInspector(); };
    }

    private Control BuildAutoRow(ToggleSwitch sw, string lblKey, string midKey, Stepper stepper, string? unitKey, Action onToggle, Action<int> onStep)
    {
        var row = new Panel { Dock = DockStyle.Top, Height = 28, BackColor = Surface };
        var left = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, BackColor = Surface, Padding = new Padding(0, 4, 0, 0) };
        sw.Margin = new Padding(0, 0, 8, 0);
        var lbl = new Label { Text = T(lblKey), Tag = "i18n:" + lblKey, Font = Ui(9f), ForeColor = Ink, AutoSize = true, Margin = new Padding(0, 2, 0, 0) };
        left.Controls.Add(sw); left.Controls.Add(lbl);
        row.Controls.Add(left);
        var right = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Surface, Padding = new Padding(0, 1, 0, 0) };
        var mid = new Label { Text = T(midKey), Tag = "i18n:" + midKey, Font = Ui(9f), ForeColor = Ink2, AutoSize = true, Margin = new Padding(0, 5, 6, 0) };
        // Lebar satuan dibuat seragam agar kedua stepper ("60" dan "90") sejajar lurus vertikal.
        var unit = unitKey == null
            ? new Label { Text = "%", Font = Ui(9f), ForeColor = Ink2, AutoSize = false, Width = 34, Height = 24, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(6, 1, 0, 0) }
            : new Label { Text = T(unitKey), Tag = "i18n:" + unitKey, Font = Ui(9f), ForeColor = Ink2, AutoSize = false, Width = 34, Height = 24, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(6, 1, 0, 0) };
        right.Controls.Add(mid); right.Controls.Add(stepper); right.Controls.Add(unit);
        row.Controls.Add(right);
        sw.CheckedChanged += (_, _) => { if (!_syncingSteppers) onToggle(); };
        stepper.ValueChanged += (_, _) => { if (!_syncingSteppers) onStep(stepper.Value); };
        return row;
    }

    private void SyncSteppers(Stepper primary, Stepper? secondary, int v)
    {
        _syncingSteppers = true;
        try
        {
            if (secondary != null && secondary.Value != v) secondary.Value = v;
            if (primary.Value != v) primary.Value = v;
        }
        finally { _syncingSteppers = false; }
    }

    private void BuildInspector(TableLayoutPanel split)
    {
        var insp = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Tag = "surface", Padding = new Padding(16, 12, 16, 10), AutoScroll = false };
        _inspPanel = insp;
        insp.Paint += (_, e) => { using var p = new Pen(Border); e.Graphics.DrawLine(p, 0, 0, 0, insp.Height); };
        insp.Resize += (_, _) => insp.Invalidate();
        split.Controls.Add(insp, 1, 0);

        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Surface, Padding = new Padding(0) };
        insp.Controls.Add(flow);
        _inspHost.Visible = false;

        var head = new Panel { Height = 48, BackColor = Surface, Margin = new Padding(0, 0, 0, 8) };
        _inspIco.Location = new Point(0, 6);
        _inspIco.BackColor = Elevated;
        var nameBox = new Panel { Location = new Point(44, 0), Width = 180, Height = 48, BackColor = Surface };
        _inspName.Font = Ui(10.5f, FontStyle.Bold); _inspName.ForeColor = Ink; _inspName.AutoSize = true; _inspName.Location = new Point(0, 1);
        _inspBadge.Font = Ui(8.25f, FontStyle.Bold); _inspBadge.AutoSize = false; _inspBadge.Location = new Point(0, 24); _inspBadge.Size = new Size(120, 22); _inspBadge.TextAlign = ContentAlignment.MiddleCenter;
        _inspBadge.BackColor = Surface;
        _inspBadge.Paint += (_, e) =>
        {
            if (_inspBadge.Width <= 4 || _inspBadge.Height <= 4) return;
            var gr = e.Graphics;
            gr.SmoothingMode = SmoothingMode.AntiAlias;
            gr.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            using (var bg = new SolidBrush(Surface)) gr.FillRectangle(bg, _inspBadge.ClientRectangle);
            var pill = new RectangleF(0.5f, 0.5f, _inspBadge.Width - 2f, _inspBadge.Height - 2f);
            Color fg = _inspBadge.ForeColor;
            using (var p = RoundedRectPath(pill, pill.Height / 2f))
            {
                using var fb = new SolidBrush(WithAlpha(fg, 34)); gr.FillPath(fb, p);
                using var pen = new Pen(WithAlpha(fg, 95), 1f); gr.DrawPath(pen, p);
            }
            using (var db = new SolidBrush(fg)) gr.FillEllipse(db, 9f, pill.Y + (pill.Height - 6f) / 2f, 6f, 6f);
            using var fmt = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
            using var tb = new SolidBrush(fg);
            gr.DrawString(_inspBadge.Text, _inspBadge.Font, tb, new RectangleF(19f, 0f, Math.Max(4f, _inspBadge.Width - 26f), _inspBadge.Height), fmt);
        };
        nameBox.Controls.Add(_inspName); nameBox.Controls.Add(_inspBadge);
        _inspMb.Font = Mono(12f, FontStyle.Bold); _inspMb.ForeColor = Ink; _inspMb.AutoSize = true;
        head.Controls.Add(_inspIco); head.Controls.Add(nameBox); head.Controls.Add(_inspMb);
        head.Resize += (_, _) => { _inspMb.Location = new Point(Math.Max(50, head.Width - _inspMb.Width - 2), 6); nameBox.Width = Math.Max(60, _inspMb.Location.X - 50); };
        flow.Controls.Add(head);

        _spark.Height = 50;
        _spark.Margin = new Padding(0, 0, 0, 10);
        flow.Controls.Add(_spark);

        _specGrid.ColumnCount = 3; _specGrid.RowCount = 2;
        _specGrid.BackColor = Divider;
        _specGrid.Padding = new Padding(1);
        _specGrid.Margin = new Padding(0, 0, 0, 10);
        _specGrid.Height = 68;
        for (int i = 0; i < 3; i++) _specGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        for (int i = 0; i < 2; i++) _specGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));
        flow.Controls.Add(_specGrid);

        _btnChildren.FlatStyle = FlatStyle.Flat; _btnChildren.FlatAppearance.BorderSize = 0;
        _btnChildren.FlatAppearance.MouseOverBackColor = Surface;
        _btnChildren.FlatAppearance.MouseDownBackColor = Surface;
        _btnChildren.BackColor = Surface; _btnChildren.ForeColor = Ink3;
        _btnChildren.Font = Ui(8f, FontStyle.Bold); _btnChildren.TextAlign = ContentAlignment.MiddleLeft;
        _btnChildren.Padding = new Padding(0, 2, 0, 2);
        _btnChildren.Height = 26; _btnChildren.Margin = new Padding(0, 2, 0, 4);
        _btnChildren.Click += (_, _) => { _childrenOpen = !_childrenOpen; RenderInspector(); };
        flow.Controls.Add(_btnChildren);

        _childList.BackColor = Surface;
        _childList.AutoScroll = true;
        _childList.Height = 110;
        flow.Controls.Add(_childList);

        void LayoutInspector()
        {
            int w = Math.Max(120, flow.ClientSize.Width);
            head.Width = w; _spark.Width = w; _specGrid.Width = w; _btnChildren.Width = w; _childList.Width = w;
            int usedH = head.Height + head.Margin.Vertical
                + _spark.Height + _spark.Margin.Vertical
                + _specGrid.Height + _specGrid.Margin.Vertical
                + _btnChildren.Height + _btnChildren.Margin.Vertical;
            _childList.Height = Math.Max(54, flow.ClientSize.Height - usedH - 4);
            int rowW = Math.Max(140, _childList.ClientSize.Width - 2);
            foreach (Control row in _childList.Controls)
            {
                row.Width = rowW;
                if (row.Controls.Count >= 3)
                {
                    row.Controls[0].Width = Math.Max(50, rowW - 126);
                    row.Controls[1].Location = new Point(Math.Max(52, rowW - 118), 7);
                    row.Controls[2].Location = new Point(Math.Max(104, rowW - 64), 1);
                }
            }
        }

        LayoutSpecCells();
        flow.Resize += (_, _) =>
        {
            LayoutInspector();
        };
        LayoutInspector();
        _inspectorFlow = flow;
    }
    private FlowLayoutPanel? _inspectorFlow;
    private readonly Dictionary<string, Label> _specValLabels = new();
    private readonly Dictionary<string, Label> _specKeyLabels = new();

    private void LayoutSpecCells()
    {
        _specGrid.Controls.Clear();
        _specKeyLabels.Clear(); _specValLabels.Clear();
        var keys = new[] { "sp_proc", "sp_cpu", "sp_threads", "sp_handles", "sp_saved", "sp_idle" };
        var display = new[] { "PROCESSES", "CPU", "THREADS", "HANDLES", "SAVED", "IDLE" };
        for (int i = 0; i < 6; i++)
        {
            var cell = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Margin = new Padding(0), Padding = new Padding(8, 3, 4, 2), Tag = "surface" };
            var k = new Label { Text = display[i], Tag = "spec:" + keys[i], Font = Ui(7.1f, FontStyle.Bold), ForeColor = Ink3, Dock = DockStyle.Top, Height = 12 };
            var v = new Label { Text = "—", Font = Mono(8.6f, FontStyle.Bold), ForeColor = Ink, Dock = DockStyle.Fill };
            cell.Controls.Add(v); cell.Controls.Add(k);
            _specKeyLabels[keys[i]] = k; _specValLabels[keys[i]] = v;
            _specGrid.Controls.Add(cell, i % 3, i / 3);
        }
        ApplySpecKeyLabels();
    }

    private void ApplySpecKeyLabels()
    {
        var map = new Dictionary<string, string>
        {
            ["sp_proc"] = _lang == "en" ? "PROCS" : "PROSES",
            ["sp_cpu"] = "CPU",
            ["sp_threads"] = _lang == "en" ? "THREADS" : "THREADS",
            ["sp_handles"] = "HANDLES",
            ["sp_saved"] = _lang == "en" ? "SAVED" : "DIHEMAT",
            ["sp_idle"] = "IDLE",
        };
        foreach (var (k, lbl) in _specKeyLabels) lbl.Text = map.GetValueOrDefault(k, k.ToUpperInvariant());
    }

    // ---------- View switching / tema / bahasa ----------

    private void SetView(string name)
    {
        _view = name;
        _viewDash.Visible = name == "Dashboard";
        _viewProc.Visible = name == "Proses";
        _viewHist.Visible = name == "Riwayat";
        _viewSettings.Visible = name == "Pengaturan";
        foreach (var (key, b) in _tabs)
        {
            bool active = key.Equals(name, StringComparison.OrdinalIgnoreCase);
            b.IsActiveTab = active;
            b.Font = Ui(9.4f, active ? FontStyle.Bold : FontStyle.Regular);
        }
        LayoutTabs(animate: true);
        if (name == "Riwayat") { _histRenderedCount = -1; RefreshHistory(); }
        if (name == "Pengaturan") BuildSettingsView();
        if (name == "Proses") RefreshProcList();
        if (name == "Dashboard") { _deck.Kick(); Safe(Tick); }
        ApplyScrollThemes();
    }

    private ThemeCurtainForm? _themeCurtain;

    /// <summary>Jendela transparan berlapis DWM untuk cross-fade tema 60fps yang
    /// benar-benar mulus di atas native ListView/scrollbar tanpa kedip putih.</summary>
    private sealed class ThemeCurtainForm : Form
    {
        private readonly Bitmap _snapshot;
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 16 };
        private long _startTick;
        private readonly Action _onDone;

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000020 | 0x00080000; // WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_LAYERED
                return cp;
            }
        }

        public ThemeCurtainForm(Bitmap snapshot, Rectangle screenBounds, bool rounded, Action onDone)
        {
            _snapshot = snapshot;
            _onDone = onDone;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = screenBounds;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            Opacity = 0.99;
            if (rounded)
            {
                int disabled = 1;
                _ = DwmSetWindowAttribute(Handle, 2, ref disabled, sizeof(int));
                SetRounded(this, 22);
            }
            _timer.Tick += (_, _) =>
            {
                double p = Math.Clamp((Environment.TickCount64 - _startTick) / 180.0, 0, 1);
                // Smooth cubic ease-in-out
                double ease = p < 0.5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2;
                double next = Math.Clamp(1.0 - ease, 0.0, 1.0);
                Opacity = next;
                if (p >= 1.0)
                {
                    _timer.Stop();
                    _onDone();
                }
            };
        }

        public void BeginFade()
        {
            // Mulai hitung setelah tema baru selesai dirender di bawah curtain.
            _startTick = Environment.TickCount64;
            _timer.Start();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.DrawImageUnscaled(_snapshot, 0, 0);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Stop();
                _timer.Dispose();
                _snapshot.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    private void CloseThemeCurtain()
    {
        if (_themeCurtain == null) return;
        var old = _themeCurtain;
        _themeCurtain = null;
        if (!old.IsDisposed) { old.Close(); old.Dispose(); }
    }

    private void RunWithThemeFade(Action apply)
    {
        if (_settings.ReduceMotion || !IsHandleCreated || !Visible || WindowState == FormWindowState.Minimized || ClientSize.Width <= 0 || ClientSize.Height <= 0)
        {
            apply();
            return;
        }
        CloseThemeCurtain();

        var screenPt = PointToScreen(Point.Empty);
        var bounds = new Rectangle(screenPt, ClientSize);
        var snap = new Bitmap(bounds.Width, bounds.Height);
        try
        {
            using var g = Graphics.FromImage(snap);
            g.CopyFromScreen(screenPt, Point.Empty, bounds.Size);
        }
        catch
        {
            DrawToBitmap(snap, new Rectangle(0, 0, bounds.Width, bounds.Height));
        }

        var curtain = new ThemeCurtainForm(snap, bounds, WindowState != FormWindowState.Maximized, CloseThemeCurtain);
        _themeCurtain = curtain;
        curtain.Show(this);
        curtain.Refresh();

        apply();
        Refresh();

        curtain.BeginFade();
    }

    private void SetTheme(string theme, bool fromToggle = false)
    {
        if (_settings.ThemeName == theme && !fromToggle) return;
        RunWithThemeFade(() =>
        {
            _settings.ThemeName = theme;
            Theme.Apply(theme, _settings.AccentName);
            ApplyWindowCorners();
            if (!fromToggle) _themeToggle.SnapToState(Light);
            _tabInd.BackColor = Accent;
            SaveSettings();
            ApplyThemeWalk(this);
            UpdateDeckData();
            RenderInspector();
            if (_view == "Pengaturan") BuildSettingsView();
            _list.Invalidate(); _listProc.Invalidate();
            Update();
        });
    }

    private void SetAccent(string accent)
    {
        RunWithThemeFade(() =>
        {
            _settings.AccentName = accent;
            Theme.Apply(_settings.ThemeName, accent);
            _tabInd.BackColor = Accent;
            SaveSettings();
            ApplyThemeWalk(this);
            UpdateDeckData();
            RenderInspector();
            if (_view == "Pengaturan") BuildSettingsView();
            Update();
        });
    }

    private string _lang => _settings.Language == "en" ? "en" : "id";

    private void SetLanguage(string lang)
    {
        _settings.Language = lang;
        _btnLangId.SegmentedActive = lang == "id";
        _btnLangEn.SegmentedActive = lang == "en";
        _btnLangId.Invalidate(); _btnLangEn.Invalidate();
        SaveSettings();
        ApplyLanguage();
        if (_view == "Pengaturan") BuildSettingsView();
        RefreshList();
        RefreshProcList();
        RefreshHistory();
        RenderInspector();
        UpdateDeckData();
        Invalidate(true);
    }

    private void ApplyLanguage()
    {
        _btnLangId.SegmentedActive = _lang == "id";
        _btnLangEn.SegmentedActive = _lang == "en";
        foreach (var (key, b) in _tabs) b.Text = key switch
        {
            "Dashboard" => T("tab_dash"),
            "Proses" => T("tab_proc"),
            "Riwayat" => T("tab_hist"),
            _ => T("tab_set"),
        };
        ApplyI18nWalk(this);
        _searchProc.PlaceholderText = T("search_ph");
        _list.Columns[0].Text = T("col_app");
        _list.Columns[1].Text = T("col_ram");
        _list.Columns[2].Text = T("col_proc");
        _list.Columns[3].Text = T("col_status");
        _list.Columns[4].Text = T("col_desc");
        DeckLabelsFromI18n();
        ApplySpecKeyLabels();
        if (_logLines.Count == 0) _log.Text = T("log_empty");
        UpdateActionButtons();
        LayoutTabs(animate: false);
        _list.Invalidate();
    }

    private string FormatHardwareDeckLabel()
    {
        double totalGb = _snapshot != null ? _snapshot.TotalPhysicalBytes / 1024.0 / 1024.0 / 1024.0 : 16.0;
        int slots = _deck.Width > 0 && _deck.Width < 680 ? 16 : 32;
        return MemoryHardwareInfo.Current.FormatDeckLabel(slots, totalGb, _lang == "en");
    }

    private void DeckLabelsFromI18n()
    {
        _deck.LblRamUsed = T("ram_used");
        _deck.LblActive = T("lbl_active");
        _deck.LblSleep = T("lbl_sleep");
        _deck.LblIdle = T("lbl_idle");
        _deck.LblSaved = T("lbl_saved");
        _deck.DdrLabel = FormatHardwareDeckLabel();
        _deck.WaveLabel = T("wave_lbl");
    }

    private void ApplyI18nWalk(Control root)
    {
        foreach (Control c in root.Controls)
        {
            if (c.Tag is string t && t.StartsWith("i18n:"))
            {
                string key = t[5..];
                if (c is Button or Label) c.Text = T(key);
            }
            if (c.HasChildren) ApplyI18nWalk(c);
        }
    }

    private void ApplyThemeWalk(Control root)
    {
        foreach (Control c in root.Controls)
        {
            if (c.Tag is string keep && keep == "keep") { c.Invalidate(); continue; }
            if (c is NavTabButton or ToggleSwitch or ThemeToggle or DarkCheckBox) c.BackColor = Surface;
            else if (c is RamButton) { /* uses Parent.BackColor in OnPaint */ }
            else if (c == _specGrid) c.BackColor = Divider;
            else if (c is Stepper st) st.RefreshTheme();
            else if (c.Tag is string role)
            {
                if (role == "surface" || role == "fullrow") c.BackColor = Surface;
                else if (role == "canvas") c.BackColor = Canvas;
                else if (role == "elevated") c.BackColor = Elevated;
                else if (role == "target") c.ForeColor = Ink3;
                else if (role == "target_name") c.ForeColor = Ink;
            }
            else if (c is Panel or FlowLayoutPanel or TableLayoutPanel) c.BackColor = Surface;
            if (c is Label lbl)
            {
                if (Light && lbl.ForeColor.GetBrightness() > 0.72f) lbl.ForeColor = Ink;
                else if (!Light && lbl.ForeColor.GetBrightness() < 0.28f) lbl.ForeColor = Ink;
            }
            if (c == _btnChildren) { c.BackColor = Surface; c.ForeColor = Ink3; }
            if (c is TextBox tb && c != _searchProc) { tb.BackColor = Elevated; tb.ForeColor = Ink; }
            c.Invalidate();
            if (c.HasChildren && c is not Stepper) ApplyThemeWalk(c);
        }
        BackColor = Canvas;
        _list.BackColor = Canvas; _list.ForeColor = Ink;
        _listProc.BackColor = Canvas; _listProc.ForeColor = Ink;
        _listHist.BackColor = Canvas; _listHist.ForeColor = Ink;
        _searchProc.BackColor = Elevated; _searchProc.ForeColor = Ink;
        _log.BackColor = Surface; _log.ForeColor = Ink2;
        _deck.BackColor = Surface;
        _tabInd.BackColor = Accent;
        ApplyScrollThemes();
        Invalidate(true);
    }

    /// <summary>Scrollbar native WinForms terang sendirian di tema gelap;
    /// SetPreferredAppMode + DarkMode_Explorer membuatnya benar-benar gelap di Windows 10/11.</summary>
    private void ApplyScrollThemes()
    {
        try
        {
            // 2 = ForceDark, 3 = ForceLight (Windows 10 1903+ / Windows 11)
            SetPreferredAppMode(Light ? 3 : 2);
            FlushMenuThemes();

            string theme = Light ? "Explorer" : "DarkMode_Explorer";
            foreach (var c in new Control?[]
            {
                _list, _listProc, _listHist,
                _log, _settingsFlow, _inspPanel, _childList,
            })
            {
                if (c == null || !c.IsHandleCreated) continue;
                SetWindowTheme(c.Handle, theme, null);
                SendMessage(c.Handle, 0x031A /* WM_THEMECHANGED */, IntPtr.Zero, IntPtr.Zero);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[MainForm] SetWindowTheme gagal: {ex.Message}");
        }
    }

    // ---------- Siklus data ----------

    private void Tick()
    {
        _snapshot = _service.Capture();
        _engine.Evaluate(_snapshot);
        TrackSavedDiffs();
        PushWaveAndHist();
        if (Visible && WindowState == FormWindowState.Normal && !_isResizing)
        {
            RefreshList();
            if (_view == "Dashboard") RenderInspector();
            if (_view == "Proses") RefreshProcList();
            if (_view == "Riwayat" && _histRenderedCount != _logLines.Count) RefreshHistory();
        }
        UpdateDeckData();
        UpdateActionButtons();
    }

    private readonly HashSet<string> _prevSleeping = new(StringComparer.OrdinalIgnoreCase);

    private void RecordSaved(string key, double mb, string kind)
    {
        if (mb <= 1) return;
        _savedByKey[key] = _savedByKey.GetValueOrDefault(key) + mb;
        _savedTotalMb += mb;
        _saveEvents.Add((DateTime.Now, mb, kind));
    }

    private void TrackSavedDiffs()
    {
        if (_snapshot == null) return;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in _snapshot.Groups)
        {
            seen.Add(g.Key);
            var (_, _, _, sleeping) = Describe(g);
            // Hanya transisi masuk deep-sleep yang dihitung: penurunan WS biasa
            // (GC/fluktuasi app) bukan penghematan RAMnap.
            if (sleeping && !_prevSleeping.Contains(g.Key) && _prevWsMb.TryGetValue(g.Key, out double prev))
                RecordSaved(g.Key, prev - g.WorkingSetMb, "sleep");
            if (sleeping) _prevSleeping.Add(g.Key); else _prevSleeping.Remove(g.Key);
            _prevWsMb[g.Key] = g.WorkingSetMb;
        }
        foreach (var k in _prevWsMb.Keys.ToList()) if (!seen.Contains(k)) _prevWsMb.Remove(k);
        _prevSleeping.IntersectWith(seen);
    }

    private void PushWaveAndHist()
    {
        if (_snapshot == null) return;
        _deck.Wave.Enqueue(_snapshot.MemoryLoadPercent);
        while (_deck.Wave.Count > 60) _deck.Wave.Dequeue();
        foreach (var g in _snapshot.Groups)
        {
            if (!_histByKey.TryGetValue(g.Key, out var q)) { q = new Queue<double>(); _histByKey[g.Key] = q; }
            q.Enqueue(g.WorkingSetMb);
            while (q.Count > 36) q.Dequeue();
        }
    }

    private void UpdateDeckData()
    {
        if (_snapshot == null) return;
        double totalMb = _snapshot.TotalPhysicalBytes / 1024.0 / 1024.0;
        // MemoryLoadPercent adalah angka yang sama dengan yang dilihat user;
        // AvailableBytes menyertakan standby cache sehingga total-avail
        // bukan "terpakai" yang dimaksud deck.
        double usedMb = totalMb * _snapshot.MemoryLoadPercent / 100.0;
        double availMb = Math.Max(0, totalMb - usedMb);
        double appsMb = _snapshot.Groups.Sum(g => g.WorkingSetMb);
        double kernelMb = Math.Max(0, usedMb - appsMb);

        var sorted = _snapshot.Groups.OrderByDescending(g => g.WorkingSetMb).ToList();
        _colorByKey.Clear();
        var palette = DdrPalette(Light);
        int rank = 0;
        foreach (var g in sorted)
        {
            var (_, _, _, sleeping) = Describe(g);
            _colorByKey[g.Key] = sleeping ? StSleep : palette[rank++ % palette.Length];
        }

        _deck.Percent = _snapshot.MemoryLoadPercent;
        _deck.TotalMb = totalMb;
        _deck.UsedMb = usedMb;
        _deck.KernelMb = kernelMb;
        _deck.Threshold = _settings.RamThresholdPercent;
        _deck.ReduceMotion = _settings.ReduceMotion;
        _deck.SavedGb = _savedTotalMb / 1024.0;
        _deck.CountActive = _snapshot.Groups.Count(g => { var d = Describe(g); return !d.IsSleeping && d.Kind != "idle"; });
        _deck.CountSleep = _snapshot.Groups.Count(g => Describe(g).IsSleeping);
        _deck.CountIdle = _snapshot.Groups.Count(g => { var d = Describe(g); return !d.IsSleeping && d.Kind == "idle"; });
        double usedGb = usedMb / 1024.0, availGb = availMb / 1024.0, totalGb = totalMb / 1024.0;
        _deck.SubText = _lang == "en"
            ? $"{F1(usedGb)} / {F1(totalGb)} GB used · {F1(availGb)} GB available"
            : $"{F1(usedGb)} / {F1(totalGb)} GB terpakai · {F1(availGb)} GB tersedia";
        int pct = (int)_snapshot.MemoryLoadPercent;
        if (pct >= _settings.RamThresholdPercent) { _deck.ChipKind = 2; _deck.ChipText = T("chip_danger"); }
        else if (pct >= 72) { _deck.ChipKind = 1; _deck.ChipText = T("chip_tight"); }
        else { _deck.ChipKind = 0; _deck.ChipText = T("chip_stable"); }

        var slices = sorted.Select(g => new DeckSlice(g.Key, g.DisplayName, g.WorkingSetMb,
            _colorByKey.GetValueOrDefault(g.Key, StOpen), false, Describe(g).IsSleeping)).ToList();
        slices.Add(new DeckSlice("kernel", "Windows & Kernel", kernelMb, DdrKernel, true, false));
        _deck.Slices = slices;
        _deck.DdrLabel = FormatHardwareDeckLabel();
        _deck.Invalidate();
        _tray.Text = $"RAMnap, RAM {_snapshot.MemoryLoadPercent}%";
    }

    private void UpdateActionButtons()
    {
        var g = SelectedGroup();
        if (g == null)
        {
            _lblSelectedPrefix.Text = T("target_none");
            _lblSelected.Text = "";
            foreach (var b in new[] { _btnSleep, _btnResume, _btnTrim, _btnEco, _btnLock }) b.Enabled = false;
            return;
        }
        var rt = _engine.RuntimeFor(g.Key);
        bool sleeping = rt.SuspendedPids.Count > 0;
        _lblSelectedPrefix.Text = T("target");
        _lblSelected.Text = g.DisplayName;
        _btnSleep.Enabled = !sleeping && !g.IsForeground && !_engine.IsLocked(g.Key);
        _btnResume.Enabled = sleeping;
        _btnTrim.Enabled = !sleeping;
        _btnEco.Enabled = true;
        _btnEco.Text = rt.EcoApplied ? (_lang == "en" ? "Eco: ON" : "Eco: ON") : T("act_eco");
        _btnLock.Enabled = true;
        _btnLock.Text = _engine.IsLocked(g.Key) ? T("act_unlock") : T("act_lock");
    }

    private GroupInfo? SelectedGroup()
    {
        if (_snapshot == null) return null;
        if (_selectedKey != null)
        {
            var g = _snapshot.Groups.FirstOrDefault(x => x.Key.Equals(_selectedKey, StringComparison.OrdinalIgnoreCase));
            if (g != null) return g;
        }
        return _snapshot.Groups.FirstOrDefault();
    }

    private void WithSelected(Action<GroupInfo> action)
    {
        var g = SelectedGroup();
        if (g == null) { EnqueueLogUi(T("pick_first")); return; }
        _selectedKey = g.Key;
        action(g);
        Tick();
    }

    private void EnqueueLogUi(string line) => AddLog(line);

    private void AddLog(string line)
    {
        if (InvokeRequired) { BeginInvoke(() => AddLog(line)); return; }
        string stamped = line.StartsWith("[") ? line : $"[{DateTime.Now:HH:mm:ss}] {line}";
        _logLines.Add(stamped);
        while (_logLines.Count > 300) _logLines.RemoveAt(0);
        _log.Text = string.Join("\r\n", _logLines);
        _log.SelectionStart = _log.Text.Length;
        _log.ScrollToCaret();
        if (_view == "Riwayat") RefreshHistory();
    }

    private void Safe(Action action)
    {
        try { action(); }
        catch (ArgumentException ex) { AppLogger.Error("Operasi UI menerima argumen tidak valid.", ex); AddLog($"Error: {ex.Message}"); }
        catch (System.ComponentModel.Win32Exception ex) { AppLogger.Error("Operasi Windows gagal.", ex); AddLog($"Error: {ex.Message}"); }
        catch (Exception ex) { AppLogger.Error("Operasi UI gagal.", ex); AddLog($"Error: {ex.Message}"); }
    }

    private void SaveSettings()
    {
        string? error = AppSettingsStore.Save(_settings);
        if (error != null) AddLog(error);
    }

    // ---------- i18n ----------

    private string T(string key)
    {
        var map = _lang == "en" ? En : Id;
        return map.TryGetValue(key, out var v) ? v : key;
    }

    private static readonly Dictionary<string, string> Id = new()
    {
        ["tab_dash"] = "Dashboard", ["tab_proc"] = "Proses", ["tab_hist"] = "Riwayat", ["tab_set"] = "Pengaturan",
        ["ram_used"] = "RAM Terpakai", ["lbl_active"] = "Aktif", ["lbl_sleep"] = "Deep-sleep", ["lbl_idle"] = "Diam", ["lbl_saved"] = "Dihemat", ["lbl_system"] = "Sistem",
        ["chip_stable"] = "Stabil", ["chip_tight"] = "Padat", ["chip_danger"] = "Darurat",
        ["ddr_lbl"] = "DDR5 Module Map · 32 slot × 0.5 GB", ["wave_lbl"] = "60s Live Memory Pressure Waveform",
        ["act_sleep"] = "Tidurkan", ["act_wake"] = "Bangunkan", ["act_trim"] = "Trim", ["act_eco"] = "Mode hemat", ["act_lock"] = "Kunci", ["act_unlock"] = "Buka kunci",
        ["act_sleep_idle"] = "Tidurkan diam", ["act_wake_all"] = "Bangunkan semua",
        ["col_app"] = "App", ["col_ram"] = "Di RAM", ["col_proc"] = "Proses", ["col_status"] = "Status", ["col_desc"] = "Keterangan",
        ["st_active"] = "Sedang dipakai", ["st_open"] = "Terbuka", ["st_idle"] = "Diam", ["st_sleep"] = "Deep-sleep",
        ["auto_title"] = "Pengaturan otomatis", ["auto_sleep_lbl"] = "Auto-tidurkan background", ["after_lbl"] = "setelah", ["sec_lbl"] = "detik",
        ["auto_trim_lbl"] = "Trim darurat", ["start_at"] = "mulai RAM",
        ["log_title"] = "Catatan aktivitas", ["btn_copy"] = "Salin", ["btn_clear"] = "Bersihkan", ["log_copied"] = "Catatan disalin.",
        ["log_empty"] = "Belum ada aktivitas. Aksi yang kamu lakukan akan tercatat di sini.",
        ["flt_all"] = "Semua", ["pcol_proc"] = "Proses", ["pcol_group"] = "Grup", ["pcol_act"] = "Aksi", ["search_ph"] = "Cari proses...",
        ["hk_saved"] = "Total RAM Dihemat", ["hk_sleep"] = "Aksi Deep-sleep", ["hk_trim"] = "Event Trim", ["hk_avg"] = "Rata-rata Tekanan RAM",
        ["hist_chart_t"] = "Penghematan RAM per jam (MB)", ["btn_export"] = "Ekspor CSV",
        ["hcol_time"] = "Waktu", ["hcol_type"] = "Tipe", ["hcol_msg"] = "Keterangan",
        ["sp_children"] = "Proses Anak", ["target"] = "Target:", ["target_none"] = "Pilih app di tabel untuk bertindak ke app itu.",
        ["pick_first"] = "Pilih app di tabel dulu, baru tekan tombolnya.",
        ["flt_open"] = "Terbuka",
        ["set_theme"] = "Tema (2 Pilihan)", ["set_theme_dark"] = "Senja Malam", ["set_theme_dark_d"] = "Gelap nyaman · Default",
        ["set_theme_light"] = "Siang Kertas", ["set_theme_light_d"] = "Terang arsitektural",
        ["set_accent"] = "Warna Aksen", ["set_lang"] = "Bahasa / Language", ["set_lang_lbl"] = "Bahasa antarmuka", ["set_lang_sub"] = "Diterapkan langsung ke seluruh halaman.",
        ["set_auto"] = "Otomasi & Whitelist", ["set_idle"] = "Auto-sleep delay (detik)", ["set_thresh"] = "Ambang trim darurat (%)",
        ["set_protect"] = "Lindungi aplikasi foreground / audio", ["set_wl_ph"] = "Tambah app ke whitelist...", ["set_wl_add"] = "Tambah",
        ["set_motion"] = "Gerakan & Performa", ["set_reduce"] = "Kurangi gerakan (Reduce motion)", ["set_reduce_sub"] = "Jeda shimmer, breathing, dan waveform.",
        ["set_reset"] = "Reset ke default", ["set_reset_btn"] = "Reset", ["set_update"] = "Pembaruan",
        ["proc_empty"] = "Tidak ada proses cocok.", ["hist_empty"] = "Belum ada catatan aktivitas.",
    };

    private static readonly Dictionary<string, string> En = new()
    {
        ["tab_dash"] = "Dashboard", ["tab_proc"] = "Processes", ["tab_hist"] = "History", ["tab_set"] = "Settings",
        ["ram_used"] = "RAM Used", ["lbl_active"] = "Active", ["lbl_sleep"] = "Deep-sleep", ["lbl_idle"] = "Idle", ["lbl_saved"] = "Saved", ["lbl_system"] = "System",
        ["chip_stable"] = "Stable", ["chip_tight"] = "Heavy", ["chip_danger"] = "Critical",
        ["ddr_lbl"] = "DDR5 Module Map · 32 slots × 0.5 GB", ["wave_lbl"] = "60s Live Memory Pressure Waveform",
        ["act_sleep"] = "Sleep", ["act_wake"] = "Wake", ["act_trim"] = "Trim", ["act_eco"] = "Eco mode", ["act_lock"] = "Lock", ["act_unlock"] = "Unlock",
        ["act_sleep_idle"] = "Sleep idle", ["act_wake_all"] = "Wake all",
        ["col_app"] = "App", ["col_ram"] = "In RAM", ["col_proc"] = "Proc", ["col_status"] = "Status", ["col_desc"] = "Description",
        ["st_active"] = "Active", ["st_open"] = "Open", ["st_idle"] = "Idle", ["st_sleep"] = "Deep-sleep",
        ["auto_title"] = "Automation rules", ["auto_sleep_lbl"] = "Auto-sleep background", ["after_lbl"] = "after", ["sec_lbl"] = "sec",
        ["auto_trim_lbl"] = "Emergency trim", ["start_at"] = "at RAM",
        ["log_title"] = "Activity log", ["btn_copy"] = "Copy", ["btn_clear"] = "Clear", ["log_copied"] = "Log copied.",
        ["log_empty"] = "No activity yet. Actions you take will be recorded here.",
        ["flt_all"] = "All", ["pcol_proc"] = "Process", ["pcol_group"] = "Group", ["pcol_act"] = "Actions", ["search_ph"] = "Search processes...",
        ["hk_saved"] = "Total RAM Saved", ["hk_sleep"] = "Deep-sleep Actions", ["hk_trim"] = "Trim Events", ["hk_avg"] = "Avg RAM Pressure",
        ["hist_chart_t"] = "Hourly RAM savings (MB)", ["btn_export"] = "Export CSV",
        ["hcol_time"] = "Time", ["hcol_type"] = "Type", ["hcol_msg"] = "Message",
        ["sp_children"] = "Child Processes", ["target"] = "Target:", ["target_none"] = "Select an app in the table to act on it.",
        ["pick_first"] = "Select an app in the table first.",
        ["flt_open"] = "Open",
        ["set_theme"] = "Theme (2 Choices)", ["set_theme_dark"] = "Senja Malam", ["set_theme_dark_d"] = "Warm dark · Default",
        ["set_theme_light"] = "Siang Kertas", ["set_theme_light_d"] = "Architectural light",
        ["set_accent"] = "Accent Color", ["set_lang"] = "Language / Bahasa", ["set_lang_lbl"] = "Interface language", ["set_lang_sub"] = "Applied live across all tabs.",
        ["set_auto"] = "Automation & Whitelist", ["set_idle"] = "Auto-sleep delay (seconds)", ["set_thresh"] = "Emergency trim threshold (%)",
        ["set_protect"] = "Protect foreground / audio apps", ["set_wl_ph"] = "Add app to whitelist...", ["set_wl_add"] = "Add",
        ["set_motion"] = "Motion & Performance", ["set_reduce"] = "Reduce motion", ["set_reduce_sub"] = "Pause shimmer, breathing, and waveform loops.",
        ["set_reset"] = "Reset to defaults", ["set_reset_btn"] = "Reset", ["set_update"] = "Updates",
        ["proc_empty"] = "No matching processes.", ["hist_empty"] = "No activity recorded yet.",
    };
}
