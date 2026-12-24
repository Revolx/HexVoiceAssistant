using System.Media;
using System.Security;
using System.Text;

namespace HexVoiceAssistant;

/// <summary>
/// 0.44 Sounds &amp; notifications: the accepted SoundStyle values and their normalisation. Kept next to the
/// sound player so AppSettings, the Settings card and AppSounds share one canonical list.
/// </summary>
public static class SoundStyles
{
    public const string Default = "Default";
    public const string Soft = "Soft";
    public const string Chime = "Chime";
    public const string Custom = "Custom";

    /// <summary>The choices shown in Settings, in display order.</summary>
    public static readonly IReadOnlyList<string> All = new[] { Default, Soft, Chime, Custom };

    /// <summary>Unknown, missing or blank values fall back to Default so older settings files keep working.</summary>
    public static string Normalize(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        foreach (var style in All)
        {
            if (string.Equals(style, trimmed, StringComparison.OrdinalIgnoreCase)) return style;
        }
        return Default;
    }

    public static bool IsCustom(string? value) => Normalize(value) == Custom;
}

/// <summary>Result of validating a user-picked custom notification WAV (never contains the full path in UI copy).</summary>
public sealed record CustomSoundValidation(bool IsValid, string? FileName, string? FullPath, string? Error)
{
    public static CustomSoundValidation None { get; } = new(false, null, null, "No WAV file chosen.");
}

/// <summary>The style actually played after reading settings and applying the Custom-missing fallback to Default.</summary>
internal sealed record ResolvedSoundPlayback(bool Enabled, string Style, string? CustomFilePath, bool FallbackToDefault, string? FallbackReason);

/// <summary>
/// 0.44 app sounds. Reads the saved Settings safely on every play so a change applies immediately, plays the
/// chosen cue/notification style and never throws into the UI or timer threads.
///
/// Default keeps the pre-0.44 Windows system sounds (Asterisk cue / Exclamation notification). Soft and Chime are
/// generated as in-memory 16-bit PCM WAVs and played on a background thread. Custom plays a validated .wav file;
/// a missing or invalid file falls back to Default. Tray balloons are separate: Windows supplies their own sound
/// and they are controlled by ShowTrayNotifications in the UI.
/// </summary>
public static class AppSounds
{
    /// <summary>Test-only: mute every app sound (cues, timer notification, Test sound). Inert unless set to "1".</summary>
    public const string MuteAllEnvironmentVariable = "HEXVOICE_E2E_MUTE_SOUNDS";

    /// <summary>Pre-0.44 test hook: mute the timer notification and log TIMER_SOUND muted=true. Inert unless "1".</summary>
    public const string MuteTimerEnvironmentVariable = "HEXVOICE_E2E_MUTE_TIMER_SOUND";

    /// <summary>Largest accepted custom WAV (10 MB) so a huge file can never be buffered/played by accident.</summary>
    public const int MaxCustomWavBytes = 10 * 1024 * 1024;

    private const int SampleRate = 44100;
    private static readonly Lazy<byte[]> SoftWav = new(BuildSoftToneWav, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<byte[]> ChimeWav = new(BuildChimeWav, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Short cue used when push-to-talk starts and stops.</summary>
    public static void PlayCue() => Play(notification: false);

    /// <summary>Notification sound used when a timer finishes (and by the Settings Test sound button).</summary>
    public static void PlayNotification() => Play(notification: true);

    /// <summary>
    /// Validates a custom sound file: must exist, end in .wav, be a sane size and start with a RIFF/WAVE header.
    /// File I/O failures are reported as an invalid result instead of throwing.
    /// </summary>
    public static CustomSoundValidation ValidateCustomSound(string? path)
    {
        var raw = (path ?? string.Empty).Trim();
        if (raw.Length == 0) return CustomSoundValidation.None;
        string full;
        try
        {
            full = Path.GetFullPath(raw);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or SecurityException)
        {
            return new CustomSoundValidation(false, null, null, "That file path is not valid.");
        }

        var fileName = Path.GetFileName(full);
        if (!string.Equals(Path.GetExtension(full), ".wav", StringComparison.OrdinalIgnoreCase))
            return new CustomSoundValidation(false, fileName, full, "Choose a .wav file.");
        try
        {
            var info = new FileInfo(full);
            if (!info.Exists) return new CustomSoundValidation(false, fileName, full, "File not found.");
            if (info.Length < 44) return new CustomSoundValidation(false, fileName, full, "That file is too small to be a WAV.");
            if (info.Length > MaxCustomWavBytes) return new CustomSoundValidation(false, fileName, full, "That file is too large (limit 10 MB).");
            Span<byte> header = stackalloc byte[12];
            using (var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var read = stream.Read(header);
                if (read < 12 || header[0] != (byte)'R' || header[1] != (byte)'I' || header[2] != (byte)'F' || header[3] != (byte)'F' ||
                    header[8] != (byte)'W' || header[9] != (byte)'A' || header[10] != (byte)'V' || header[11] != (byte)'E')
                    return new CustomSoundValidation(false, fileName, full, "That file is not a valid WAV.");
            }
            return new CustomSoundValidation(true, fileName, full, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException or ArgumentException)
        {
            return new CustomSoundValidation(false, fileName, full, "Could not read that file.");
        }
    }

    /// <summary>True when <paramref name="path"/> passes <see cref="ValidateCustomSound"/>.</summary>
    public static bool IsValidCustomSound(string? path) => ValidateCustomSound(path).IsValid;

    /// <summary>
    /// Pure style chooser shared by playback and tests: SoundsEnabled off is silent; Custom with a valid WAV plays
    /// the file; Custom with a missing/invalid path falls back to Default (the reason is kept for logging/UI).
    /// </summary>
    internal static ResolvedSoundPlayback ResolvePlayback(AppSettings? settings)
    {
        if (settings is null || !settings.SoundsEnabled)
            return new ResolvedSoundPlayback(false, SoundStyles.Default, null, false, null);
        var style = SoundStyles.Normalize(settings.SoundStyle);
        if (style == SoundStyles.Custom)
        {
            var check = ValidateCustomSound(settings.CustomSoundPath);
            if (check.IsValid && check.FullPath is not null)
                return new ResolvedSoundPlayback(true, SoundStyles.Custom, check.FullPath, false, null);
            return new ResolvedSoundPlayback(true, SoundStyles.Default, null, true, check.Error ?? "Invalid custom sound.");
        }
        return new ResolvedSoundPlayback(true, style, null, false, null);
    }

    private static void Play(bool notification)
    {
        var kind = notification ? "notification" : "cue";
        try
        {
            // Quiet harness runs can silence everything; the older timer-only mute keeps its exact log line.
            if (IsSet(MuteAllEnvironmentVariable))
            {
                AppLog.Info("SOUND_MUTED: kind=" + kind);
                return;
            }
            if (notification && IsSet(MuteTimerEnvironmentVariable))
            {
                AppLog.Info("TIMER_SOUND muted=true");
                return;
            }

            var settings = SettingsStore.Load();
            var playback = ResolvePlayback(settings);
            if (!playback.Enabled)
            {
                AppLog.Info("SOUND_SKIPPED: kind=" + kind + "; soundsEnabled=false");
                return;
            }

            if (playback.FallbackToDefault)
            {
                AppLog.Warn("SOUND_FALLBACK: kind=" + kind + "; style=Custom; fallback=Default; reason=" + (playback.FallbackReason ?? "invalid"));
            }

            if (playback.Style == SoundStyles.Custom && playback.CustomFilePath is not null)
            {
                AppLog.Info("SOUND_PLAY: kind=" + kind + "; style=Custom");
                PlayWavFile(playback.CustomFilePath, kind);
                return;
            }

            if (playback.Style == SoundStyles.Soft || playback.Style == SoundStyles.Chime)
            {
                AppLog.Info("SOUND_PLAY: kind=" + kind + "; style=" + playback.Style);
                PlayWavBytes(playback.Style == SoundStyles.Soft ? SoftWav.Value : ChimeWav.Value, kind);
                return;
            }

            AppLog.Info("SOUND_PLAY: kind=" + kind + "; style=Default");
            PlayDefault(notification);
        }
        catch (Exception ex)
        {
            // Sounds are optional: a missing device, blocked env or failed settings read must never escape.
            AppLog.Warn("SOUND_PLAY_FAILED: kind=" + kind + "; " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static bool IsSet(string name) =>
        string.Equals(Environment.GetEnvironmentVariable(name), "1", StringComparison.Ordinal);

    private static void PlayDefault(bool notification)
    {
        if (notification) SystemSounds.Exclamation.Play();
        else SystemSounds.Asterisk.Play();
    }

    /// <summary>Plays in-memory preset WAVs without blocking the caller (and without disposing the stream early).</summary>
    private static void PlayWavBytes(byte[] wav, string kind)
    {
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                using var stream = new MemoryStream(wav, writable: false);
                using var player = new SoundPlayer(stream);
                player.PlaySync();
            }
            catch (Exception ex)
            {
                AppLog.Warn("SOUND_PLAY_FAILED: kind=" + kind + "; " + ex.GetType().Name + ": " + ex.Message);
            }
        });
    }

    private static void PlayWavFile(string path, string kind)
    {
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                using var player = new SoundPlayer(path);
                player.PlaySync();
            }
            catch (Exception ex)
            {
                AppLog.Warn("SOUND_PLAY_FAILED: kind=" + kind + "; " + ex.GetType().Name + ": " + ex.Message);
            }
        });
    }

    /// <summary>140 ms gentle 660 Hz sine, low amplitude, with a short linear fade in and out.</summary>
    internal static byte[] BuildSoftToneWav()
    {
        var samples = new List<short>();
        AppendTone(samples, 660.0, 0.140, 0.16, 0.012, 0.060, 0.0, 0.0);
        return BuildWav(samples);
    }

    /// <summary>Two-note E5 -&gt; A5 chime, each note softly attacking and decaying; generated as 16-bit mono PCM.</summary>
    internal static byte[] BuildChimeWav()
    {
        var samples = new List<short>();
        AppendTone(samples, 659.25, 0.150, 0.20, 0.006, 0.090, 2.5, 0.16);
        AppendSilence(samples, 0.025);
        AppendTone(samples, 880.0, 0.230, 0.20, 0.006, 0.160, 2.8, 0.16);
        return BuildWav(samples);
    }

    private static void AppendTone(List<short> samples, double frequency, double seconds, double amplitude,
        double attackSeconds, double releaseSeconds, double decay, double harmonic)
    {
        var count = Math.Max(1, (int)Math.Round(seconds * SampleRate));
        var attack = Math.Max(1, (int)Math.Round(attackSeconds * SampleRate));
        var release = Math.Max(1, (int)Math.Round(releaseSeconds * SampleRate));
        for (var i = 0; i < count; i++)
        {
            var t = (double)i / SampleRate;
            var envelope = 1.0;
            if (i < attack) envelope *= (double)i / attack;
            var fromEnd = count - 1 - i;
            if (fromEnd < release) envelope *= (double)fromEnd / release;
            if (decay > 0) envelope *= Math.Exp(-decay * t / seconds);
            var phase = 2.0 * Math.PI * frequency * t;
            var value = Math.Sin(phase) + (harmonic * Math.Sin(2.0 * phase));
            var sample = amplitude * envelope * value * short.MaxValue;
            samples.Add((short)Math.Clamp((int)Math.Round(sample), short.MinValue, short.MaxValue));
        }
    }

    private static void AppendSilence(List<short> samples, double seconds)
    {
        var count = Math.Max(0, (int)Math.Round(seconds * SampleRate));
        for (var i = 0; i < count; i++) samples.Add(0);
    }

    /// <summary>Wraps 16-bit mono samples in a canonical RIFF/WAVE PCM file (44-byte header + data).</summary>
    internal static byte[] BuildWav(IReadOnlyList<short> samples)
    {
        var dataBytes = samples.Count * 2;
        using var stream = new MemoryStream(44 + dataBytes);
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataBytes);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write((short)1); // mono
        writer.Write(SampleRate);
        writer.Write(SampleRate * 2); // byte rate: mono * 2 bytes
        writer.Write((short)2); // block align
        writer.Write((short)16); // bits per sample
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataBytes);
        foreach (var sample in samples) writer.Write(sample);
        writer.Flush();
        return stream.ToArray();
    }
}
