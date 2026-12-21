using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ramnap.Core;

/// <summary>Isi latest.json yang diterbitkan bersama setiap rilis GitHub.
/// Satu-satunya sumber kebenaran tentang versi terbaru: aplikasi tidak memanggil
/// GitHub API (rate limit tanpa token), cukup URL aset "releases/latest/download"
/// yang selalu menunjuk rilis terbaru.</summary>
internal sealed class UpdateInfo
{
    [JsonPropertyName("version")] public string Version { get; set; } = "";
    [JsonPropertyName("setup_url")] public string SetupUrl { get; set; } = "";
    [JsonPropertyName("setup_sha256")] public string SetupSha256 { get; set; } = "";
    [JsonPropertyName("setup_size_mb")] public double SetupSizeMb { get; set; }
    [JsonPropertyName("mandatory")] public bool Mandatory { get; set; }
    [JsonPropertyName("published_at")] public DateTime? PublishedAt { get; set; }
    [JsonPropertyName("notes")] public List<string> Notes { get; set; } = [];
}

/// <summary>Pemeriksaan versi, unduhan installer, dan verifikasi SHA256.
/// Semua kegagalan jaringan dikembalikan sebagai pesan, bukan exception: update
/// yang gagal tidak boleh mengganggu kerja utama RAMnap.</summary>
internal static class UpdateService
{
    /// <summary>Aset latest.json di rilis terbaru. Stabil — tidak pernah berubah
    /// antar versi, jadi binary lama tetap bisa menemukan rilis baru.</summary>
    public const string FeedUrl = "https://github.com/adnan207/RAMnap/releases/latest/download/latest.json";

    /// <summary>Uji manual: arahkan RAMNAP_UPDATE_FEED ke URL latest.json lokal
    /// (mis. http://127.0.0.1:8765/latest.json) tanpa mengubah binary.</summary>
    private static string Feed =>
        Environment.GetEnvironmentVariable("RAMNAP_UPDATE_FEED") is { Length: > 0 } custom ? custom : FeedUrl;

    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);
    public static readonly TimeSpan SnoozeDuration = TimeSpan.FromDays(7);

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"RAMnap/{DisplayVersion}");
        return client;
    }

    /// <summary>Versi assembly yang sedang berjalan, sumber &lt;Version&gt; di csproj.</summary>
    public static Version CurrentVersion =>
        typeof(UpdateService).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);

    /// <summary>Versi untuk ditampilkan, tanpa revision: "1.2.3".</summary>
    public static string DisplayVersion => Format(CurrentVersion);

    public static string Format(Version version) =>
        $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";

    public static string UpdateFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RAMnap", "updates");

    /// <summary>Menerima "v1.2.3", "1.2", "1.2.3.0", dan membuang sufiks
    /// prerelease/build ("1.2.3-beta+abc") karena perbandingan hanya butuh angka.</summary>
    public static bool TryParseVersion(string? text, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(text)) return false;
        string s = text.Trim();
        if (s.StartsWith('v') || s.StartsWith('V')) s = s[1..];
        int cut = s.IndexOfAny(['-', '+']);
        if (cut >= 0) s = s[..cut];
        string[] parts = s.Split('.');
        if (parts.Length is 0 or > 4) return false;
        var numbers = new int[4];
        for (int i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i], out numbers[i]) || numbers[i] < 0) return false;
        version = new Version(numbers[0], numbers[1], numbers[2], numbers[3]);
        return true;
    }

    public static string NormalizeVersion(string? text) =>
        TryParseVersion(text, out var v) ? Format(v) : (text ?? "").Trim();

    public static bool IsNewer(string? remote, Version current) =>
        TryParseVersion(remote, out var v) && v > current;

    /// <summary>Cek otomatis hanya sekali per CheckInterval, dan hanya bila
    /// pengguna tidak mematikannya di tab Pengaturan.</summary>
    public static bool ShouldCheckNow(AppSettings settings, long nowUnix) =>
        settings.AutoCheckUpdates &&
        (settings.LastUpdateCheckUnix is not { } last || nowUnix - last >= (long)CheckInterval.TotalSeconds);

    /// <summary>Versi mandatory selalu ditawarkan; versi yang diabaikan (X) tidak
    /// muncul lagi sampai versi yang lebih baru rilis; "Nanti" menunda sementara.</summary>
    public static bool ShouldPrompt(UpdateInfo info, AppSettings settings, long nowUnix)
    {
        if (info.Mandatory) return true;
        if (TryParseVersion(settings.DismissedVersion, out var dismissed) &&
            TryParseVersion(info.Version, out var remote) && dismissed >= remote) return false;
        return settings.UpdateSnoozeUntilUnix is not { } snooze || nowUnix >= snooze;
    }

    public static async Task<(UpdateInfo? Info, string? Error)> FetchAsync(CancellationToken token)
    {
        try
        {
            using var response = await Http.GetAsync(Feed, HttpCompletionOption.ResponseHeadersRead, token);
            if (!response.IsSuccessStatusCode)
                return (null, $"Server pembaruan membalas {(int)response.StatusCode}.");
            string json = (await response.Content.ReadAsStringAsync(token)).TrimStart('\uFEFF');
            var info = JsonSerializer.Deserialize<UpdateInfo>(json);
            if (info == null || string.IsNullOrWhiteSpace(info.Version))
                return (null, "latest.json tidak berisi nomor versi.");
            if (string.IsNullOrWhiteSpace(info.SetupUrl))
                return (null, "latest.json tidak berisi alamat installer.");
            if (!TryParseVersion(info.Version, out _))
                return (null, $"Nomor versi di latest.json tidak dikenali: {info.Version}");
            return (info, null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return (null, null);
        }
        catch (Exception ex)
        {
            return (null, $"Tidak bisa memeriksa pembaruan: {ex.Message}");
        }
    }

    /// <summary>Unduh ke %LOCALAPPDATA%\RAMnap\updates lalu verifikasi SHA256
    /// terhadap latest.json. Installer tidak ditandatangani digital, jadi hash
    /// adalah satu-satunya jaminan berkas yang dijalankan memang dari rilis resmi.</summary>
    public static async Task<(string? Path, string? Error)> DownloadAsync(
        UpdateInfo info, IProgress<(long Received, long Total)>? progress, CancellationToken token)
    {
        string target = Path.Combine(UpdateFolder, $"RAMnap-Setup-{NormalizeVersion(info.Version)}.exe");
        string partial = target + ".part";
        try
        {
            if (string.IsNullOrWhiteSpace(info.SetupSha256))
                return (null, "latest.json tidak menyertakan SHA256 installer, unduhan dibatalkan.");

            Directory.CreateDirectory(UpdateFolder);
            if (File.Exists(target) && VerifySha256(target, info.SetupSha256))
                return (target, null);

            using (var response = await Http.GetAsync(info.SetupUrl, HttpCompletionOption.ResponseHeadersRead, token))
            {
                if (!response.IsSuccessStatusCode)
                    return (null, $"Unduhan gagal: server membalas {(int)response.StatusCode}.");

                long total = response.Content.Headers.ContentLength
                             ?? (long)(info.SetupSizeMb * 1024 * 1024);
                await using var source = await response.Content.ReadAsStreamAsync(token);
                await using var sink = new FileStream(partial, FileMode.Create, FileAccess.Write,
                    FileShare.None, 81920, useAsync: true);
                byte[] buffer = new byte[81920];
                long received = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, token)) > 0)
                {
                    await sink.WriteAsync(buffer.AsMemory(0, read), token);
                    received += read;
                    progress?.Report((received, total));
                }
            }

            if (!VerifySha256(partial, info.SetupSha256))
            {
                TryDelete(partial);
                return (null, "Berkas unduhan tidak cocok dengan SHA256 di latest.json. Berkas dibuang.");
            }

            File.Move(partial, target, overwrite: true);
            return (target, null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            TryDelete(partial);
            return (null, null);
        }
        catch (Exception ex)
        {
            TryDelete(partial);
            return (null, $"Unduhan gagal: {ex.Message}");
        }
    }

    public static bool VerifySha256(string path, string expected)
    {
        if (string.IsNullOrWhiteSpace(expected)) return false;
        try
        {
            using var stream = File.OpenRead(path);
            string actual = Convert.ToHexString(SHA256.HashData(stream));
            string wanted = expected.Trim().Replace(" ", "").Replace("-", "");
            return string.Equals(actual, wanted, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[UpdateService] verifikasi hash gagal: {ex.Message}");
            return false;
        }
    }

    /// <summary>Installer Inno menghentikan instance yang berjalan lewat --exit
    /// (jalur keluar graceful) dan membangunkan proses beku lewat --wake-all.</summary>
    public static (bool Started, string? Error) LaunchInstaller(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, $"Installer tidak bisa dijalankan: {ex.Message}");
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) { Debug.WriteLine($"[UpdateService] hapus {path} gagal: {ex.Message}"); }
    }
}
