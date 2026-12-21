using Ramnap.Core;

// Uji logika murni pembaruan: parsing versi, perbandingan, kebijakan tawaran
// (X / Nanti / mandatory), interval cek otomatis, dan verifikasi SHA256.
// Tidak menyentuh jaringan atau proses.

int failed = 0;
void Check(string name, bool condition)
{
    Console.WriteLine($"{(condition ? "PASS" : "FAIL")} {name}");
    if (!condition) failed++;
}

// --- Parsing versi ---
Check("parse 1.0.0", UpdateService.TryParseVersion("1.0.0", out var v100) && v100 == new Version(1, 0, 0, 0));
Check("parse v1.2.3", UpdateService.TryParseVersion("v1.2.3", out var v123) && v123 == new Version(1, 2, 3, 0));
Check("parse 1.2", UpdateService.TryParseVersion("1.2", out var v12) && v12 == new Version(1, 2, 0, 0));
Check("parse prerelease 1.2.3-beta+abc", UpdateService.TryParseVersion("1.2.3-beta+abc", out var vPre) && vPre == new Version(1, 2, 3, 0));
Check("parse kosong ditolak", !UpdateService.TryParseVersion("", out _));
Check("parse sampah ditolak", !UpdateService.TryParseVersion("abc", out _));
Check("parse negatif ditolak", !UpdateService.TryParseVersion("1.-2.0", out _));
Check("normalize v1.2.3 -> 1.2.3", UpdateService.NormalizeVersion("v1.2.3") == "1.2.3");
Check("format 1.2.3.0 -> 1.2.3", UpdateService.Format(new Version(1, 2, 3, 0)) == "1.2.3");

// --- Perbandingan ---
Check("1.1.0 lebih baru dari 1.0.0", UpdateService.IsNewer("1.1.0", new Version(1, 0, 0, 0)));
Check("1.0.0 sama bukan lebih baru", !UpdateService.IsNewer("1.0.0", new Version(1, 0, 0, 0)));
Check("1.0.0 lebih lama bukan lebih baru", !UpdateService.IsNewer("1.0.0", new Version(1, 1, 0, 0)));
Check("v1.0.10 > 1.0.9", UpdateService.IsNewer("v1.0.10", new Version(1, 0, 9, 0)));
Check("remote tidak valid -> false", !UpdateService.IsNewer("bukan-versi", new Version(1, 0, 0, 0)));

// --- Kebijakan cek otomatis ---
var fresh = new AppSettings();
Check("cek otomatis aktif saat pertama", UpdateService.ShouldCheckNow(fresh, 1_000_000));
fresh.LastUpdateCheckUnix = 1_000_000;
Check("cek ulang dalam 24 jam dilewati", !UpdateService.ShouldCheckNow(fresh, 1_000_000 + 3600));
Check("cek ulang setelah 24 jam jalan", UpdateService.ShouldCheckNow(fresh, 1_000_000 + 86400));
fresh.AutoCheckUpdates = false;
Check("cek otomatis dimatikan -> tidak jalan", !UpdateService.ShouldCheckNow(fresh, 1_000_000 + 86400 * 2));

// --- Kebijakan tawaran ---
var info = new UpdateInfo { Version = "1.1.0" };
var s = new AppSettings();
Check("versi baru ditawarkan", UpdateService.ShouldPrompt(info, s, 500));
s.DismissedVersion = "1.1.0";
Check("X menekan versi yang sama", !UpdateService.ShouldPrompt(info, s, 500));
Check("versi lebih baru dari yang di-X tetap ditawarkan",
    UpdateService.ShouldPrompt(new UpdateInfo { Version = "1.2.0" }, s, 500));
s.DismissedVersion = "1.2.0";
Check("versi lebih lama dari yang di-X tidak ditawarkan",
    !UpdateService.ShouldPrompt(info, s, 500));
s.DismissedVersion = null;
s.UpdateSnoozeUntilUnix = 1000;
Check("Nanti: dalam jendela tunda tidak ditawarkan", !UpdateService.ShouldPrompt(info, s, 500));
Check("Nanti: lewat jendela tunda ditawarkan lagi", UpdateService.ShouldPrompt(info, s, 1001));
s.UpdateSnoozeUntilUnix = 9_999_999;
s.DismissedVersion = "1.1.0";
var mandatory = new UpdateInfo { Version = "1.1.0", Mandatory = true };
Check("mandatory mengabaikan X dan Nanti", UpdateService.ShouldPrompt(mandatory, s, 500));

// --- SHA256 ---
string tmp = Path.Combine(Path.GetTempPath(), $"ramnap-update-hash-{Environment.ProcessId}.bin");
try
{
    byte[] payload = "RAMnap installer test payload"u8.ToArray();
    File.WriteAllBytes(tmp, payload);
    string good = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload));
    Check("sha256 cocok (case-insensitive)", UpdateService.VerifySha256(tmp, good));
    Check("sha256 cocok dengan strip spasi", UpdateService.VerifySha256(tmp, string.Join(" ", System.Text.RegularExpressions.Regex.Matches(good, "..").Select(m => m.Value))));
    Check("sha256 beda ditolak", !UpdateService.VerifySha256(tmp, new string('0', 64)));
    Check("sha256 kosong ditolak", !UpdateService.VerifySha256(tmp, ""));
    Check("sha256 file tidak ada ditolak", !UpdateService.VerifySha256(tmp + ".nope", good));
}
finally
{
    try { File.Delete(tmp); } catch (Exception ex) { Console.WriteLine($"Hapus file test gagal: {ex.Message}"); }
}

Console.WriteLine(failed == 0 ? "VERDICT: OK" : $"VERDICT: FAIL ({failed} gagal)");
return failed == 0 ? 0 : 1;
