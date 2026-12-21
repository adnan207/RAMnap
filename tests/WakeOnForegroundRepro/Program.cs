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
    var settings = new AppSettings { AutoDeepSleep = true, UrgentTrim = false, IdleSeconds = 5 };
    // Store temp bersama untuk kedua engine: jangan cemari suspended.json asli user.
    var storePath = Path.Combine(Path.GetTempPath(), "ramnap-wakefg-test.json");
    var engine = new RamEngine(settings, new SuspendedProcessStore(storePath));
    engine.LogAdded += l => Console.WriteLine("LOG " + l);

    var t0 = new DateTime(2026, 1, 1, 12, 0, 0);
    var rootProc = new ProcInfo { Pid = root.Id, Name = "fakeapp", HasMainWindow = true, WindowMinimized = true };
    var childProc = new ProcInfo { Pid = child.Id, Name = "fakeapp", HasMainWindow = false };

    Snapshot WithGroup(DateTime t)
    {
        var g = new GroupInfo { Key = "fakeapp", DisplayName = "FakeApp", RootPid = root.Id, RootHasWindow = true };
        g.Processes.Add(rootProc);
        g.Processes.Add(childProc);
        return new Snapshot
        {
            Groups = [g],
            ByPid = new() { [root.Id] = rootProc, [child.Id] = childProc },
            MemoryLoadPercent = 40,
            ForegroundPid = 0u,
            TakenAt = t
        };
    }

    engine.Evaluate(WithGroup(t0));
    engine.Evaluate(WithGroup(t0.AddSeconds(10)));
    var rt = engine.RuntimeFor("fakeapp");
    Console.WriteLine($"after suspend: suspended contains child={rt.SuspendedPids.Contains(child.Id)}, root={rt.SuspendedPids.Contains(root.Id)}");
    if (!rt.SuspendedPids.Contains(child.Id))
    {
        Console.WriteLine("VERDICT: FAIL (setup: child was not suspended)");
        return 2;
    }

    var clicked = new Snapshot
    {
        Groups = [],
        ByPid = new() { [root.Id] = rootProc, [child.Id] = childProc },
        MemoryLoadPercent = 40,
        ForegroundPid = (uint)root.Id,
        TakenAt = t0.AddSeconds(20)
    };
    engine.Evaluate(clicked);

    bool woke = rt.SuspendedPids.Count == 0;
    Console.WriteLine($"after owner-foreground tick: suspendedCount={rt.SuspendedPids.Count}");
    bool phaseA = woke;
    Console.WriteLine(phaseA ? "phase A OK (owner pid in same group)"
                             : "phase A BUG (children stayed frozen)");

    NativeMethods.Resume((uint)child.Id);
    var engine2 = new RamEngine(settings, new SuspendedProcessStore(storePath));
    engine2.LogAdded += l => Console.WriteLine("LOG " + l);
    var termProc = new ProcInfo { Pid = root.Id, Name = "ide", HasMainWindow = true, ParentPid = 0 };
    var termChild = new ProcInfo { Pid = child.Id, Name = "termapp", HasMainWindow = false, ParentPid = root.Id };
    Snapshot WithTermApp(DateTime t)
    {
        var g = new GroupInfo { Key = "termapp", DisplayName = "TermApp", RootPid = child.Id };
        g.Processes.Add(termChild);
        return new Snapshot
        {
            Groups = [g],
            ByPid = new() { [root.Id] = termProc, [child.Id] = termChild },
            MemoryLoadPercent = 40,
            ForegroundPid = 0u,
            TakenAt = t
        };
    }
    engine2.Evaluate(WithTermApp(t0));
    engine2.Evaluate(WithTermApp(t0.AddSeconds(10)));
    var rt2 = engine2.RuntimeFor("termapp");
    var clicked2 = new Snapshot
    {
        Groups = [],
        ByPid = new() { [root.Id] = termProc, [child.Id] = termChild },
        MemoryLoadPercent = 40,
        ForegroundPid = (uint)root.Id,
        TakenAt = t0.AddSeconds(20)
    };
    engine2.Evaluate(clicked2);
    bool phaseB = rt2.SuspendedPids.Count == 0;
    Console.WriteLine(phaseB ? "phase B OK (ancestor foreground woke frozen descendant)"
                             : "phase B BUG (frozen descendant stayed frozen)");
    bool ok = phaseA && phaseB;
    Console.WriteLine(ok ? "VERDICT: OK" : "VERDICT: BUG");
    return ok ? 0 : 1;
}
finally
{
    NativeMethods.Resume((uint)root.Id);
    NativeMethods.Resume((uint)child.Id);
    try { root.Kill(); } catch (Exception ex) { Console.WriteLine($"Kill root gagal: {ex.Message}"); }
    try { child.Kill(); } catch (Exception ex) { Console.WriteLine($"Kill child gagal: {ex.Message}"); }
    try { File.Delete(Path.Combine(Path.GetTempPath(), "ramnap-wakefg-test.json")); } catch (Exception ex) { Console.WriteLine($"Hapus store test gagal: {ex.Message}"); }
}
