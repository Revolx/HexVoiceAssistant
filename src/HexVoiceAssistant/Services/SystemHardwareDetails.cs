using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace HexVoiceAssistant;

/// <summary>One installed display driver from the Display class registry: adapter, version, raw date, parsed date, provider.</summary>
public sealed record GpuDriverSnapshot(string Name, string DriverVersion, string DriverDateText, DateTime? DriverDate, string ProviderName);

/// <summary>CPU microcode revision (little-endian "Update Revision" word) and optional "Update Status" value.</summary>
public sealed record CpuMicrocodeSnapshot(int Revision, int? UpdateStatus);

internal sealed record SystemHardwareCapture(IReadOnlyList<GpuDriverSnapshot> GpuDrivers, CpuMicrocodeSnapshot? CpuMicrocode);

/// <summary>Resolved per-adapter driver row: snapshot GPU + registry detail + vendor mapping. Pure (unit-testable).</summary>
internal sealed record ResolvedGpuDriver(string Name, string DriverVersion, string ProviderName, DateTime? DriverDate, GpuVendorInfo? Vendor);

/// <summary>
/// Read-only hardware extras for the System specs dialog's Drivers &amp; BIOS section: installed display drivers
/// (Display class registry: DriverDesc, DriverVersion, DriverDate, ProviderName), CPU microcode revision/status
/// (CentralProcessor\0 Update Revision / Update Status), and the pure formatting/age/steps/vendor helpers.
/// Reads only the registry; nothing is installed, flashed, changed or logged. Values vanish with the snapshot.
/// </summary>
internal static class SystemHardwareDetails
{
    private const string DisplayClassPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
    private const string ProcessorPath = @"HARDWARE\DESCRIPTION\System\CentralProcessor\0";
    private const double CacheMilliseconds = 60000;
    private static readonly object Gate = new();
    private static SystemHardwareCapture? _cache;
    private static long _cacheTicks;

    /// <summary>Registry-probed driver/microcode details, cached for 60 s like the other static System facts.</summary>
    public static SystemHardwareCapture Capture()
    {
        lock (Gate)
        {
            var elapsed = _cache is null ? double.MaxValue : (Stopwatch.GetTimestamp() - _cacheTicks) * 1000.0 / Stopwatch.Frequency;
            if (_cache is not null && elapsed < CacheMilliseconds) return _cache;
            SystemHardwareCapture fresh;
            try { fresh = new SystemHardwareCapture(ReadGpuDrivers(), ReadCpuMicrocode()); }
            catch { fresh = _cache ?? new SystemHardwareCapture(Array.Empty<GpuDriverSnapshot>(), null); }
            _cache = fresh;
            _cacheTicks = Stopwatch.GetTimestamp();
            return fresh;
        }
    }

    public static void Invalidate()
    {
        lock (Gate) { _cache = null; _cacheTicks = 0; }
    }

    private static IReadOnlyList<GpuDriverSnapshot> ReadGpuDrivers()
    {
        var list = new List<GpuDriverSnapshot>();
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(DisplayClassPath);
            if (root is null) return list;
            foreach (var keyName in root.GetSubKeyNames())
            {
                if (keyName.Length != 4 || !int.TryParse(keyName, NumberStyles.None, CultureInfo.InvariantCulture, out _)) continue;
                try
                {
                    using var key = root.OpenSubKey(keyName);
                    if (key is null) continue;
                    var description = (key.GetValue("DriverDesc") as string)?.Trim();
                    if (string.IsNullOrWhiteSpace(description)) continue;
                    var version = (key.GetValue("DriverVersion") as string)?.Trim() ?? string.Empty;
                    var dateText = (key.GetValue("DriverDate") as string)?.Trim() ?? string.Empty;
                    var provider = (key.GetValue("ProviderName") as string)?.Trim() ?? string.Empty;
                    list.Add(new GpuDriverSnapshot(description!, version, dateText, ParseDriverDate(dateText), provider));
                }
                catch { }
            }
        }
        catch { }
        // Largest VRAM first is not known here; keep adapter-name order for a stable, testable list.
        return list.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static CpuMicrocodeSnapshot? ReadCpuMicrocode()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(ProcessorPath);
            if (key is null) return null;
            if (!TryReadRegistryInt(key.GetValue("Update Revision"), out var revision)) return null;
            int? status = TryReadRegistryInt(key.GetValue("Update Status"), out var statusValue) ? statusValue : null;
            return new CpuMicrocodeSnapshot(revision, status);
        }
        catch
        {
            return null;
        }
    }

    private static bool TryReadRegistryInt(object? raw, out int value)
    {
        value = 0;
        switch (raw)
        {
            case byte[] bytes:
                if (bytes.Length == 0) return false;
                // Update Revision is a little-endian DWORD byte array (5E 00 00 00 -> 0x5E).
                value = bytes[0] | (bytes.Length > 1 ? bytes[1] << 8 : 0) | (bytes.Length > 2 ? bytes[2] << 16 : 0) | (bytes.Length > 3 ? bytes[3] << 24 : 0);
                return true;
            case int i: value = i; return true;
            case long l when l >= int.MinValue && l <= int.MaxValue: value = (int)l; return true;
            case string s when int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed): value = parsed; return true;
            default: return false;
        }
    }

    /// <summary>Parses the registry DriverDate (e.g. "9-17-2026") using invariant formats; null when missing/unreadable.</summary>
    public static DateTime? ParseDriverDate(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        if (text.Length == 0) return null;
        var formats = new[] { "M-d-yyyy", "MM-dd-yyyy", "M/d/yyyy", "MM/dd/yyyy", "yyyy-MM-dd", "yyyy/MM/dd" };
        if (DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact)) return exact.Date;
        return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed.Date : null;
    }

    /// <summary>Readable driver release date, e.g. "17 September 2026"; "release date not reported" when unknown.</summary>
    public static string FormatDriverDate(DateTime? date) =>
        date is null ? "release date not reported" : "released " + date.Value.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>Resolves the per-adapter driver rows from snapshot.Gpus + snapshot.GpuDrivers (name match, then index).</summary>
    public static IReadOnlyList<ResolvedGpuDriver> ResolveGpuDrivers(IReadOnlyList<GpuSnapshot>? gpus, IReadOnlyList<GpuDriverSnapshot>? drivers)
    {
        var rows = new List<ResolvedGpuDriver>();
        var gpuList = gpus ?? Array.Empty<GpuSnapshot>();
        var driverList = drivers ?? Array.Empty<GpuDriverSnapshot>();
        if (gpuList.Count == 0 && driverList.Count == 0) return rows;
        if (gpuList.Count == 0)
        {
            foreach (var detail in driverList)
                rows.Add(new ResolvedGpuDriver(CleanName(detail.Name, rows.Count + 1), detail.DriverVersion, detail.ProviderName, detail.DriverDate, SystemSpecsLinks.GpuVendorFor(detail.Name, detail.ProviderName)));
            return rows;
        }
        for (var i = 0; i < gpuList.Count; i++)
        {
            var gpu = gpuList[i];
            var name = CleanName(gpu.Name, i + 1);
            GpuDriverSnapshot? detail = null;
            if (driverList.Count > 0)
            {
                foreach (var candidate in driverList)
                {
                    if (string.Equals((candidate.Name ?? string.Empty).Trim(), name, StringComparison.OrdinalIgnoreCase)) { detail = candidate; break; }
                }
                if (detail is null && i < driverList.Count) detail = driverList[i];
            }
            var version = !string.IsNullOrWhiteSpace(gpu.DriverVersion) ? gpu.DriverVersion.Trim() : (detail?.DriverVersion ?? string.Empty).Trim();
            var provider = (detail?.ProviderName ?? string.Empty).Trim();
            rows.Add(new ResolvedGpuDriver(name, version, provider, detail?.DriverDate, SystemSpecsLinks.GpuVendorFor(name, provider)));
        }
        return rows;
    }

    private static string CleanName(string? name, int index) =>
        string.IsNullOrWhiteSpace(name) ? "Graphics adapter " + index.ToString(CultureInfo.InvariantCulture) : name!.Trim();

    /// <summary>"NVIDIA GeForce RTX 3080 Ti · provider NVIDIA · version 32.0.16.1714 · released 17 September 2026".</summary>
    public static string FormatGpuDriverRow(ResolvedGpuDriver driver)
    {
        var parts = new List<string> { driver.Name };
        if (!string.IsNullOrWhiteSpace(driver.ProviderName)) parts.Add("provider " + driver.ProviderName);
        parts.Add(string.IsNullOrWhiteSpace(driver.DriverVersion) ? "version not reported" : "version " + driver.DriverVersion);
        parts.Add(FormatDriverDate(driver.DriverDate));
        return string.Join(" · ", parts);
    }

    /// <summary>"0x5E (94) · update status 0x06" or "Not reported" when the microcode could not be read.</summary>
    public static string FormatMicrocode(CpuMicrocodeSnapshot? microcode)
    {
        if (microcode is null) return "Not reported";
        var text = "0x" + microcode.Revision.ToString("X2", CultureInfo.InvariantCulture) + " (" + microcode.Revision.ToString(CultureInfo.InvariantCulture) + ")";
        if (microcode.UpdateStatus is int status) text += " · update status 0x" + status.ToString("X2", CultureInfo.InvariantCulture);
        return text;
    }

    public const string CpuChipsetNote = "CPU and chipset drivers come via Windows Update or your motherboard vendor; microcode updates arrive through BIOS or Windows updates.";
    public const string DriverUpdateNote = "Windows Update is the nearest automatic route for driver updates. Some GPUs need the vendor app (NVIDIA App, AMD Software: Adrenalin Edition, Intel Driver & Support Assistant); the vendor links above lead to the latest drivers.";
    public const string BiosManualNote = "BIOS updates are manual and vendor-specific; Hex can't flash a BIOS or install drivers for you. No automatic BIOS update is attempted.";
    public const string BiosManualNoteLocal = "BIOS updates are manual and vendor-specific; Hex Voice Assistant can't flash a BIOS or install drivers for you. No automatic BIOS update is attempted.";
    /// <summary>Mode-aware BIOS note: local mode names the product, the legacy Hex path keeps its wording.</summary>
    public static string CurrentBiosManualNote => SpeechEnginePolicy.UsesLegacyHex ? BiosManualNote : BiosManualNoteLocal;

    private static readonly Regex BiosDateRegex = new(@"\((\d{1,2})/(\d{1,2})/(\d{4})\)", RegexOptions.Compiled);

    /// <summary>Parses the release date out of a formatted BIOS string such as "1.A0 (07/10/2024)" (M/d/yyyy).</summary>
    public static DateTime? ParseBiosReleaseDate(string? bios)
    {
        var text = (bios ?? string.Empty).Trim();
        if (text.Length == 0) return null;
        var match = BiosDateRegex.Match(text);
        if (!match.Success) return null;
        var dateText = match.Groups[1].Value + "/" + match.Groups[2].Value + "/" + match.Groups[3].Value;
        return DateTime.TryParseExact(dateText, new[] { "M/d/yyyy", "MM/dd/yyyy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date.Date
            : null;
    }

    /// <summary>Age of the BIOS release in years at the snapshot's capture time; null when the date is unknown.</summary>
    public static double? BiosAgeYears(DateTime? releaseDate, DateTime capturedAtLocal)
    {
        if (releaseDate is null) return null;
        var days = (capturedAtLocal.Date - releaseDate.Value.Date).TotalDays;
        if (days < 0) days = 0;
        // Truncate to one decimal ("~2.4 years old") so the heuristic never overstates the age.
        return Math.Floor(days / 365.0 * 10.0) / 10.0;
    }

    public const double BiosOutOfDateThresholdYears = 2.0;

    /// <summary>Heuristic ("may"): a BIOS release two or more years old is flagged; never claims it is definitely outdated.</summary>
    public static bool IsBiosProbablyOutOfDate(double? ageYears) => ageYears is double age && age >= BiosOutOfDateThresholdYears;

    /// <summary>"~2.4 years old (released 10 July 2024)" / "release date not reported".</summary>
    public static string FormatBiosAge(DateTime? releaseDate, DateTime capturedAtLocal)
    {
        var age = BiosAgeYears(releaseDate, capturedAtLocal);
        if (age is null || releaseDate is null) return "release date not reported";
        return "~" + age.Value.ToString("0.0", CultureInfo.InvariantCulture) + " years old (released " +
               releaseDate.Value.ToString("d MMMM yyyy", CultureInfo.InvariantCulture) + ")";
    }

    /// <summary>Prominent ("may") note for an old BIOS; a reassuring note when recent; unknown-date wording otherwise.</summary>
    public static string BuildBiosAgeNote(DateTime? releaseDate, DateTime capturedAtLocal)
    {
        var age = BiosAgeYears(releaseDate, capturedAtLocal);
        if (age is null) return "BIOS release date not reported — check your motherboard vendor's support page for the latest BIOS.";
        if (IsBiosProbablyOutOfDate(age))
            return "BIOS may be out of date (~" + age.Value.ToString("0.0", CultureInfo.InvariantCulture) + " years old)";
        return "BIOS looks recent (~" + age.Value.ToString("0.0", CultureInfo.InvariantCulture) + " years old)";
    }

    /// <summary>Numbered manual BIOS update steps: exact model -> vendor support page -> download -> AC power/backup -> vendor instructions.</summary>
    public static IReadOnlyList<string> BuildBiosSteps(string? motherboard, BoardVendorInfo vendor)
    {
        var hasModel = !string.IsNullOrWhiteSpace(motherboard);
        var model = hasModel ? motherboard!.Trim() : string.Empty;
        var page = vendor.IsKnownVendor ? vendor.Name + " support page" : "motherboard support page";
        return new[]
        {
            hasModel
                ? "1. Confirm your exact motherboard model: " + model + "."
                : "1. Confirm your exact motherboard model (check the System page, the box or the manual).",
            "2. Open the " + page + ": " + vendor.Url,
            "3. Download the latest BIOS for this model and read its release notes.",
            "4. Connect AC power (or use a UPS) and back up important files before updating.",
            "5. Follow the vendor's update instructions exactly (USB flash, BIOS menu or vendor tool). Don't power off during the update.",
        };
    }

    /// <summary>Plain text for the optional Copy BIOS steps action.</summary>
    public static string BuildBiosStepsText(string? motherboard, BoardVendorInfo vendor, DateTime? releaseDate, DateTime capturedAtLocal)
    {
        var lines = new List<string>
        {
            "BIOS update steps — " + (string.IsNullOrWhiteSpace(motherboard) ? "motherboard" : motherboard!.Trim()),
            "BIOS: " + FormatBiosAge(releaseDate, capturedAtLocal),
            BuildBiosAgeNote(releaseDate, capturedAtLocal),
            string.Empty,
        };
        lines.AddRange(BuildBiosSteps(motherboard, vendor));
        lines.Add(string.Empty);
        lines.Add(CurrentBiosManualNote);
        return string.Join("\n", lines) + "\n";
    }
}
