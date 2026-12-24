using System.Diagnostics;
using Ramnap.Native;

namespace Ramnap.Core;

internal sealed class SnapshotService
{
    private static readonly HashSet<string> StopAncestors =
        ["explorer", "dwm", "csrss", "winlogon", "wininit", "services", "lsass", "svchost"];

    private static readonly HashSet<string> HiddenRoots =
    [
        "explorer", "dwm", "csrss", "winlogon", "wininit", "services", "lsass", "svchost",
        "searchhost", "searchindexer", "msmpeng", "nissrv", "textinputhost", "taskmgr",
        "shellexperiencehost", "startmenuexperiencehost", "runtimebroker", "applicationframehost",
        "phoneexperiencehost", "conhost", "fontdrvhost", "sihost", "taskhostw", "ctfmon",
        "audiodg", "wmiprvse", "registry", "memory compression", "secure system", "ramnap",
        "nvcontainer", "nvsphelper64", "nvdisplaycontainer", "crossdeviceservice",
        "widgetservice", "widgetboard", "gamebarpresencewriter", "quicksearch", "vbcscompiler"
    ];

    private static readonly HashSet<string> KnownRoots =
    [
        "antigravity", "antigravityide", "code", "brave", "chrome", "msedge", "spotify", "gemini", "bun",
        "node", "agy", "opencode", "python", "pythonw", "java", "javaw", "devenv", "idea64", "idea",
        "pycharm64", "webstorm64", "goland64", "discord", "slack", "teams", "obs64",
        "blender", "figma", "whatsapp", "telegram"
    ];

    private static readonly Dictionary<string, string> FriendlyNames = new()
    {
        ["antigravity"] = "Antigravity IDE", ["antigravityide"] = "Antigravity IDE", ["code"] = "VS Code", ["brave"] = "Brave Browser",
        ["chrome"] = "Chrome", ["msedge"] = "Edge", ["spotify"] = "Spotify", ["gemini"] = "Gemini",
        ["bun"] = "Bun", ["node"] = "Node.js", ["agy"] = "agy", ["idea64"] = "IntelliJ IDEA",
        ["devenv"] = "Visual Studio", ["obs64"] = "OBS Studio", ["blender"] = "Blender"
    };

    private readonly Dictionary<int, (TimeSpan Cpu, ulong Io, DateTime At)> _prev = [];
    private HashSet<int> _listenerPids = [];
    private DateTime _listenersAt = DateTime.MinValue;

    public Snapshot Capture()
    {
        var procs = new List<ProcInfo>();
        var byPid = new Dictionary<int, ProcInfo>();
        var now = DateTime.Now;

        foreach (var p in Process.GetProcesses())
        {
            try
            {
                int pid = p.Id;
                string name = p.ProcessName.ToLowerInvariant().Replace(" ", "");
                long ws = p.WorkingSet64;
                long priv = 0;
                try { priv = p.PrivateMemorySize64; }
                catch (Exception ex)
                {
                    // Proses lain (mis. milik user/admin lain) sering menolak akses;
                    // nilai 0 dipakai dan kegagalan dicatat di debug output.
                    System.Diagnostics.Debug.WriteLine($"[Snapshot] PrivateMemorySize64 pid {pid} gagal: {ex.Message}");
                }
                bool hasWindow = false;
                bool windowMinimized = false;
                try
                {
                    hasWindow = p.MainWindowHandle != IntPtr.Zero;
                    windowMinimized = hasWindow && NativeMethods.IsWindowMinimized(p.MainWindowHandle);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[Snapshot] MainWindowHandle pid {pid} gagal: {ex.Message}");
                }
                string exePath = "";
                try { exePath = p.MainModule?.FileName ?? ""; }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[Snapshot] MainModule pid {pid} gagal: {ex.Message}");
                }

                int threads = 0, handles = 0;
                try { threads = p.Threads.Count; } catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[Snapshot] Threads pid {pid}: {ex.Message}"); }
                try { handles = p.HandleCount; } catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[Snapshot] HandleCount pid {pid}: {ex.Message}"); }

                TimeSpan cpu = p.TotalProcessorTime;
                ulong io = NativeMethods.GetIoBytes((uint)pid);
                int parent = NativeMethods.GetParentPid((uint)pid);

                double cpuPct = 0, ioRate = 0;
                if (_prev.TryGetValue(pid, out var prev))
                {
                    double secs = (now - prev.At).TotalSeconds;
                    if (secs > 0.2)
                    {
                        double dCpu = (cpu - prev.Cpu).TotalSeconds;
                        cpuPct = Math.Max(0, dCpu / secs / Environment.ProcessorCount * 100.0);
                        long dIo = (long)(io - prev.Io);
                        ioRate = dIo > 0 ? dIo / secs : 0;
                    }
                }
                _prev[pid] = (cpu, io, now);

                var info = new ProcInfo
                {
                    Pid = pid, ParentPid = parent, Name = name, WorkingSet = ws,
                    PrivateBytes = priv, HasMainWindow = hasWindow, WindowMinimized = windowMinimized,
                    ExePath = exePath, ThreadCount = threads, HandleCount = handles,
                    CpuPercent = cpuPct, IoBytesPerSec = ioRate
                };
                procs.Add(info);
                byPid[pid] = info;
            }
            catch (Exception ex)
            {
                // Proses yang exit di tengah enumerasi (race lazim) dilewati snapshot ini.
                System.Diagnostics.Debug.WriteLine($"[Snapshot] proses dilewati: {ex.Message}");
            }
            finally { p.Dispose(); }
        }

        var dead = _prev.Keys.Where(k => !byPid.ContainsKey(k)).ToList();
        foreach (var k in dead) _prev.Remove(k);

        if ((now - _listenersAt).TotalSeconds >= 15)
        {
            _listenerPids = NativeMethods.GetListenerPids();
            _listenersAt = now;
        }

        var groups = new Dictionary<string, GroupInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var proc in procs)
        {
            var root = ResolveRoot(proc, byPid);
            if (!groups.TryGetValue(root.Name, out var g))
            {
                g = new GroupInfo
                {
                    Key = root.Name,
                    DisplayName = FriendlyNames.TryGetValue(root.Name, out var f) ? f : root.Name,
                    RootPid = root.Pid,
                    RootHasWindow = root.HasMainWindow,
                    RootExePath = root.ExePath
                };
                groups[root.Name] = g;
            }
            g.Processes.Add(proc);
            g.WorkingSetBytes += proc.WorkingSet;
            g.PrivateBytes += proc.PrivateBytes;
            g.CpuPercent += proc.CpuPercent;
            g.IoBytesPerSec += proc.IoBytesPerSec;
            if (_listenerPids.Contains(proc.Pid)) g.ListenerPids.Add(proc.Pid);
        }

        uint fgPid = NativeMethods.GetForegroundPid();
        foreach (var g in groups.Values)
        {
            g.IsForeground = g.Processes.Any(p => p.Pid == fgPid);
        }

        var visible = groups.Values
            .Where(g => !HiddenRoots.Contains(g.Key) && (KnownRoots.Contains(g.Key) || g.WorkingSetMb > 250))
            .OrderByDescending(g => g.WorkingSetBytes)
            .ToList();

        var (load, total, avail) = NativeMethods.GetMemoryStatus();
        return new Snapshot
        {
            Groups = visible, ByPid = byPid, ForegroundPid = fgPid,
            MemoryLoadPercent = load, TotalPhysicalBytes = total, AvailableBytes = avail, TakenAt = now
        };
    }

    private static ProcInfo ResolveRoot(ProcInfo start, Dictionary<int, ProcInfo> byPid)
    {
        var cur = start;
        var visited = new HashSet<int> { start.Pid };
        while (!KnownRoots.Contains(cur.Name)
               && cur.ParentPid != 0 && byPid.TryGetValue(cur.ParentPid, out var parent))
        {
            if (StopAncestors.Contains(parent.Name)) break;
            if (!visited.Add(parent.Pid)) break;
            cur = parent;
        }
        return cur;
    }
}
