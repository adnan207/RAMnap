namespace Ramnap.Core;

internal sealed class ProcInfo
{
    public int Pid { get; init; }
    public int ParentPid { get; init; }
    public string Name { get; init; } = "";
    public long WorkingSet { get; init; }
    public long PrivateBytes { get; init; }
    public bool HasMainWindow { get; init; }
    public bool WindowMinimized { get; set; }
    public string ExePath { get; init; } = "";
    public int ThreadCount { get; init; }
    public int HandleCount { get; init; }
    public double CpuPercent { get; set; }
    public double IoBytesPerSec { get; set; }
}

internal sealed class GroupInfo
{
    public required string Key { get; init; }
    public required string DisplayName { get; init; }
    public int RootPid { get; init; }
    public bool RootHasWindow { get; init; }
    public string RootExePath { get; init; } = "";
    public List<ProcInfo> Processes { get; } = [];
    public long WorkingSetBytes { get; set; }
    public long PrivateBytes { get; set; }
    public double CpuPercent { get; set; }
    public double IoBytesPerSec { get; set; }
    public bool IsForeground { get; set; }
    public HashSet<int> ListenerPids { get; } = [];
    public bool HasListener => ListenerPids.Count > 0;
    public string StatusText { get; set; } = "Aktif";

    public bool HasVisibleWindow => Processes.Any(p => p.HasMainWindow && !p.WindowMinimized);

    public int ThreadCountTotal => Processes.Sum(p => p.ThreadCount);
    public int HandleCountTotal => Processes.Sum(p => p.HandleCount);
    public int Count => Processes.Count;
    public double WorkingSetMb => WorkingSetBytes / 1024.0 / 1024.0;
    public double PrivateMb => PrivateBytes / 1024.0 / 1024.0;
}

internal sealed class Snapshot
{
    public required List<GroupInfo> Groups { get; init; }
    public required Dictionary<int, ProcInfo> ByPid { get; init; }
    public uint ForegroundPid { get; init; }
    public uint MemoryLoadPercent { get; init; }
    public ulong TotalPhysicalBytes { get; init; }
    public ulong AvailableBytes { get; init; }
    public DateTime TakenAt { get; init; } = DateTime.Now;
}

internal sealed class AppSettings
{
    public bool AutoDeepSleep { get; set; } = true;
    public bool UrgentTrim { get; set; } = true;
    public int IdleSeconds { get; set; } = 60;
    public int RamThresholdPercent { get; set; } = 90;
    public int SampleSeconds { get; set; } = 2;
    public List<string> LockedGroups { get; set; } = [];
    public List<string> NeverSuspendGroups { get; set; } = ["spotify", "brave", "chrome", "msedge"];

    // Tampilan (prototype): tema hanya dark/light, aksen, bahasa, reduce motion.
    public string ThemeName { get; set; } = "dark";
    public string AccentName { get; set; } = "amber";
    public string Language { get; set; } = "id";
    public bool ReduceMotion { get; set; }
    public bool ProtectAudio { get; set; } = true;

    // Pembaruan. Waktu disimpan sebagai Unix detik (UTC) agar tidak ada ambiguitas
    // zona waktu saat settings.json dibaca ulang di mesin lain.
    public bool AutoCheckUpdates { get; set; } = true;
    public long? LastUpdateCheckUnix { get; set; }
    public string? DismissedVersion { get; set; }
    public long? UpdateSnoozeUntilUnix { get; set; }
}

internal sealed class GroupRuntime
{
    public DateTime? IdleSince { get; set; }
    public HashSet<int> SuspendedPids { get; } = [];
    public HashSet<int> KnownPids { get; } = [];
    public bool EcoApplied { get; set; }
    public DateTime LastAutoTrim { get; set; } = DateTime.MinValue;
    public string LastAction { get; set; } = "-";
}
