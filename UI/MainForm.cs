using System.Reflection;
using Ramnap.Core;
using Ramnap.Native;
using Ramnap.UI.Controls;

using static Ramnap.UI.Theme;

namespace Ramnap.UI;

internal sealed partial class MainForm : Form
{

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
    private readonly string? _startupNotice;
    private EventWaitHandle? _exitSignal;
    private RegisteredWaitHandle? _exitWait;

    private readonly string? _settingsLoadError;

    public MainForm(bool startHidden = false, string? startupNotice = null)
    {
        _startHidden = startHidden;
        _startupNotice = startupNotice;
        (_settings, _settingsLoadError) = AppSettingsStore.Load();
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

        var actions = new Panel { Dock = DockStyle.Fill, BackColor = PanelColor };
        _lblSelected.Text = "Pilih app di tabel untuk bertindak ke app itu.";
        _lblSelected.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
        _lblSelected.Dock = DockStyle.Top;
        _lblSelected.Height = 26;
        _lblSelected.Padding = new Padding(16, 6, 16, 0);
        var buttonsPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = PanelColor, WrapContents = true,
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

        var settings = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 6, 16, 4), BackColor = PanelColor };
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
        settings.Controls.Add(BuildUpdateRow());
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
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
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
        InitUpdates();

        _fgProc = (_, _, _, _, _, _, _) => OnForegroundTouched();
        _fgHook = NativeMethods.SetForegroundHook(_fgProc);

        // Sinyal keluar graceful dari instance kedua (RAMnap.exe --exit,
        // dipakai install.ps1/uninstall.ps1/installer): jalan keluar yang sama
        // dengan menu tray "Keluar", termasuk ResumeAll. AutoReset: satu
        // sinyal dikonsumsi satu kali.
        _exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, AppSignals.ExitRequested);
        _exitWait = ThreadPool.RegisterWaitForSingleObject(_exitSignal, (_, _) =>
        {
            try { BeginInvoke(() => { _exitRequested = true; Close(); }); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[MainForm] gagal memproses sinyal --exit: {ex.Message}"); }
        }, null, Timeout.Infinite, false);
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
            if (_startupNotice != null) AddLog(_startupNotice);
            if (_settingsLoadError != null) AddLog(_settingsLoadError);
            Safe(Tick);
            if (_startHidden) Hide();
            MaybeAutoCheckUpdates();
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
                RowPct(2); RowAbs(3, 124); RowAbs(4, 104); RowAbs(5, 78); break;
        }
        foreach (var (key, b) in _tabs)
        {
            bool active = key.Equals(name, StringComparison.OrdinalIgnoreCase);
            b.Font = new Font("Segoe UI", 9f, active ? FontStyle.Bold : FontStyle.Regular);
            b.ForeColor = active ? Accent : Muted;
            b.IsActiveTab = active;
        }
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

    private void SaveSettings()
    {
        string? error = AppSettingsStore.Save(_settings);
        if (error != null) AddLog(error);
    }
}
