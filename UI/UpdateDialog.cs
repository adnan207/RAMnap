using System.Drawing.Drawing2D;
using System.Text;
using Ramnap.Core;
using Ramnap.UI.Controls;

namespace Ramnap.UI;

using static Ramnap.UI.Theme;

internal enum UpdateChoice { Install, Later, Skip }

/// <summary>Dialog pembaruan: penjelasan perubahan, unduh, verifikasi SHA256,
/// lalu jalankan installer. "Nanti" menunda, "Abaikan" membisukan versi ini
/// sampai versi berikutnya rilis (kecuali rilis ditandai mandatory).</summary>
internal sealed class UpdateDialog : Form
{
    private readonly UpdateInfo _info;
    private readonly Label _lblStatus = new();
    private readonly UpdateProgressBar _bar = new();
    private readonly RamButton _btnInstall = new();
    private readonly RamButton _btnLater = new();
    private readonly RamButton _btnSkip = new();
    private CancellationTokenSource? _cts;
    private bool _downloading;

    public UpdateChoice Choice { get; private set; } = UpdateChoice.Later;

    public UpdateDialog(UpdateInfo info)
    {
        _info = info;
        string version = UpdateService.NormalizeVersion(info.Version);

        Text = "Pembaruan RAMnap";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(560, 486);
        BackColor = Bg;
        ForeColor = Ink;
        Font = new Font("Segoe UI", 9.5f);
        Icon = LoadIcon();

        var title = new Label
        {
            Text = $"RAMnap {version} tersedia",
            Font = new Font("Segoe UI", 15f, FontStyle.Bold),
            ForeColor = Accent, AutoSize = true, Margin = new Padding(0, 0, 0, 2)
        };

        var meta = new Label
        {
            Text = BuildMetaLine(info),
            ForeColor = Muted, AutoSize = true, Margin = new Padding(0, 0, 0, 10)
        };

        var notesCaption = new Label
        {
            Text = "Yang baru di versi ini", Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = Muted, AutoSize = true, Margin = new Padding(0, 0, 0, 4)
        };

        var notesHost = new Panel
        {
            Dock = DockStyle.Fill, BackColor = Color.FromArgb(36, 36, 36),
            Padding = new Padding(10, 8, 6, 8), Margin = new Padding(0, 0, 0, 10)
        };
        var notes = new RichTextBox
        {
            ReadOnly = true, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(36, 36, 36), ForeColor = Color.FromArgb(216, 216, 216),
            Font = new Font("Segoe UI", 9.5f), ScrollBars = RichTextBoxScrollBars.Vertical,
            DetectUrls = false, Text = BuildNotes(info)
        };
        notesHost.Controls.Add(notes);

        _bar.Dock = DockStyle.Top;
        _bar.Height = 8;
        _bar.Margin = new Padding(0, 2, 0, 6);
        _bar.Visible = false;

        _lblStatus.Text = info.Mandatory
            ? "Rilis ini ditandai wajib oleh pengembang."
            : "Pembaruan tidak diunduh sampai kamu menekan Unduh & Pasang.";
        _lblStatus.ForeColor = Muted;
        _lblStatus.AutoSize = false;
        _lblStatus.Dock = DockStyle.Top;
        _lblStatus.Height = 34;
        _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
        _lblStatus.AutoEllipsis = true;

        var progressHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = new Padding(0) };
        progressHost.Controls.Add(_lblStatus);
        progressHost.Controls.Add(_bar);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
            BackColor = Color.Transparent, WrapContents = false, Margin = new Padding(0)
        };
        SetupButton(_btnInstall, "\u2193 Unduh & Pasang", primary: true, (_, _) => OnInstallClicked());
        SetupButton(_btnLater, "Nanti", primary: false, (_, _) => Finish(UpdateChoice.Later, DialogResult.Cancel));
        SetupButton(_btnSkip, "X  Abaikan versi ini", primary: false, (_, _) => Finish(UpdateChoice.Skip, DialogResult.Abort));
        _btnSkip.Enabled = !info.Mandatory;
        buttons.Controls.Add(_btnInstall);
        buttons.Controls.Add(_btnLater);
        buttons.Controls.Add(_btnSkip);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6,
            BackColor = Bg, Padding = new Padding(20, 18, 20, 16), Margin = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        root.Controls.Add(title, 0, 0);
        root.Controls.Add(meta, 0, 1);
        root.Controls.Add(notesCaption, 0, 2);
        root.Controls.Add(notesHost, 0, 3);
        root.Controls.Add(progressHost, 0, 4);
        root.Controls.Add(buttons, 0, 5);
        Controls.Add(root);

        AcceptButton = _btnInstall;
        CancelButton = _btnLater;
    }

    private static void SetupButton(RamButton b, string text, bool primary, EventHandler onClick)
    {
        b.Text = text;
        b.Primary = primary;
        b.AutoSize = true;
        b.Height = 34;
        b.Padding = new Padding(10, 0, 10, 0);
        b.Margin = new Padding(6, 4, 0, 4);
        b.Click += onClick;
    }

    private static Icon LoadIcon()
    {
        using var s = typeof(UpdateDialog).Assembly.GetManifestResourceStream("RAMnap.ico");
        if (s == null) return SystemIcons.Application;
        using var tmp = new Icon(s, 32, 32);
        return (Icon)tmp.Clone();
    }

    private static string BuildMetaLine(UpdateInfo info)
    {
        var parts = new List<string> { $"Versi terpasang {UpdateService.DisplayVersion}" };
        if (info.SetupSizeMb > 0) parts.Add($"{info.SetupSizeMb:F1} MB");
        if (info.PublishedAt is { } published)
            parts.Add($"rilis {published.ToLocalTime():d MMM yyyy}");
        if (info.Mandatory) parts.Add("wajib");
        return string.Join("  \u00B7  ", parts);
    }

    private static string BuildNotes(UpdateInfo info)
    {
        if (info.Notes.Count == 0) return "\u2022 Perbaikan dan peningkatan internal.";
        var sb = new StringBuilder();
        foreach (string note in info.Notes)
            if (!string.IsNullOrWhiteSpace(note)) sb.AppendLine("\u2022 " + note.Trim());
        return sb.ToString().TrimEnd();
    }

    private async void OnInstallClicked()
    {
        if (_downloading)
        {
            _cts?.Cancel();
            return;
        }

        _downloading = true;
        _cts = new CancellationTokenSource();
        _bar.Visible = true;
        _bar.Value = 0;
        _btnInstall.Text = "Batal";
        _btnLater.Enabled = false;
        _btnSkip.Enabled = false;
        _lblStatus.Text = "Menyiapkan unduhan\u2026";

        try
        {
            var progress = new Progress<(long Received, long Total)>(p => ShowProgress(p.Received, p.Total));
            var (path, error) = await UpdateService.DownloadAsync(_info, progress, _cts.Token);

            if (_cts.IsCancellationRequested)
            {
                _lblStatus.Text = "Unduhan dibatalkan.";
                return;
            }
            if (path == null)
            {
                _lblStatus.Text = error ?? "Unduhan gagal.";
                _bar.Value = 0;
                return;
            }

            _bar.Value = 100;
            _lblStatus.Text = "SHA256 cocok. Menjalankan installer\u2026";
            var (started, launchError) = UpdateService.LaunchInstaller(path);
            if (!started)
            {
                _lblStatus.Text = launchError ?? "Installer tidak bisa dijalankan.";
                return;
            }
            Finish(UpdateChoice.Install, DialogResult.OK);
        }
        finally
        {
            _downloading = false;
            _btnInstall.Text = "\u2193 Unduh & Pasang";
            _btnLater.Enabled = true;
            _btnSkip.Enabled = !_info.Mandatory;
        }
    }

    private void ShowProgress(long received, long total)
    {
        if (total > 0)
        {
            _bar.Value = (int)Math.Clamp(received * 100 / total, 0, 99);
            _lblStatus.Text = $"Mengunduh\u2026 {received / 1048576.0:F1} dari {total / 1048576.0:F1} MB";
        }
        else
        {
            _lblStatus.Text = $"Mengunduh\u2026 {received / 1048576.0:F1} MB";
        }
    }

    private void Finish(UpdateChoice choice, DialogResult result)
    {
        Choice = choice;
        DialogResult = result;
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _cts?.Cancel();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _cts?.Dispose();
        base.Dispose(disposing);
    }

    /// <summary>Bar progres tipis dengan warna aksen; ProgressBar bawaan tidak
    /// mengikuti tema gelap di Windows 11.</summary>
    private sealed class UpdateProgressBar : Control
    {
        private int _value;

        public int Value
        {
            get => _value;
            set { _value = Math.Clamp(value, 0, 100); Invalidate(); }
        }

        public UpdateProgressBar()
        {
            DoubleBuffered = true;
            Height = 8;
            // Control dasar tidak menerima Transparent; pakai warna latar form.
            BackColor = Bg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int radius = Math.Max(2, Height / 2);
            var track = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using (var trackPath = RoundedRectPath(track, radius))
            using (var trackBrush = new SolidBrush(Color.FromArgb(52, 52, 52)))
                g.FillPath(trackBrush, trackPath);
            if (_value <= 0) return;
            int filled = Math.Max(Height, (int)Math.Round(track.Width * (_value / 100.0)));
            using var fillPath = RoundedRectPath(new Rectangle(0, 0, filled, track.Height), radius);
            using var fillBrush = new SolidBrush(Accent);
            g.FillPath(fillBrush, fillPath);
        }
    }
}
