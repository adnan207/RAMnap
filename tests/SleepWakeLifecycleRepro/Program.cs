using System.Diagnostics;
using Ramnap.Core;
using Ramnap.Native;

Process StartPing() => Process.Start(new ProcessStartInfo("ping.exe", "-n 300 127.0.0.1")
{
    UseShellExecute = false, CreateNoWindow = true
})!;

var root = StartPing();
var child = StartPing();
try
{
    var settings = new AppSettings { AutoDeepSleep = true, UrgentTrim = false, IdleSeconds = 60 };
    // Store temp: jangan sampai test mencemari suspended.json asli user.
    var storePath = Path.Combine(Path.GetTempPath(), "ramnap-lifecycle-test.json");
    var engine = new RamEngine(settings, new SuspendedProcessStore(storePath));
    engine.LogAdded += l => Console.WriteLine("LOG " + l);

    var t0 = new DateTime(2026, 1, 1, 12, 0, 0);
    var rootProc = new ProcInfo { Pid = root.Id, Name = "fakeapp", HasMainWindow = true };
    var childProc = new ProcInfo { Pid = child.Id, Name = "fakeapp", HasMainWindow = false, ParentPid = root.Id };

    Snapshot Snap(DateTime t, bool minimized, uint fgPid)
    {
        rootProc.WindowMinimized = minimized;
        var g = new GroupInfo { Key = "fakeapp", DisplayName = "FakeApp", RootPid = root.Id, RootHasWindow = true, IsForeground = fgPid == (uint)root.Id };
        g.Processes.Add(rootProc);
        g.Processes.Add(childProc);
        return new Snapshot
        {
            Groups = [g],
            ByPid = new() { [root.Id] = rootProc, [child.Id] = childProc },
            MemoryLoadPercent = 40,
            ForegroundPid = fgPid,
            TakenAt = t
        };
    }

    var rt = engine.RuntimeFor("fakeapp");
    bool ChildFrozen() => rt.SuspendedPids.Contains(child.Id);

    engine.Evaluate(Snap(t0, minimized: false, fgPid: 0u));
    engine.Evaluate(Snap(t0.AddSeconds(120), minimized: false, fgPid: 0u));
    bool phaseA = !ChildFrozen();
    Console.WriteLine(phaseA ? "phase A OK (visible window not slept)"
                             : "phase A BUG (visible open window was deep-slept)");

    engine.Evaluate(Snap(t0.AddSeconds(130), minimized: true, fgPid: 0u));
    engine.Evaluate(Snap(t0.AddSeconds(130 + 59), minimized: true, fgPid: 0u));
    bool bEarly = !ChildFrozen();
    engine.Evaluate(Snap(t0.AddSeconds(130 + 61), minimized: true, fgPid: 0u));
    bool phaseB = bEarly && ChildFrozen();
    Console.WriteLine($"phase B earlyOk={bEarly} sleptAt61={ChildFrozen()}");
    Console.WriteLine(phaseB ? "phase B OK (minimized: sleeps at 60s idle)"
                             : "phase B BUG (minimized timing wrong)");

    engine.Evaluate(Snap(t0.AddSeconds(200), minimized: false, fgPid: (uint)root.Id));
    bool wokeOnClick = !ChildFrozen();
    Console.WriteLine(wokeOnClick ? "phase C1 OK (click woke app automatically)"
                                  : "phase C1 BUG (click did not wake app)");

    engine.Evaluate(Snap(t0.AddSeconds(205), minimized: true, fgPid: 0u));
    engine.Evaluate(Snap(t0.AddSeconds(205 + 30), minimized: true, fgPid: 0u));
    bool cEarly = !ChildFrozen();
    engine.Evaluate(Snap(t0.AddSeconds(205 + 61), minimized: true, fgPid: 0u));
    bool phaseC = wokeOnClick && cEarly && ChildFrozen();
    Console.WriteLine($"phase C earlyOk={cEarly} reSleptAt61={ChildFrozen()}");
    Console.WriteLine(phaseC ? "phase C OK (wake resets 60s timer, re-sleeps after 60s)"
                             : "phase C BUG (woken app re-slept immediately or never)");

    bool wokeViaHook = engine.WakeForForegroundPid((uint)root.Id) && !ChildFrozen();
    engine.Evaluate(Snap(t0.AddSeconds(400), minimized: true, fgPid: 0u));
    bool dEarly = !ChildFrozen();
    engine.Evaluate(Snap(t0.AddSeconds(400 + 61), minimized: true, fgPid: 0u));
    bool phaseD = wokeViaHook && dEarly && ChildFrozen();
    Console.WriteLine($"phase D hookWoke={wokeViaHook} earlyOk={dEarly} sleptAt61={ChildFrozen()}");
    Console.WriteLine(phaseD ? "phase D OK (hook wake resets 60s timer)"
                             : "phase D BUG (hook-woken app re-slept on stale idle clock)");

    bool ok = phaseA && phaseB && phaseC && phaseD;
    Console.WriteLine(ok ? "VERDICT: OK" : "VERDICT: BUG");
    return ok ? 0 : 1;
}
finally
{
    NativeMethods.Resume((uint)root.Id);
    NativeMethods.Resume((uint)child.Id);
    try { root.Kill(); } catch (Exception ex) { Console.WriteLine($"Kill root gagal: {ex.Message}"); }
    try { child.Kill(); } catch (Exception ex) { Console.WriteLine($"Kill child gagal: {ex.Message}"); }
    try { File.Delete(Path.Combine(Path.GetTempPath(), "ramnap-lifecycle-test.json")); } catch (Exception ex) { Console.WriteLine($"Hapus store test gagal: {ex.Message}"); }
}
