using System.Diagnostics;
using System.Text.Json;

namespace Ramnap.Core;

/// <summary>Persistensi settings.json. Kegagalan tidak lagi ditelan diam-diam:
/// Load mengembalikan pesan error untuk ditampilkan ke log dashboard, Save
/// mengembalikan pesan error untuk situasi yang sama.</summary>
internal static class AppSettingsStore
{
    public static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RAMnap", "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static (AppSettings Settings, string? LoadError) Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath));
                if (s != null) return (s, null);
                return (new AppSettings(), $"settings.json kosong/tidak valid, memakai pengaturan default.");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[AppSettingsStore] load gagal: {ex}");
            return (new AppSettings(), $"Gagal membaca pengaturan ({ex.Message}), memakai default.");
        }
        return (new AppSettings(), null);
    }

    /// <returns>Pesan error, atau null bila berhasil.</returns>
    public static string? Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, JsonOptions));
            return null;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[AppSettingsStore] save gagal: {ex}");
            return $"Gagal menyimpan pengaturan: {ex.Message}";
        }
    }
}
