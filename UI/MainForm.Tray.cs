using Ramnap.Native;

namespace Ramnap.UI;

using static Ramnap.UI.Theme;

internal sealed partial class MainForm
{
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
        catch (Exception ex)
        {
            // Umumnya form sudah dispose saat hook foreground masih menembak;
            // bukan error fatal, tapi dicatat agar tidak hilang tanpa jejak.
            System.Diagnostics.Debug.WriteLine($"[MainForm] OnForegroundTouched BeginInvoke gagal: {ex.Message}");
        }
    }

    private void ShowFromTray()
    {
        Visible = true;
        WindowState = FormWindowState.Normal;
        Activate();
        _list.Invalidate(true);
        Safe(Tick);
        Safe(PromptPendingUpdateIfNeeded);
    }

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
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[MainForm] ShowBalloonTip gagal: {ex.Message}");
                }
            }
            return;
        }
        if (_snapshot != null) _engine.ResumeAll(_snapshot);
        _exitWait?.Unregister(null);
        _exitSignal?.Dispose();
        NativeMethods.RemoveHook(_fgHook);
        _timer.Stop();
        _tray.Visible = false;
        _tray.Icon?.Dispose();
        _tray.Dispose();
        SaveSettings();
        base.OnFormClosing(e);
    }
}
