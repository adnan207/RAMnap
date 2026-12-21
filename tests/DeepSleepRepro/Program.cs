using System.Diagnostics;
using Ramnap.Core;
using Ramnap.Native;

var ping = Process.Start(new ProcessStartInfo("ping.exe", "-n 300 127.0.0.1")
{
    UseShellExecute = false, CreateNoWindow = true
})!;
try
{
    var settings = new AppSettings { AutoDeepSleep = true, UrgentTrim = false, IdleSeconds = 30 };
    // Store temp: jangan sampai test mencemari suspended.json asli user.
    var storePath = Path.Combine(Path.GetTempPath(), "ramnap-deepsleep-test.json");
    var engine = new RamEngine(settings, new SuspendedProcessStore(storePath));
    engine.LogAdded += l => Console.WriteLine("LOG " + l);

    var t0 = new DateTime(2026, 1, 1, 12, 0, 0);
    var switchAt = t0.AddSeconds(70);

    Snapshot Snap(DateTime t, bool fg)
    {
        var g = new GroupInfo { Key = "ping", DisplayName = "ping", RootPid = ping.Id };
        g.Processes.Add(new ProcInfo { Pid = ping.Id, Name = "ping" });
        g.CpuPercent = 0; g.IoBytesPerSec = 0; g.IsForeground = fg;
        return new Snapshot
        {
            Groups = [g],
            ByPid = new() { [ping.Id] = g.Processes[0] },
            MemoryLoadPercent = 40,
            ForegroundPid = fg ? (uint)ping.Id : 0u,
            TakenAt = t
        };
    }

    DateTime? suspendedAt = null;
    for (int s = 0; s <= 60 && suspendedAt == null; s += 10)
    {
        engine.Evaluate(Snap(t0.AddSeconds(s), fg: true));
        if (engine.RuntimeFor("ping").SuspendedPids.Count > 0) suspendedAt = t0.AddSeconds(s);
    }
    for (int s = 70; s <= 130 && suspendedAt == null; s += 10)
    {
        engine.Evaluate(Snap(t0.AddSeconds(s), fg: false));
        if (engine.RuntimeFor("ping").SuspendedPids.Count > 0) suspendedAt = t0.AddSeconds(s);
    }

    if (suspendedAt == null)
    {
        Console.WriteLine("VERDICT: FAIL (never suspended within window)");
        return 2;
    }
    double afterSwitch = (suspendedAt.Value - switchAt).TotalSeconds;
    Console.WriteLine($"suspended {afterSwitch:F0}s after switch (IdleSeconds=30)");
    Console.WriteLine(afterSwitch < 30 ? "VERDICT: BUG" : "VERDICT: OK");
    return afterSwitch < 30 ? 1 : 0;
}
finally
{
    NativeMethods.Resume((uint)ping.Id);
    try { ping.Kill(); } catch (Exception ex) { Console.WriteLine($"Kill ping gagal: {ex.Message}"); }
    try { File.Delete(Path.Combine(Path.GetTempPath(), "ramnap-deepsleep-test.json")); } catch (Exception ex) { Console.WriteLine($"Hapus store test gagal: {ex.Message}"); }
}
