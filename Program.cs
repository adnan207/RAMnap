using System.Diagnostics;
using System.Runtime.InteropServices;
using Ramnap.Core;
using Ramnap.Native;
using Ramnap.UI;

namespace Ramnap;

internal static class Program
{
    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Contains("--selftest"))
        {
            RunSelfTest();
            return;
        }

        if (args.Length >= 2 && args[0] == "--grouptest")
        {
            RunGroupTest(args[1]);
            return;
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
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(args.Contains("--background", StringComparer.OrdinalIgnoreCase)));
        mutex.ReleaseMutex();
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
        catch {   }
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
            try { ping.Kill(); } catch {   }
            Log(susp && resum ? "SELFTEST OK" : "SELFTEST PARTIAL (cek akses proses)");
        }
        catch (Exception ex)
        {
            Log($"SELFTEST ERROR: {ex}");
        }

        try { File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "selftest-result.txt"), lines); }
        catch {   }
    }
}
