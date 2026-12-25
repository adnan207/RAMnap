using System.Runtime.InteropServices;

namespace Ramnap.Native;

internal sealed record RamModuleSpec(
    string MemoryType,
    int StickCount,
    double InstalledGb,
    int SpeedMt,
    bool Detected)
{
    public string FormatDeckLabel(int slotCount, double totalGb, bool isEnglish)
    {
        double slotGb = slotCount > 0 ? totalGb / slotCount : 0.5;
        string slotWord = isEnglish ? "slots" : "slot";
        string slotPart = $"{slotCount} {slotWord} × {slotGb.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} GB";

        if (!Detected || string.IsNullOrWhiteSpace(MemoryType))
            return $"Memory Module Map · {slotPart}";

        var parts = new List<string> { MemoryType };
        if (StickCount > 0 && InstalledGb > 0)
        {
            double perStick = InstalledGb / StickCount;
            string perStickStr = perStick == Math.Floor(perStick)
                ? perStick.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                : perStick.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            parts.Add($"{StickCount}×{perStickStr} GB");
        }
        else if (InstalledGb > 0)
        {
            parts.Add($"{InstalledGb.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)} GB");
        }

        if (SpeedMt > 0)
            parts.Add($"{SpeedMt} MT/s");

        parts.Add(slotPart);
        return string.Join(" · ", parts);
    }
}

/// <summary>Membaca spesifikasi modul RAM fisik langsung dari tabel SMBIOS Type 17
/// melalui GetSystemFirmwareTable (tanpa WMI / NuGet tambahan).</summary>
internal static class MemoryHardwareInfo
{
    private const uint RsmbSignature = 0x52534D42; // 'RSMB'
    private static readonly Lazy<RamModuleSpec> Cached = new(ReadSmbios);

    public static RamModuleSpec Current => Cached.Value;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetSystemFirmwareTable(uint firmwareTableProviderSignature, uint firmwareTableId, byte[]? pFirmwareTableBuffer, uint bufferSize);

    private static RamModuleSpec ReadSmbios()
    {
        try
        {
            uint size = GetSystemFirmwareTable(RsmbSignature, 0, null, 0);
            if (size <= 8 || size > 1024 * 1024)
                return Unknown();

            var buffer = new byte[size];
            uint written = GetSystemFirmwareTable(RsmbSignature, 0, buffer, size);
            if (written <= 8)
                return Unknown();

            // RawSMBIOSData header: Used20CallingMethod(1), Major(1), Minor(1), DmiRev(1), Length(4)
            int tableLen = BitConverter.ToInt32(buffer, 4);
            int pos = 8;
            int end = Math.Min(buffer.Length, 8 + Math.Max(0, tableLen));

            int stickCount = 0;
            double totalMb = 0;
            int bestSpeed = 0;
            string bestType = "";

            while (pos + 4 <= end)
            {
                byte type = buffer[pos];
                byte len = buffer[pos + 1];
                if (len < 4 || pos + len > end)
                    break;

                if (type == 17 && len >= 0x15) // Memory Device
                {
                    ushort sizeField = BitConverter.ToUInt16(buffer, pos + 0x0C);
                    double stickMb = 0;
                    if (sizeField != 0 && sizeField != 0xFFFF)
                    {
                        if (sizeField == 0x7FFF && len >= 0x20)
                        {
                            uint extSizeMb = BitConverter.ToUInt32(buffer, pos + 0x1C) & 0x7FFFFFFF;
                            stickMb = extSizeMb;
                        }
                        else if ((sizeField & 0x8000) != 0)
                        {
                            stickMb = (sizeField & 0x7FFF) / 1024.0;
                        }
                        else
                        {
                            stickMb = sizeField;
                        }
                    }

                    if (stickMb > 0)
                    {
                        stickCount++;
                        totalMb += stickMb;

                        if (len >= 0x13 && string.IsNullOrEmpty(bestType))
                        {
                            byte memType = buffer[pos + 0x12];
                            bestType = MapMemoryType(memType);
                        }

                        int speed = 0;
                        if (len >= 0x22)
                        {
                            ushort cfgSpeed = BitConverter.ToUInt16(buffer, pos + 0x20);
                            if (cfgSpeed != 0 && cfgSpeed != 0xFFFF) speed = cfgSpeed;
                        }
                        if (speed == 0 && len >= 0x17)
                        {
                            ushort nomSpeed = BitConverter.ToUInt16(buffer, pos + 0x15);
                            if (nomSpeed != 0 && nomSpeed != 0xFFFF) speed = nomSpeed;
                        }
                        if (speed > bestSpeed) bestSpeed = speed;
                    }
                }

                // Lewati area string (berakhir dengan dua byte null berturut-turut)
                int strPos = pos + len;
                while (strPos + 1 < end && !(buffer[strPos] == 0 && buffer[strPos + 1] == 0))
                    strPos++;
                pos = strPos + 2;
            }

            if (stickCount == 0 && string.IsNullOrEmpty(bestType))
                return Unknown();

            return new RamModuleSpec(
                string.IsNullOrEmpty(bestType) ? "RAM" : bestType,
                stickCount,
                totalMb / 1024.0,
                bestSpeed,
                true);
        }
        catch
        {
            return Unknown();
        }
    }

    private static string MapMemoryType(byte code) => code switch
    {
        0x12 => "DDR",
        0x13 => "DDR2",
        0x14 => "DDR2 FB-DIMM",
        0x18 => "DDR3",
        0x1A => "DDR4",
        0x1B => "LPDDR",
        0x1C => "LPDDR2",
        0x1D => "LPDDR3",
        0x1E => "LPDDR4",
        0x22 => "DDR5",
        0x23 => "LPDDR5",
        0x24 => "LPDDR5X",
        _ => "",
    };

    private static RamModuleSpec Unknown() => new("", 0, 0, 0, false);
}
