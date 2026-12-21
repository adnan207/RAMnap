using System.Diagnostics;
using System.Text.Json;
using Ramnap.Native;

namespace Ramnap.Core;

/// <summary>
/// Satu proses yang dibekukan RAMnap. Dicatat ke disk SEBELUM proses dibekukan
/// (NtSuspendProcess) supaya tidak ada proses beku yang "yatim" bila RAMnap
/// crash di tengah jalan. Pid + nama + waktu mulai proses dipakai untuk
/// memastikan pid tidak dipakai ulang oleh proses lain saat recovery.
/// </summary>
internal sealed class SuspendedProcessRecord
{
    public int Pid { get; set; }
    public string GroupKey { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string ProcessName { get; set; } = "";
    public long StartTimeUtcTicks { get; set; }
    public long SuspendedAtUtcTicks { get; set; }
}

internal sealed class RecoveryResult
{
    public int Resumed { get; set; }
    public int Dropped { get; set; }
    public int Failed { get; set; }
    public List<string> Messages { get; } = [];
}

/// <summary>
/// Daftar proses yang sedang dibekukan, persisten di suspended.json.
/// Setiap perubahan langsung ditulis atomik (tmp + replace):
/// track SEBELUM suspend, untrack SESUDAH resume berhasil.
/// </summary>
internal sealed class SuspendedProcessStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly object _gate = new();
    private readonly Dictionary<int, SuspendedProcessRecord> _records = [];

    public string FilePath { get; }

    public SuspendedProcessStore(string filePath)
    {
        FilePath = filePath;
        LoadFromDisk(logFailure: false);
    }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RAMnap", "suspended.json");

    public static SuspendedProcessStore CreateDefault() => new(DefaultPath);

    public Action<string>? Log;

    /// <summary>True bila file ada tapi gagal diuraikan saat load terakhir.</summary>
    public bool LoadFailed { get; private set; }

    public IReadOnlyCollection<SuspendedProcessRecord> Records
    {
        get { lock (_gate) return _records.Values.ToList(); }
    }

    /// <summary>Catat + tulis ke disk. Mengembalikan false bila gagal simpan —
    /// pemanggil WAJIB tidak membekukan proses dalam kasus itu.</summary>
    public bool TryTrackBeforeSuspend(SuspendedProcessRecord record)
    {
        lock (_gate)
        {
            _records[record.Pid] = record;
            if (SaveLocked()) return true;
            _records.Remove(record.Pid);
            return false;
        }
    }

    public void Untrack(int pid)
    {
        lock (_gate)
        {
            if (!_records.Remove(pid)) return;
            if (!SaveLocked())
                Log?.Invoke($"Gagal menulis ulang {Path.GetFileName(FilePath)} setelah pid {pid} dibangunkan; daftar di disk mungkin masih memuatnya (resume ulang saat startup berikutnya tidak berbahaya).");
        }
    }

    private bool SaveLocked()
    {
        // Tulis ke file tmp sesama folder lalu replace, supaya file utama
        // tidak pernah setengah tertulis saat crash/power-loss.
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_records.Values.ToList(), JsonOptions));
            File.Move(tmp, FilePath, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            Log?.Invoke($"Error menulis daftar proses beku {FilePath}: {ex.Message}");
            return false;
        }
    }

    private void LoadFromDisk(bool logFailure)
    {
        lock (_gate) LoadLocked(logFailure);
    }

    private void LoadLocked(bool logFailure)
    {
        _records.Clear();
        LoadFailed = false;
        try
        {
            if (!File.Exists(FilePath)) return;
            var list = JsonSerializer.Deserialize<List<SuspendedProcessRecord>>(File.ReadAllText(FilePath));
            if (list == null) { LoadFailed = true; return; }
            foreach (var r in list)
                if (r.Pid > 0) _records[r.Pid] = r;
        }
        catch (Exception ex)
        {
            // File korup: daftar dianggap kosong. Recovery tidak menebak-nebak
            // pid dari file rusak; RecoverOrphans mengkarantina file-nya.
            LoadFailed = true;
            if (logFailure) Log?.Invoke($"Error membaca {FilePath}: {ex.Message}");
            Debug.WriteLine($"[SuspendedProcessStore] load gagal: {ex}");
        }
    }

    private bool SaveAllLocked(IEnumerable<SuspendedProcessRecord> records)
    {
        _records.Clear();
        foreach (var r in records) _records[r.Pid] = r;
        return SaveLocked();
    }

    /// <summary>
    /// Recovery saat startup (termasuk setelah crash): bangunkan semua proses
    /// yang tercatat. Record yang prosesnya sudah mati / pid dipakai ulang
    /// dibuang tanpa resume. Record yang gagal dibangunkan (mis. akses ditolak)
    /// dipertahankan di file agar dicoba lagi pada startup berikutnya.
    /// File hasil selalu ditulis bersih sebelum return.
    /// </summary>
    public static RecoveryResult RecoverOrphans(string filePath, Action<string>? log = null)
    {
        var result = new RecoveryResult();
        void Say(string m) { result.Messages.Add(m); log?.Invoke(m); }

        var store = new SuspendedProcessStore(filePath) { Log = log };
        if (store.LoadFailed)
        {
            // Karantina file korup agar bisa diperiksa manual, jangan dihapus diam-diam.
            try
            {
                string quarantine = filePath + ".corrupt";
                if (File.Exists(filePath)) File.Move(filePath, quarantine, overwrite: true);
                Say($"Recovery: {Path.GetFileName(filePath)} korup dan dipindahkan ke {Path.GetFileName(quarantine)}; tidak ada proses yang dibangunkan dari file rusak.");
            }
            catch (Exception ex)
            {
                Say($"Recovery: {Path.GetFileName(filePath)} korup tapi gagal dikarantina: {ex.Message}");
            }
            return result;
        }
        var records = store.Records;
        if (records.Count == 0)
        {
            // Bersihkan file kosong / korup agar tidak menumpuk.
            try { if (File.Exists(filePath)) File.Delete(filePath); }
            catch (Exception ex) { Debug.WriteLine($"[SuspendedProcessStore] hapus file kosong gagal: {ex.Message}"); }
            return result;
        }

        var remaining = new List<SuspendedProcessRecord>();
        foreach (var r in records)
        {
            var outcome = VerifyIdentity(r, out string reason);
            if (outcome == IdentityOutcome.Gone)
            {
                result.Dropped++;
                Say($"Recovery: pid {r.Pid} ({r.DisplayName}) sudah tidak ada, catatan dibuang.");
                continue;
            }
            if (outcome == IdentityOutcome.Reused)
            {
                result.Dropped++;
                Say($"Recovery: pid {r.Pid} sekarang proses lain ({reason}), catatan dibuang tanpa resume.");
                continue;
            }

            switch (NativeMethods.ResumeDetailed((uint)r.Pid))
            {
                case ResumeOutcome.Resumed:
                    result.Resumed++;
                    Say($"Recovery: {r.DisplayName} (pid {r.Pid}) dibangunkan.");
                    break;
                case ResumeOutcome.NotFound:
                    result.Dropped++;
                    Say($"Recovery: pid {r.Pid} ({r.DisplayName}) menghilang saat dibangunkan, catatan dibuang.");
                    break;
                default:
                    result.Failed++;
                    remaining.Add(r);
                    Say($"Recovery: GAGAL membangunkan {r.DisplayName} (pid {r.Pid}); catatan dipertahankan untuk startup berikutnya.");
                    break;
            }
        }

        lock (store._gate)
        {
            if (remaining.Count == 0)
            {
                try { if (File.Exists(filePath)) File.Delete(filePath); }
                catch (Exception ex) { Debug.WriteLine($"[SuspendedProcessStore] hapus suspended.json gagal: {ex.Message}"); }
            }
            else if (!store.SaveAllLocked(remaining))
            {
                Say("Recovery: GAGAL menulis ulang suspended.json untuk proses yang masih beku.");
            }
        }
        return result;
    }

    private enum IdentityOutcome { Match, Gone, Reused }

    private static IdentityOutcome VerifyIdentity(SuspendedProcessRecord r, out string reason)
    {
        reason = "";
        Process? p;
        try { p = Process.GetProcessById(r.Pid); }
        catch (ArgumentException) { return IdentityOutcome.Gone; }
        catch (Exception ex)
        {
            // Tidak bisa memastikan (akses terbatas); andalkan pemeriksaan nama di bawah bila bisa.
            Debug.WriteLine($"[SuspendedProcessStore] GetProcessById({r.Pid}) gagal: {ex.Message}");
            return IdentityOutcome.Match;
        }
        using (p)
        {
            string liveName = "";
            try { liveName = p.ProcessName.ToLowerInvariant().Replace(" ", ""); }
            catch (Exception ex) { Debug.WriteLine($"[SuspendedProcessStore] ProcessName pid {r.Pid} gagal: {ex.Message}"); }

            if (!string.IsNullOrEmpty(r.ProcessName) && !string.IsNullOrEmpty(liveName)
                && !liveName.Equals(r.ProcessName, StringComparison.Ordinal))
            {
                reason = $"nama live '{liveName}' != tercatat '{r.ProcessName}'";
                return IdentityOutcome.Reused;
            }

            if (r.StartTimeUtcTicks != 0)
            {
                try
                {
                    long liveStart = p.StartTime.ToUniversalTime().Ticks;
                    if (liveStart != r.StartTimeUtcTicks)
                    {
                        reason = "waktu mulai proses berbeda";
                        return IdentityOutcome.Reused;
                    }
                }
                catch (Exception ex)
                {
                    // StartTime kadang tidak terbaca untuk proses user lain;
                    // pemeriksaan nama di atas tetap dipakai sebagai fallback.
                    Debug.WriteLine($"[SuspendedProcessStore] StartTime pid {r.Pid} tidak terbaca, fallback ke nama saja: {ex.Message}");
                }
            }
            return IdentityOutcome.Match;
        }
    }

    internal static long CaptureStartTimeUtcTicks(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return p.StartTime.ToUniversalTime().Ticks;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[SuspendedProcessStore] CaptureStartTime pid {pid} gagal: {ex.Message}");
            return 0;
        }
    }
}
