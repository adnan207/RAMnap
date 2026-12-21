using System.Diagnostics;
using System.Runtime.InteropServices;
using Ramnap.Core;
using Ramnap.Native;
using Ramnap.UI;

namespace Ramnap;

/// <summary>Nama objek bernama (named event) untuk komunikasi antar-instance:
/// proses kedua (mis. dari install.ps1 / --exit) meminta instance yang sedang
/// berjalan keluar secara graceful — jalur keluar yang sama dengan menu tray
/// "Keluar", termasuk membangunkan semua proses beku.</summary>
internal static class AppSignals
{
    public const string ExitRequested = "Local\\RAMnap-ExitSignal";
}

internal static class Program
{
    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [STAThread]
    private static int Main(string[] args)
    {
        // Mode recover/sinyal dipakai skrip install/uninstall: tidak butuh GUI,
        // tidak butuh mutex, dan selalu keluar dengan cepat.
        if (args.Contains("--wake-all", StringComparer.OrdinalIgnoreCase))
        {
            var recovery = SuspendedProcessStore.RecoverOrphans(
                SuspendedProcessStore.DefaultPath, msg => Console.WriteLine(msg));
            Console.WriteLine($"WAKE-ALL resumed={recovery.Resumed} dropped={recovery.Dropped} failed={recovery.Failed}");
            return recovery.Failed > 0 ? 2 : 0;
        }

        if (args.Contains("--exit", StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                using var signal = EventWaitHandle.OpenExisting(AppSignals.ExitRequested);
                signal.Set();
                return 0;
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                // Tidak ada instance RAMnap yang berjalan (atau versi lama tanpa dukungan).
                return 3;
            }
        }

        if (args.Contains("--selftest"))
        {
            RunSelfTest();
            return 0;
        }

        if (args.Length >= 2 && args[0] == "--grouptest")
        {
            RunGroupTest(args[1]);
            return 0;
        }

        using var mutex = new Mutex(initiallyOwned: false, "Local\\RAMnap-SingleInstance");
        bool isNew;
        try { isNew = mutex.WaitOne(0); }
        catch (AbandonedMutexException) { isNew = true; }
        if (!isNew)
        {
            foreach (var p in Process.GetProcessesByName("RAMnap"))
            {
                if (p.Id != Environment.ProcessId && p.MainWindowHandle != IntPtr.Zero)
                {
                    ShowWindow(p.MainWindowHandle, 9);
                    SetForegroundWindow(p.MainWindowHandle);
                }
                p.Dispose();
            }
            return 0;
        }

        // Recovery orphan SEBELUM GUI berikutnya mulai bekerja: proses yang
        // tertinggal beku dari sesi sebelumnya (crash/killed) dibangunkan
        // sekarang. Pesan ringkasnya diteruskan ke log dashboard.
        var startupRecovery = SuspendedProcessStore.RecoverOrphans(SuspendedProcessStore.DefaultPath);
        string? startupNotice = null;
        if (startupRecovery.Resumed > 0 || startupRecovery.Failed > 0 || startupRecovery.Dropped > 0)
        {
            startupNotice = $"Recovery startup: {startupRecovery.Resumed} proses dibangunkan, {startupRecovery.Dropped} catatan dibuang, {startupRecovery.Failed} gagal dibangunkan.";
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(
            args.Contains("--background", StringComparer.OrdinalIgnoreCase),
            startupNotice));
        mutex.ReleaseMutex();
        return 0;
    }

    private static void RunGroupTest(string key)
    {
        var lines = new List<string>();
        void Log(string s) { lines.Add(s); Console.WriteLine(s); }

        var service = new SnapshotService();
        var engine = new RamEngine(new AppSettings());
        GroupInfo? group = null;
        try
        {
            var snap = service.Capture();
            group = snap.Groups.FirstOrDefault(g => g.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (group == null) { Log($"GROUPTEST FAIL grup '{key}' tidak ditemukan"); return; }

            Log($"Before: {group.DisplayName} procs={group.Count} ws={group.WorkingSetMb:F0}MB fg={group.IsForeground}");
            int trimmed = engine.TrimGroup(group, includeRoot: false);
            bool suspended = engine.SuspendGroup(group, manual: true);
            Log($"Trimmed={trimmed} Suspended={suspended}");

            Thread.Sleep(2000);
            var snap2 = service.Capture();
            var after = snap2.Groups.FirstOrDefault(g => g.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (after != null)
                Log($"After: ws={after.WorkingSetMb:F0}MB (hemat {group.WorkingSetMb - after.WorkingSetMb:F0}MB)");
        }
        catch (Exception ex)
        {
            Log($"GROUPTEST ERROR: {ex.Message}");
        }
        finally
        {
            if (group != null)
            {
                int resumed = engine.ResumeGroup(group);
                Log($"Resumed={resumed} proses");
            }
        }
        try { File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "grouptest-result.txt"), lines); }
        catch (Exception ex) { Log($"Gagal menulis grouptest-result.txt: {ex.Message}"); }
    }

    private static void RunSelfTest()
    {
        var lines = new List<string>();
        void Log(string s) { lines.Add(s); Console.WriteLine(s); }

        try
        {
            var (load, total, avail) = NativeMethods.GetMemoryStatus();
            Log($"MemoryLoad={load}% TotalGB={total / 1073741824.0:F1} AvailGB={avail / 1073741824.0:F1}");

            var service = new SnapshotService();
            var snap = service.Capture();
            Log($"Groups={snap.Groups.Count} ForegroundPid={snap.ForegroundPid}");
            foreach (var g in snap.Groups.Take(15))
                Log($"- {g.DisplayName} procs={g.Count} ws={g.WorkingSetMb:F0}MB priv={g.PrivateMb:F0}MB cpu={g.CpuPercent:F1}% fg={g.IsForeground} listener={g.HasListener}");

            using var ping = Process.Start(new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1")
            {
                UseShellExecute = false, CreateNoWindow = true
            })!;
            Thread.Sleep(500);
            uint pid = (uint)ping.Id;
            Log($"PingPid={pid} Parent={NativeMethods.GetParentPid(pid)} IoBytes={NativeMethods.GetIoBytes(pid)}");
            bool trim = NativeMethods.TrimWorkingSet(pid);
            bool susp = NativeMethods.Suspend(pid);
            Thread.Sleep(300);
            bool resum = NativeMethods.Resume(pid);
            Log($"Trim={trim} Suspend={susp} Resume={resum}");
            try { ping.Kill(); }
            catch (Exception ex) { Log($"Kill ping gagal (kemungkinan sudah exit): {ex.Message}"); }
            Log(susp && resum ? "SELFTEST OK" : "SELFTEST PARTIAL (cek akses proses)");
        }
        catch (Exception ex)
        {
            Log($"SELFTEST ERROR: {ex}");
        }

        try { File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "selftest-result.txt"), lines); }
        catch (Exception ex) { Log($"Gagal menulis selftest-result.txt: {ex.Message}"); }
    }
}
