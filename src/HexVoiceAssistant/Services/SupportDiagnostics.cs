using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace HexVoiceAssistant;

/// <summary>Allowlisted, environment-only inputs for a safe support diagnostics block.</summary>
public sealed record SupportDiagnosticsInfo(
    string AppVersion,
    string Edition,
    string WindowsVersion,
    string Architecture,
    string InstallKind,
    string SpeechEngine,
    string ActivationMode,
    int SilenceGraceMilliseconds,
    string WakeMatching,
    string SpeakerGuard,
    string Theme);

/// <summary>
/// 0.48 safe support diagnostics. This is deliberately an ALLOWLIST built from environment/edition fields only: it
/// never reads or formats the wake/stop phrases, microphone selection, Pro/licence data, transcripts, history, logs,
/// usernames, file paths or free-form settings text. Users can copy this block into a public GitHub issue.
/// </summary>
public static class SupportDiagnostics
{
    public const string Heading = "Hex Voice Assistant diagnostics (safe to share)";
    public const string PrivacyLine = "Privacy: safe fields only — no wake/stop phrases, microphone names, Pro codes, transcripts, logs, usernames or file paths.";

    /// <summary>
    /// Collects the safe snapshot. Optional parameters exist so unit tests can pin machine-dependent values without
    /// touching the registry or entitlement state; production callers pass only settings and the portable flag.
    /// </summary>
    public static SupportDiagnosticsInfo Collect(
        AppSettings settings,
        bool isPortable,
        SpeechEngineMode? engine = null,
        string? windowsVersion = null,
        string? architecture = null,
        bool? isPro = null,
        string? installKind = null)
    {
        var edition = (isPro ?? ProEntitlement.IsPro) ? "Pro" : "Free";
        var install = installKind ?? (StoreMode.IsPackaged
            ? "Microsoft Store"
            : isPortable ? "Portable" : InstallationService.IsRunningInstalled() ? "Installed" : "Portable");
        var engineMode = engine ?? SpeechEnginePolicy.Resolve();
        var speechEngine = engineMode == SpeechEngineMode.Hex ? "Hex (installed)" : "Bundled local";
        var activationMode = HandsFreeSettings.IsOpenMic(settings) ? "Hands-free" : "Push-to-talk";
        var silenceGrace = HandsFreeSettings.NormalizeSilenceGrace(settings.SilenceGraceMilliseconds);
        var wakeMatching = HandsFreeSettings.WakeSensitivityName(settings.WakeSensitivity);
        var speakerGuard = settings.IgnoreSpeakerAudio ? "On" : "Off";
        var windows = windowsVersion ?? ReadWindowsVersionSafe();
        var arch = architecture ?? DescribeArchitecture(RuntimeInformation.OSArchitecture);
        return new SupportDiagnosticsInfo(
            AppVersion: AppInfo.VersionText,
            Edition: edition,
            WindowsVersion: windows,
            Architecture: arch,
            InstallKind: install,
            SpeechEngine: speechEngine,
            ActivationMode: activationMode,
            SilenceGraceMilliseconds: silenceGrace,
            WakeMatching: wakeMatching,
            SpeakerGuard: speakerGuard,
            Theme: ThemeCatalog.NormalizeName(settings.Theme));
    }

    public static string CollectAndBuild(AppSettings settings, bool isPortable) => Build(Collect(settings, isPortable));

    /// <summary>Formats a plain-text block safe to paste into a public issue. Every value is sanitized/one-line.</summary>
    public static string Build(SupportDiagnosticsInfo info)
    {
        var builder = new StringBuilder();
        builder.AppendLine(Heading);
        builder.AppendLine("App: " + SanitizeValue(AppInfo.Name) + " " + SanitizeValue(info.AppVersion));
        builder.AppendLine("Edition: " + SanitizeValue(info.Edition));
        builder.AppendLine("Windows: " + SanitizeValue(info.WindowsVersion) + " (" + SanitizeValue(info.Architecture) + ")");
        builder.AppendLine("Install: " + SanitizeValue(info.InstallKind));
        builder.AppendLine("Speech engine: " + SanitizeValue(info.SpeechEngine));
        builder.AppendLine("Activation mode: " + SanitizeValue(info.ActivationMode));
        builder.AppendLine("Silence grace: " + info.SilenceGraceMilliseconds.ToString(CultureInfo.InvariantCulture) + " ms");
        builder.AppendLine("Wake matching: " + SanitizeValue(info.WakeMatching));
        builder.AppendLine("Speaker guard: " + SanitizeValue(info.SpeakerGuard));
        builder.AppendLine("Theme: " + SanitizeValue(info.Theme));
        builder.Append(PrivacyLine);
        return builder.ToString();
    }

    /// <summary>
    /// Defense in depth for the few free-form environment fields (Windows edition/build and architecture): remove
    /// control characters/newlines, collapse spaces and cap length so no multi-line or path-like content can leak in.
    /// </summary>
    public static string SanitizeValue(string? value, int maxLength = 140)
    {
        if (string.IsNullOrWhiteSpace(value)) return "Unknown";
        var builder = new StringBuilder(Math.Min(value.Length, maxLength));
        var lastWasSpace = false;
        foreach (var ch in value.Trim())
        {
            var isSpace = char.IsWhiteSpace(ch) || char.IsControl(ch);
            if (isSpace)
            {
                if (lastWasSpace) continue;
                builder.Append(' ');
                lastWasSpace = true;
                continue;
            }
            // Only printable text survives; path separators and user-name-looking content have no place in these fields.
            if (char.IsControl(ch) || ch == '\\' || ch == '/' || ch == '<' || ch == '>') continue;
            builder.Append(ch);
            lastWasSpace = false;
            if (builder.Length >= maxLength) break;
        }
        var clean = builder.ToString().Trim();
        return clean.Length == 0 ? "Unknown" : clean;
    }

    private static string ReadWindowsVersionSafe()
    {
        try
        {
            var version = SystemInfoProvider.ReadWindowsVersion();
            if (!string.IsNullOrWhiteSpace(version)) return version!;
        }
        catch (Exception)
        {
            // Fall back to Environment below; diagnostics must never break the page.
        }
        try { return Environment.OSVersion.VersionString; }
        catch (Exception) { return "Unknown"; }
    }

    private static string DescribeArchitecture(Architecture architecture) => architecture switch
    {
        Architecture.X64 => "x64",
        Architecture.X86 => "x86",
        Architecture.Arm64 => "ARM64",
        Architecture.Arm => "ARM",
        _ => architecture.ToString(),
    };
}
