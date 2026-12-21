using System.Runtime.InteropServices;

namespace Ramnap.Native;

internal enum ResumeOutcome { Resumed, NotFound, Failed }

internal static partial class NativeMethods
{
    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    public const uint PROCESS_SET_QUOTA = 0x0100;
    public const uint PROCESS_SUSPEND_RESUME = 0x0800;
    public const uint PROCESS_QUERY_INFORMATION = 0x0400;

    private const int ProcessBasicInformation = 0;
    private const int TCP_TABLE_OWNER_PID_LISTENER = 3;
    private const uint AF_INET = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_BASIC_INFORMATION
    {
        public IntPtr ExitStatus;
        public IntPtr PebBaseAddress;
        public IntPtr AffinityMask;
        public IntPtr BasePriority;
        public IntPtr UniqueProcessId;
        public IntPtr InheritedFromUniqueProcessId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_POWER_THROTTLING_STATE
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_TCPROW_OWNER_PID
    {
        public uint dwState;
        public uint dwLocalAddr;
        public uint dwLocalPort;
        public uint dwRemoteAddr;
        public uint dwRemotePort;
        public uint dwOwningPid;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(
        IntPtr processHandle, int informationClass, ref PROCESS_BASIC_INFORMATION info,
        int infoLength, out int returnLength);

    [DllImport("ntdll.dll")]
    private static extern int NtSuspendProcess(IntPtr processHandle);

    [DllImport("ntdll.dll")]
    private static extern int NtResumeProcess(IntPtr processHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool EmptyWorkingSet(IntPtr processHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessIoCounters(IntPtr processHandle, out IO_COUNTERS counters);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(
        IntPtr processHandle, int infoClass, ref PROCESS_POWER_THROTTLING_STATE state, uint size);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(
        IntPtr table, ref uint size, bool sort, uint addressFamily, int tableClass, uint reserved);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    public static bool IsWindowMinimized(IntPtr hWnd) => hWnd != IntPtr.Zero && IsIconic(hWnd);

    public delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint idEventThread, uint dwmsEventTime);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    public static IntPtr SetForegroundHook(WinEventDelegate callback) =>
        SetWinEventHook(0x0003, 0x0003, IntPtr.Zero, callback, 0, 0, 0);

    public static void RemoveHook(IntPtr hook)
    {
        if (hook != IntPtr.Zero) UnhookWinEvent(hook);
    }

    public static int GetParentPid(uint pid)
    {
        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return 0;
        try
        {
            var info = new PROCESS_BASIC_INFORMATION();
            int status = NtQueryInformationProcess(h, ProcessBasicInformation, ref info,
                Marshal.SizeOf<PROCESS_BASIC_INFORMATION>(), out _);
            return status == 0 ? info.InheritedFromUniqueProcessId.ToInt32() : 0;
        }
        finally { CloseHandle(h); }
    }

    public static ulong GetIoBytes(uint pid)
    {
        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return 0;
        try
        {
            return GetProcessIoCounters(h, out var c)
                ? c.ReadTransferCount + c.WriteTransferCount + c.OtherTransferCount
                : 0;
        }
        finally { CloseHandle(h); }
    }

    public static bool TrimWorkingSet(uint pid)
    {
        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_SET_QUOTA, false, pid);
        if (h == IntPtr.Zero) return false;
        try { return EmptyWorkingSet(h); }
        finally { CloseHandle(h); }
    }

    public static bool Suspend(uint pid)
    {
        IntPtr h = OpenProcess(PROCESS_SUSPEND_RESUME | PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return false;
        try { return NtSuspendProcess(h) == 0; }
        finally { CloseHandle(h); }
    }

    public static bool Resume(uint pid) => ResumeDetailed(pid) == ResumeOutcome.Resumed;

    /// <summary>Resume dengan hasil terperinci: dibedakan antara proses sudah
    /// mati (NotFound — aman dibuang dari daftar beku) dan gagal sungguhan
    /// seperti akses ditolak (Failed — catatan harus dipertahankan).</summary>
    public static ResumeOutcome ResumeDetailed(uint pid)
    {
        IntPtr h = OpenProcess(PROCESS_SUSPEND_RESUME | PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero)
        {
            // ERROR_INVALID_PARAMETER (87) = pid tidak ada / sudah exit.
            return Marshal.GetLastWin32Error() == 87 ? ResumeOutcome.NotFound : ResumeOutcome.Failed;
        }
        try
        {
            int status = NtResumeProcess(h);
            if (status == 0) return ResumeOutcome.Resumed;
            // STATUS_INVALID_HANDLE (0xC0000008) / STATUS_PROCESS_IS_TERMINATING (0xC000010A): proses hilang di tengah jalan.
            return (uint)status is 0xC0000008 or 0xC000010A ? ResumeOutcome.NotFound : ResumeOutcome.Failed;
        }
        finally { CloseHandle(h); }
    }

    public static bool SetEcoThrottling(uint pid, bool on)
    {
        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_SET_QUOTA, false, pid);
        if (h == IntPtr.Zero) return false;
        try
        {
            var state = new PROCESS_POWER_THROTTLING_STATE
            {
                Version = 1,
                ControlMask = 1,
                StateMask = on ? 1u : 0u
            };
            return SetProcessInformation(h, 4, ref state,
                (uint)Marshal.SizeOf<PROCESS_POWER_THROTTLING_STATE>());
        }
        finally { CloseHandle(h); }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref bool pvParam, uint fWinIni);

    /// <summary>SPI_GETCLIENTAREAANIMATION (0x1042): apakah animasi area klien aktif.
    /// Dipakai HeroPanel untuk menghormati preferensi reduced-motion sistem.</summary>
    public static bool ClientAreaAnimationEnabled()
    {
        bool enabled = true;
        try { SystemParametersInfo(0x1042, 0, ref enabled, 0); }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[NativeMethods] SystemParametersInfo gagal, asumsikan animasi aktif: {ex.Message}");
        }
        return enabled;
    }

    public static uint GetForegroundPid()
    {
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return 0;
        GetWindowThreadProcessId(hwnd, out uint pid);
        return pid;
    }

    public static HashSet<int> GetListenerPids()
    {
        var result = new HashSet<int>();
        try { CollectTcpListeners(result); }
        catch (Exception ex)
        {
            // Daftar listener dipakai sebagai pengaman (jangan bekukan dev server).
            // Bila gagal, kembalikan kosong + catat supaya kegagalan terlihat di debug output.
            System.Diagnostics.Debug.WriteLine($"[NativeMethods] GetListenerPids gagal: {ex.Message}");
        }
        return result;
    }

    private static void CollectTcpListeners(HashSet<int> result)
    {
        uint size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_LISTENER, 0);
        if (size == 0) return;
        IntPtr buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetExtendedTcpTable(buf, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_LISTENER, 0) != 0) return;
            uint count = (uint)Marshal.ReadInt32(buf);
            int stride = Marshal.SizeOf<MIB_TCPROW_OWNER_PID>();
            for (int i = 0; i < count; i++)
            {
                var row = Marshal.PtrToStructure<MIB_TCPROW_OWNER_PID>(buf + 4 + i * stride);
                result.Add((int)row.dwOwningPid);
            }
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    public struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
        public MEMORYSTATUSEX() { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>(); }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX buffer);

    public static (uint LoadPercent, ulong TotalBytes, ulong AvailableBytes) GetMemoryStatus()
    {
        var s = new MEMORYSTATUSEX();
        return GlobalMemoryStatusEx(ref s) ? (s.dwMemoryLoad, s.ullTotalPhys, s.ullAvailPhys) : (0, 0, 0);
    }
}
