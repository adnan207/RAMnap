using Ramnap.Core;
using Ramnap.UI.Controls;

namespace Ramnap.UI;

using static Ramnap.UI.Theme;

internal sealed partial class MainForm
{
    private readonly DarkCheckBox _chkUpdates = new();
    private readonly RamButton _btnCheckUpdate = new();
    private ToolStripMenuItem? _trayUpdateItem;
    private UpdateInfo? _pendingUpdate;
    private string? _promptedVersion;
    private bool _updateCheckRunning;

    /// <summary>Dipanggil sekali dari konstruktor setelah tray siap: pasang menu
    /// tray "Pembaruan tersedia" yang tersembunyi sampai ada versi baru.</summary>
    private void InitUpdates()
    {
        if (_tray.ContextMenuStrip != null)
        {
            _trayUpdateItem = new ToolStripMenuItem("Pembaruan tersedia\u2026", null, (_, _) => ShowUpdateDialog())
            {
                Visible = false
            };
            _tray.ContextMenuStrip.Items.Insert(0, _trayUpdateItem);
        }

        _btnCheckUpdate.Text = "Periksa pembaruan";
        _btnCheckUpdate.AutoSize = true;
        _btnCheckUpdate.Height = 26;
        _btnCheckUpdate.Padding = new Padding(10, 0, 10, 0);
        _btnCheckUpdate.Margin = new Padding(22, 0, 0, 0);
        _btnCheckUpdate.Click += (_, _) => Safe(() => StartUpdateCheck(manual: true));
    }

    /// <summary>Tombol dan checkbox pembaruan di tab Pengaturan, satu baris
    /// terpisah di bawah pengaturan otomatis.</summary>
    private Control BuildUpdateRow()
    {
        _chkUpdates.Text = "Cek pembaruan otomatis";
        _chkUpdates.Checked = _settings.AutoCheckUpdates;
        _chkUpdates.AutoSize = false;
        _chkUpdates.Width = TextRenderer.MeasureText(_chkUpdates.Text, _chkUpdates.Font).Width + 28;
        _chkUpdates.Margin = new Padding(0, 2, 0, 0);
        _chkUpdates.CheckedChanged += (_, _) =>
        {
            _settings.AutoCheckUpdates = _chkUpdates.Checked;
            SaveSettings();
            AddLog(_chkUpdates.Checked
                ? "Cek pembaruan otomatis dinyalakan."
                : "Cek pembaruan otomatis dimatikan.");
            if (_chkUpdates.Checked) Safe(() => StartUpdateCheck(manual: false));
        };

        var row = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 30, BackColor = Color.Transparent,
            WrapContents = false, Padding = new Padding(0, 2, 0, 0), Margin = new Padding(0)
        };
        var label = new Label
        {
            Text = $"RAMnap {UpdateService.DisplayVersion}",
            ForeColor = Muted, AutoSize = true, Margin = new Padding(0, 6, 0, 0)
        };
        row.Controls.Add(_chkUpdates);
        row.Controls.Add(label);
        row.Controls.Add(_btnCheckUpdate);
        return row;
    }

    /// <summary>Dipanggil dari Shown: cek latar belakang bila interval 24 jam
    /// sudah lewat. Tidak pernah memblokir startup atau recovery proses beku.</summary>
    private void MaybeAutoCheckUpdates()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (UpdateService.ShouldCheckNow(_settings, now)) StartUpdateCheck(manual: false);
    }

    private async void StartUpdateCheck(bool manual)
    {
        if (_updateCheckRunning) return;
        _updateCheckRunning = true;
        try
        {
            if (manual) AddLog("Memeriksa pembaruan\u2026");
            var (info, error) = await UpdateService.FetchAsync(CancellationToken.None);

            _settings.LastUpdateCheckUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            SaveSettings();

            if (info == null)
            {
                if (manual) AddLog(error ?? "Tidak ada data pembaruan dari server.");
                return;
            }

            if (!UpdateService.IsNewer(info.Version, UpdateService.CurrentVersion))
            {
                _pendingUpdate = null;
                SetTrayUpdateItem(null);
                if (manual) AddLog($"RAMnap {UpdateService.DisplayVersion} adalah versi terbaru.");
                return;
            }

            _pendingUpdate = info;
            SetTrayUpdateItem(info);
            AddLog($"Pembaruan tersedia: RAMnap {UpdateService.NormalizeVersion(info.Version)} " +
                   $"(terpasang {UpdateService.DisplayVersion}).");

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (!manual && !UpdateService.ShouldPrompt(info, _settings, now)) return;
            PresentUpdate(info, manual);
        }
        catch (Exception ex)
        {
            AddLog($"Cek pembaruan gagal: {ex.Message}");
        }
        finally
        {
            _updateCheckRunning = false;
        }
    }

    /// <summary>Saat start lewat login Windows (--background) dashboard tidak
    /// dipaksa muncul: cukup balloon tray, dan dialog tampil begitu dashboard
    /// dibuka. Start normal langsung menampilkan dialog.</summary>
    private void PresentUpdate(UpdateInfo info, bool manual)
    {
        if (!manual && _startHidden && !Visible)
        {
            try
            {
                _tray.ShowBalloonTip(8000,
                    $"RAMnap {UpdateService.NormalizeVersion(info.Version)} tersedia",
                    "Klik ikon tray untuk lihat perubahan dan memasang pembaruan.",
                    ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MainForm] balloon pembaruan gagal: {ex.Message}");
            }
            return;
        }
        ShowUpdateDialog();
    }

    private void ShowUpdateDialog()
    {
        if (_pendingUpdate == null)
        {
            Safe(() => StartUpdateCheck(manual: true));
            return;
        }

        var info = _pendingUpdate;
        _promptedVersion = info.Version;
        string version = UpdateService.NormalizeVersion(info.Version);

        using var dialog = new UpdateDialog(info);
        dialog.ShowDialog(this);

        switch (dialog.Choice)
        {
            case UpdateChoice.Install:
                AddLog($"Pembaruan {version} terunduh dan installer dijalankan. " +
                       "RAMnap ditutup agar installer bisa mengganti berkas.");
                // Keluar lewat jalur yang sama dengan menu tray: semua proses
                // beku dibangunkan dulu, jadi tidak ada yang tertinggal menggantung.
                _exitRequested = true;
                Close();
                break;

            case UpdateChoice.Skip:
                _settings.DismissedVersion = version;
                _settings.UpdateSnoozeUntilUnix = null;
                SaveSettings();
                _pendingUpdate = null;
                SetTrayUpdateItem(null);
                AddLog($"Pembaruan {version} diabaikan. Ditawarkan lagi saat versi berikutnya rilis.");
                break;

            default:
                _settings.UpdateSnoozeUntilUnix =
                    DateTimeOffset.UtcNow.Add(UpdateService.SnoozeDuration).ToUnixTimeSeconds();
                SaveSettings();
                AddLog($"Pembaruan {version} ditunda sampai " +
                       $"{DateTime.Now.Add(UpdateService.SnoozeDuration):d MMM yyyy}.");
                break;
        }
    }

    private void PromptPendingUpdateIfNeeded()
    {
        if (_pendingUpdate == null) return;
        if (string.Equals(_promptedVersion, _pendingUpdate.Version, StringComparison.OrdinalIgnoreCase)) return;
        ShowUpdateDialog();
    }

    private void SetTrayUpdateItem(UpdateInfo? info)
    {
        if (_trayUpdateItem == null) return;
        _trayUpdateItem.Visible = info != null;
        if (info != null)
            _trayUpdateItem.Text = $"Pembaruan {UpdateService.NormalizeVersion(info.Version)} tersedia\u2026";
    }
}
