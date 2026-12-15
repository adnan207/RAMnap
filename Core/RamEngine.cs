using Ramnap.Native;

namespace Ramnap.Core;

internal sealed class RamEngine
{
    private static readonly HashSet<string> NeverSuspendProcesses =
    [
        "ffmpeg", "ffprobe", "blender", "handbrakecli", "handbrake", "obs64", "obs",
        "resolve", "premierepro", "afterfx", "vegas", "shotcut", "kdenlive",
        "snippingtool", "screenclippinghost", "calculatorapp", "paintstudio.view",
        "mspaint", "notepad", "narrator", "magnify", "osk", "utilman",
        "dwm", "csrss", "winlogon", "wininit", "services", "lsass", "smss", "msmpeng", "registry"
    ];

    private readonly AppSettings _settings;
    private readonly Dictionary<string, GroupRuntime> _runtime = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<int, int> _parentByPid = [];

    public event Action<string>? LogAdded;

    public RamEngine(AppSettings settings) => _settings = settings;

    public GroupRuntime RuntimeFor(string key)
    {
        if (!_runtime.TryGetValue(key, out var r)) { r = new GroupRuntime(); _runtime[key] = r; }
        return r;
    }

    public bool IsLocked(string key) => _settings.LockedGroups.Contains(key, StringComparer.OrdinalIgnoreCase);

    private void Log(string msg) => LogAdded?.Invoke($"[{DateTime.Now:HH:mm:ss}] {msg}");

    private bool HasHeavyProcess(GroupInfo g) => g.Processes.Any(p => NeverSuspendProcesses.Contains(p.Name));
    private bool IsMediaOrBrowser(string key) => _settings.NeverSuspendGroups.Contains(key, StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> ServerGroups =
        ["bun", "node", "agy", "opencode", "python", "pythonw", "java", "javaw", "deno", "ruby", "php"];
    public static bool IsServerGroup(GroupInfo g) =>
        ServerGroups.Contains(g.Key) && g.ListenerPids.Contains(g.RootPid);

    private static bool IsIdle(GroupInfo g) => g.CpuPercent < 2.0 && g.IoBytesPerSec < 100_000;

    public void Evaluate(Snapshot snap)
    {
        _parentByPid = snap.ByPid.ToDictionary(kv => kv.Key, kv => kv.Value.ParentPid);

        WakeForForegroundPid(snap.ForegroundPid);

        var now = snap.TakenAt;
        bool urgent = _settings.UrgentTrim && snap.MemoryLoadPercent >= _settings.RamThresholdPercent;

        foreach (var g in snap.Groups)
        {
            var rt = RuntimeFor(g.Key);
            rt.KnownPids.Clear();
            foreach (var p in g.Processes) rt.KnownPids.Add(p.Pid);
            bool locked = IsLocked(g.Key);
            bool heavy = HasHeavyProcess(g);

            if (IsIdle(g) && !g.IsForeground && !g.HasVisibleWindow) rt.IdleSince ??= now; else rt.IdleSince = null;

            if (rt.SuspendedPids.Count > 0)
            {
                g.StatusText = "Deep-sleep";
                if (g.IsForeground)
                {
                    ResumeGroup(g);
                    Log($"{g.DisplayName} kembali ke foreground, dibangunkan.");
                }
                continue;
            }

            g.StatusText = g.IsForeground ? "Foreground" : (!IsIdle(g) ? "Aktif" : "Idle");
            if (locked) g.StatusText += " (terkunci)";
            else if (heavy) g.StatusText += " (GPU berat)";
            else if (IsServerGroup(g)) g.StatusText += " (server aktif)";

            if (g.IsForeground || locked) continue;

            bool idleLongEnough = rt.IdleSince is { } since && (now - since).TotalSeconds >= _settings.IdleSeconds;
            if (_settings.AutoDeepSleep && idleLongEnough && !g.HasVisibleWindow && !IsMediaOrBrowser(g.Key) && !IsServerGroup(g) && !heavy)
            {
                if (SuspendGroup(g, manual: false))
                    Log($"{g.DisplayName} idle {_settings.IdleSeconds}s, masuk deep-sleep.");
                continue;
            }

            if (!heavy && !g.HasVisibleWindow && IsIdle(g) && (now - rt.LastAutoTrim).TotalSeconds >= 60)
            {
                rt.LastAutoTrim = now;
                int trimmed = TrimGroup(g, includeRoot: true);
                if (trimmed > 0) rt.LastAction = $"Trim {now:HH:mm:ss}";
            }

            if (urgent && !heavy && !IsMediaOrBrowser(g.Key) && (now - rt.LastAutoTrim).TotalSeconds >= 30
                && g.CpuPercent < 10.0)
            {
                rt.LastAutoTrim = now;
                int n = TrimGroup(g, includeRoot: false);
                if (n > 0) Log($"RAM {snap.MemoryLoadPercent}%, trim {n} proses {g.DisplayName}.");
            }
        }
    }

    public bool WakeForForegroundPid(uint pid)
    {
        if (pid == 0) return false;
        bool woke = false;
        foreach (var (key, rt) in _runtime.ToList())
        {
            if (rt.SuspendedPids.Count == 0) continue;
            if (!TouchesForeground(rt, (int)pid)) continue;
            foreach (var p in rt.SuspendedPids.ToList()) NativeMethods.Resume((uint)p);
            rt.SuspendedPids.Clear();
            rt.IdleSince = null;
            Log($"{key} disentuh user, dibangunkan.");
            woke = true;
        }
        return woke;
    }

    private bool TouchesForeground(GroupRuntime rt, int pid)
    {
        if (rt.KnownPids.Contains(pid) || rt.SuspendedPids.Contains(pid)) return true;
        foreach (int known in rt.KnownPids)
            if (ChainReaches(known, pid)) return true;
        return ChainReachesAny(pid, rt.KnownPids.Union(rt.SuspendedPids));
    }

    private int ParentOf(int pid) =>
        _parentByPid.TryGetValue(pid, out int parent) ? parent : NativeMethods.GetParentPid((uint)pid);

    private bool ChainReaches(int from, int target)
    {
        var seen = new HashSet<int> { from };
        int cur = from;
        for (int i = 0; i < 16; i++)
        {
            int parent = ParentOf(cur);
            if (parent == 0 || !seen.Add(parent)) break;
            if (parent == target) return true;
            cur = parent;
        }
        return false;
    }

    private bool ChainReachesAny(int from, IEnumerable<int> targets)
    {
        var set = targets.ToHashSet();
        var seen = new HashSet<int> { from };
        int cur = from;
        for (int i = 0; i < 16; i++)
        {
            int parent = ParentOf(cur);
            if (parent == 0 || !seen.Add(parent)) break;
            if (set.Contains(parent)) return true;
            cur = parent;
        }
        return false;
    }

    public int DeepSleepIdleNow(Snapshot snap)
    {
        int count = 0;
        foreach (var g in snap.Groups)
        {
            if (g.IsForeground || g.HasVisibleWindow || IsLocked(g.Key) || IsMediaOrBrowser(g.Key) || IsServerGroup(g)) continue;
            if (HasHeavyProcess(g) || !IsIdle(g)) continue;
            if (SuspendGroup(g, manual: false)) count++;
        }
        if (count > 0) Log($"{count} grup background masuk deep-sleep.");
        return count;
    }


    public int TrimGroup(GroupInfo g, bool includeRoot)
    {
        int n = 0;
        foreach (var p in g.Processes)
        {
            if (NeverSuspendProcesses.Contains(p.Name)) continue;
            if (!includeRoot && p.Pid == g.RootPid) continue;
            if (NativeMethods.TrimWorkingSet((uint)p.Pid))
            {
                n++;
                RuntimeFor(g.Key).LastAction = $"Trim {DateTime.Now:HH:mm:ss}";
            }
        }
        return n;
    }

    public bool SuspendGroup(GroupInfo g, bool manual)
    {
        var rt = RuntimeFor(g.Key);
        foreach (var p in g.Processes) rt.KnownPids.Add(p.Pid);
        bool single = g.Count == 1;
        int n = 0;
        foreach (var p in g.Processes)
        {
            if (NeverSuspendProcesses.Contains(p.Name)) continue;
            if (g.ListenerPids.Contains(p.Pid)) continue;
            if (p.HasMainWindow) continue;
            if (!single && p.Pid == g.RootPid && g.RootHasWindow) continue;
            if (NativeMethods.Suspend((uint)p.Pid))
            {
                rt.SuspendedPids.Add(p.Pid);
                NativeMethods.TrimWorkingSet((uint)p.Pid);
                n++;
            }
        }
        if (!single && g.RootHasWindow && !NeverSuspendProcesses.Contains(g.Key))
            NativeMethods.TrimWorkingSet((uint)g.RootPid);
        if (n > 0)
        {
            rt.LastAction = $"Suspend {DateTime.Now:HH:mm:ss}";
            if (manual) Log($"{g.DisplayName}: {n} proses dibekukan (manual).");
            return true;
        }
        return false;
    }

    public int ResumeGroup(GroupInfo g)
    {
        var rt = RuntimeFor(g.Key);
        var targets = new HashSet<int>(rt.SuspendedPids);
        foreach (var p in g.Processes) targets.Add(p.Pid);
        int n = 0;
        foreach (var pid in targets)
        {
            if (rt.SuspendedPids.Contains(pid) && NativeMethods.Resume((uint)pid)) n++;
            else if (!rt.SuspendedPids.Contains(pid)) NativeMethods.Resume((uint)pid);
        }
        rt.SuspendedPids.Clear();
        rt.IdleSince = null;
        if (n > 0) rt.LastAction = $"Resume {DateTime.Now:HH:mm:ss}";
        return n;
    }

    public bool SetEco(GroupInfo g, bool on)
    {
        var rt = RuntimeFor(g.Key);
        bool any = false;
        foreach (var p in g.Processes)
        {
            if (NeverSuspendProcesses.Contains(p.Name)) continue;
            if (NativeMethods.SetEcoThrottling((uint)p.Pid, on)) any = true;
        }
        rt.EcoApplied = on;
        rt.LastAction = on ? $"Eco {DateTime.Now:HH:mm:ss}" : $"Eco off {DateTime.Now:HH:mm:ss}";
        return any;
    }

    public void ResumeAll(Snapshot snap)
    {
        foreach (var g in snap.Groups) ResumeGroup(g);
        foreach (var rt in _runtime.Values)
        {
            foreach (var pid in rt.SuspendedPids.ToList()) NativeMethods.Resume((uint)pid);
            rt.SuspendedPids.Clear();
        }
        Log("Semua grup dibangunkan.");
    }
}
