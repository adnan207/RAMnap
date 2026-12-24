using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Ramnap.UI;

internal enum W
{
    Regular = 0,
    Medium = 1,
    SemiBold = 2,
    Bold = 3,
    ExtraBold = 4,
}

/// <summary>Token warna dua tema (Senja Malam gelap default, Siang Kertas terang)
/// dan empat aksen — disalin persis dari prototype HTML. Nilai dibaca ulang
/// setiap paint, jadi ganti tema cukup memanggil Apply lalu Invalidate.</summary>
internal static class Theme
{
    public static bool Light;
    public static string AccentName = "amber";

    public static Color Canvas, Surface, Elevated, Hover, Border, Divider, Ink, Ink2, Ink3, Desk;
    public static Color Accent, AccentSoft, AccentBorder;
    public static Color StActive, StSleep, StIdle, StOpen, StDanger;
    public static Color DdrKernel, DdrFree, DdrFreeBorder;

    public static Color StActiveSoft => WithAlpha(StActive, Light ? 26 : 31);
    public static Color StSleepSoft => WithAlpha(StSleep, Light ? 26 : 31);
    public static Color StIdleSoft => WithAlpha(StIdle, Light ? 26 : 31);
    public static Color StOpenSoft => WithAlpha(StOpen, Light ? 26 : 31);
    public static Color StDangerSoft => WithAlpha(StDanger, Light ? 26 : 31);

    // Nama lama yang masih dipakai UpdateDialog/kontrol lain.
    public static Color Bg => Canvas;
    public static Color PanelColor => Surface;
    public static Color Muted => Ink2;
    public static Color StAktif => StActive;

    public static string ThemeName => Light ? "light" : "dark";

    public static void Apply(string theme, string accent)
    {
        Light = theme == "light";
        AccentName = accent switch { "teal" or "cobalt" or "terracotta" => accent, _ => "amber" };

        if (!Light)
        {
            Canvas = C("#121214"); Surface = C("#19191D"); Elevated = C("#202025"); Hover = C("#27272D");
            Border = C("#2A2A31"); Divider = C("#222228"); Ink = C("#ECECEF"); Ink2 = C("#9B9BA6"); Ink3 = C("#6C6C77"); Desk = C("#0B0B0D");
            StActive = C("#3FA89A"); StSleep = C("#5B8DEF"); StIdle = C("#E6A94C"); StOpen = C("#9B9BA6"); StDanger = C("#DC7A5E");
            DdrKernel = C("#4D4D58"); DdrFree = C("#1D1D22"); DdrFreeBorder = C("#28282F");
        }
        else
        {
            Canvas = C("#F1F3F4"); Surface = C("#FFFFFF"); Elevated = C("#F8F9FA"); Hover = C("#ECEFF2");
            Border = C("#DEE1E6"); Divider = C("#EAECEF"); Ink = C("#1F2328"); Ink2 = C("#5F6368"); Ink3 = C("#80868B"); Desk = C("#E2E5E9");
            StActive = C("#217A6E"); StSleep = C("#2F63C9"); StIdle = C("#C27810"); StOpen = C("#5F6368"); StDanger = C("#B54F35");
            DdrKernel = C("#9AA0A6"); DdrFree = C("#F1F3F4"); DdrFreeBorder = C("#DEE1E6");
        }

        (Accent, AccentSoft, AccentBorder) = (AccentName, Light) switch
        {
            ("amber", false) => (C("#E6A94C"), A(230, 169, 76, 31), A(230, 169, 76, 82)),
            ("amber", true) => (C("#C27810"), A(194, 120, 16, 26), A(194, 120, 16, 77)),
            ("teal", false) => (C("#3FA89A"), A(63, 168, 154, 31), A(63, 168, 154, 82)),
            ("teal", true) => (C("#217A6E"), A(33, 122, 110, 26), A(33, 122, 110, 77)),
            ("cobalt", false) => (C("#5B8DEF"), A(91, 141, 239, 31), A(91, 141, 239, 82)),
            ("cobalt", true) => (C("#2F63C9"), A(47, 99, 201, 26), A(47, 99, 201, 77)),
            ("terracotta", false) => (C("#DC7A5E"), A(220, 122, 94, 31), A(220, 122, 94, 82)),
            (_, true) => (C("#B54F35"), A(181, 79, 53, 26), A(181, 79, 53, 77)),
            _ => (C("#DC7A5E"), A(220, 122, 94, 31), A(220, 122, 94, 82)),
        };
    }

    private static Color C(string hex) => ColorTranslator.FromHtml(hex);
    private static Color A(int r, int g, int b, int a) => Color.FromArgb(a, r, g, b);

    public static Color WithAlpha(Color c, int a) => Color.FromArgb(Math.Clamp(a, 0, 255), c.R, c.G, c.B);

    // Angka UI selalu invariant (titik desimal, koma ribuan) seperti prototype,
    // tidak ikut locale Windows.
    public static string F1(double v) => v.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
    public static string F0(double v) => v.ToString("F0", System.Globalization.CultureInfo.InvariantCulture);
    public static string N0(int v) => v.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Warna slot DDR per grup: peringkat RAM dipakai di MemDeckPanel.</summary>
    public static Color[] DdrPalette(bool light) => light
        ? new[] { C("#C27810"), C("#B54F35"), C("#217A6E"), C("#2F63C9") }
        : new[] { C("#E6A94C"), C("#DC7A5E"), C("#3FA89A"), C("#5B8DEF") };

    // ---------- Font tertanam (Plus Jakarta Sans + JetBrains Mono) ----------
    // GDI+ hanya memetakan Regular/Bold dalam satu family, jadi tiap bobot
    // dimuat sebagai PrivateFontCollection terpisah lalu dipilih per bobot.

    private static readonly string[] UiFiles =
    {
        "Ramnap.fonts.PlusJakartaSans-Regular.ttf",
        "Ramnap.fonts.PlusJakartaSans-Medium.ttf",
        "Ramnap.fonts.PlusJakartaSans-SemiBold.ttf",
        "Ramnap.fonts.PlusJakartaSans-Bold.ttf",
        "Ramnap.fonts.PlusJakartaSans-ExtraBold.ttf",
    };

    private static readonly string[] MonoFiles =
    {
        "Ramnap.fonts.JetBrainsMono-Regular.ttf",
        "Ramnap.fonts.JetBrainsMono-Medium.ttf",
        "Ramnap.fonts.JetBrainsMono-SemiBold.ttf",
        "Ramnap.fonts.JetBrainsMono-Bold.ttf",
        "Ramnap.fonts.JetBrainsMono-Bold.ttf",
    };

    private static readonly FontFamily?[] UiFamilies = new FontFamily?[5];
    private static readonly FontFamily?[] MonoFamilies = new FontFamily?[5];
    private static readonly List<PrivateFontCollection> KeepAlive = [];
    private static readonly List<GCHandle> PinnedFonts = [];
    private static bool _fontsLoaded;
    private static readonly Dictionary<(bool Mono, int Px4, int Weight), Font> FontCache = [];

    private static void EnsureFonts()
    {
        if (_fontsLoaded) return;
        _fontsLoaded = true;
        LoadSet(UiFiles, UiFamilies);
        LoadSet(MonoFiles, MonoFamilies);
    }

    private static void LoadSet(string[] resources, FontFamily?[] target)
    {
        var asm = Assembly.GetExecutingAssembly();
        for (int i = 0; i < target.Length && i < resources.Length; i++)
        {
            try
            {
                using var stream = asm.GetManifestResourceStream(resources[i]);
                if (stream == null) continue;
                var data = new byte[stream.Length];
                int read = 0;
                while (read < data.Length)
                {
                    int n = stream.Read(data, read, data.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
                if (read != data.Length) continue;
                var pfc = new PrivateFontCollection();
                var handle = GCHandle.Alloc(data, GCHandleType.Pinned);
                try
                {
                    pfc.AddMemoryFont(handle.AddrOfPinnedObject(), data.Length);
                    if (pfc.Families.Length > 0)
                    {
                        target[i] = pfc.Families[0];
                        KeepAlive.Add(pfc);
                        PinnedFonts.Add(handle);
                        continue;
                    }
                }
                catch { handle.Free(); }
                pfc.Dispose();
            }
            catch { }
        }
        // Bila satu bobot gagal dimuat, pakai keluarga lain yang berhasil.
        for (int i = 0; i < target.Length; i++)
        {
            if (target[i] != null) continue;
            for (int j = 0; j < target.Length; j++) if (target[j] != null) { target[i] = target[j]; break; }
        }
    }

    private static Font MakeFont(bool mono, float px, W weight)
    {
        EnsureFonts();
        int px4 = Math.Max(1, (int)Math.Round(px * 4));
        int wi = (int)weight;
        var key = (mono, px4, wi);
        if (FontCache.TryGetValue(key, out var cached)) return cached;

        float pt = px4 / 4f * 0.75f;
        Font font;
        var family = mono ? MonoFamilies[wi] : UiFamilies[wi];
        if (family != null)
        {
            try { font = new Font(family, pt, FontStyle.Regular, GraphicsUnit.Point); }
            catch { font = FallbackFont(mono, pt, weight); }
        }
        else
        {
            font = FallbackFont(mono, pt, weight);
        }
        FontCache[key] = font;
        return font;
    }

    private static Font FallbackFont(bool mono, float pt, W weight)
    {
        string name = mono ? Pick("JetBrains Mono", "Cascadia Mono", "Consolas") : Pick("Plus Jakarta Sans", "Segoe UI");
        var style = weight switch
        {
            W.Regular => FontStyle.Regular,
            W.Medium => FontStyle.Regular,
            W.SemiBold => FontStyle.Bold,
            W.Bold => FontStyle.Bold,
            _ => FontStyle.Bold,
        };
        try { return new Font(name, pt, style); }
        catch { return new Font(FontFamily.GenericSansSerif, pt, style); }
    }

    private static string Pick(params string[] names)
    {
        try
        {
            var installed = new HashSet<string>(FontFamily.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var n in names) if (installed.Contains(n)) return n;
        }
        catch { }
        return names[^1];
    }

    public static string UiFamily => UiFamilies[(int)W.Regular]?.Name ?? "Plus Jakarta Sans";
    public static string MonoFamily => MonoFamilies[(int)W.Regular]?.Name ?? "JetBrains Mono";

    /// <summary>Font UI dari ukuran CSS px (bukan point).</summary>
    public static Font UiPx(float px, W weight = W.Regular) => MakeFont(false, px, weight);
    /// <summary>Font mono dari ukuran CSS px (bukan point).</summary>
    public static Font MonoPx(float px, W weight = W.Regular) => MakeFont(true, px, weight);

    // Alias point lama agar UpdateDialog dan kontrol lain tetap kompilasi.
    public static Font Ui(float size, FontStyle style = FontStyle.Regular) =>
        UiPx(size * 4f / 3f, style == FontStyle.Bold ? W.Bold : W.Regular);
    public static Font Mono(float size, FontStyle style = FontStyle.Regular) =>
        MonoPx(size * 4f / 3f, style == FontStyle.Bold ? W.Bold : W.Regular);

    // Untuk WinForms: Font default form (13px = 9.75pt) supaya kontrol bawaan
    // mewarisi keluarga Plus Jakarta Sans.
    public static Font UiDefault => UiPx(13f);

    public static GraphicsPath RoundedRectPath(Rectangle rect, int radius)
    {
        return RoundedRectPath((RectangleF)rect, radius);
    }

    public static GraphicsPath RoundedRectPath(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        if (rect.Width <= 0f || rect.Height <= 0f) { path.AddRectangle(rect); return path; }
        float r = Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2f);
        if (r <= 0.1f) { path.AddRectangle(rect); return path; }
        float d = r * 2f;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void SetRounded(Control c, int radius)
    {
        if (c.Width <= radius * 2 || c.Height <= radius * 2) return;
        using var path = RoundedRectPath(new Rectangle(0, 0, c.Width, c.Height), radius);
        c.Region = new Region(path);
    }

    public static GraphicsPath TopRoundedPath(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        int d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        if (d <= 0) { path.AddRectangle(rect); return path; }
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddLine(rect.Right, rect.Bottom, rect.X, rect.Bottom);
        path.CloseFigure();
        return path;
    }
}
