using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

public enum SystemCommandKind
{
    MediaPlayPause,
    MediaNext,
    MediaPrevious,
    MediaStop,
    MediaApp,
    VolumeUp,
    VolumeDown,
    Mute,
    Unmute,
    SetVolume,
    Sleep,
    SignOut,
    Restart,
    Shutdown,
    CancelShutdown,
    Screenshot,
}

/// <summary>One built-in deterministic system/media/power command (Value = exact volume percent, AppTarget = "play <app>").</summary>
public sealed record SystemCommand(
    SystemCommandKind Kind,
    int Value = 0,
    string? AppTarget = null,
    bool Pause = false);

/// <summary>Wording/severity MainForm passes to its themed ConfirmActionDialog.</summary>
public sealed record SystemConfirmation(string Title, string Message, string ConfirmLabel, bool Danger);

/// <summary>
/// Pure phrase parser for built-in media, volume, power and screenshot controls. These are deterministic OS
/// controls only: no LLM, no network, no transcription. It deliberately does NOT match bare "stop"/"cancel"
/// (existing Cancel) or "close X"/"lock" (existing built-ins), and the service runs it before the catalog and
/// Start Menu fallbacks so the new phrases win over Unmatched.
/// </summary>
public static class SystemCommandParser
{
    private static readonly Regex MediaPlay = new(@"^(?:play|resume)(?:\s+(?:some\s+)?(?:music|media|something|anything|a\s+song|songs?|a\s+track|tracks?|the\s+music|my\s+music))?$", RegexOptions.Compiled);
    private static readonly Regex MediaPause = new(@"^pause(?:\s+(?:the\s+|my\s+)?(?:music|media|something|a\s+song|songs?|a\s+track|tracks?))?$", RegexOptions.Compiled);
    private static readonly Regex MediaNext = new(@"^(?:skip|next)(?:\s+(?:a\s+|the\s+)?(?:song|track|music|media))?$", RegexOptions.Compiled);
    private static readonly Regex MediaPrevious = new(@"^(?:previous|last)(?:\s+(?:a\s+|the\s+)?(?:song|track|music|media))?$", RegexOptions.Compiled);
    private static readonly Regex MediaStop = new(@"^stop\s+(?:the\s+)?(?:music|media|sound)$", RegexOptions.Compiled);

    private static readonly Regex VolumeUp = new(@"^(?:turn\s+(?:the\s+)?volume\s+up|turn\s+it\s+up|turn\s+up\s+(?:the\s+)?volume|volume\s+up|increase\s+(?:the\s+)?volume|louder|raise\s+(?:the\s+)?volume)$", RegexOptions.Compiled);
    private static readonly Regex VolumeDown = new(@"^(?:turn\s+(?:the\s+)?volume\s+down|turn\s+it\s+down|turn\s+down\s+(?:the\s+)?volume|volume\s+down|decrease\s+(?:the\s+)?volume|lower\s+(?:the\s+)?volume|quieter)$", RegexOptions.Compiled);
    private static readonly Regex Mute = new(@"^mute(?:\s+(?:the\s+)?(?:volume|sound|audio|it))?$", RegexOptions.Compiled);
    private static readonly Regex Unmute = new(@"^unmute(?:\s+(?:the\s+)?(?:volume|sound|audio|it))?$", RegexOptions.Compiled);
    private static readonly Regex SetVolume = new(@"^(?:(?:set|change|turn)\s+)?(?:the\s+)?volume\s+(?:to\s+)?(\d{1,3})(?:\s*(?:%|percent))?$", RegexOptions.Compiled);

    private static readonly Regex Sleep = new(@"^(?:sleep|sleep\s+(?:the\s+|my\s+)?(?:computer|pc)|put\s+(?:the\s+|my\s+)?(?:computer|pc)\s+to\s+sleep|go\s+to\s+sleep)$", RegexOptions.Compiled);
    private static readonly Regex SignOut = new(@"^(?:sign\s+out|log\s+off|log\s+out)(?:\s+of\s+(?:windows|my\s+pc|this\s+pc|the\s+pc))?$", RegexOptions.Compiled);
    private static readonly Regex Restart = new(@"^(?:restart|reboot)(?:\s+(?:the\s+|my\s+)?(?:computer|pc))?$", RegexOptions.Compiled);
    private static readonly Regex Shutdown = new(@"^(?:shut\s+down|shut\s+down\s+(?:the\s+|my\s+)?(?:computer|pc)|turn\s+off\s+(?:the\s+|my\s+)?(?:pc|computer)|power\s+off|power\s+off\s+(?:the\s+|my\s+)?(?:pc|computer))$", RegexOptions.Compiled);
    private static readonly Regex CancelShutdown = new(@"^(?:cancel|abort|stop)\s+shutdown$", RegexOptions.Compiled);
    private static readonly Regex Screenshot = new(@"^(?:take\s+a?\s?screen\s?shot|capture\s+(?:the\s+)?screen|screenshot)$", RegexOptions.Compiled);

    private static readonly Regex MediaApp = new(@"^(play|resume|pause)\s+(.+)$", RegexOptions.Compiled);

    private static readonly HashSet<string> GenericMediaTargets = new(StringComparer.Ordinal)
    {
        "music", "the music", "my music", "some music",
        "something", "anything", "a song", "song", "songs", "some songs",
        "a track", "track", "tracks", "media", "the media", "sound",
    };

    public static bool TryParse(string? transcript, out SystemCommand? command)
    {
        command = null;
        var text = VoiceCommandText.PrepareCommandText(transcript);
        if (text.Length == 0) return false;

        if (MediaStop.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.MediaStop); return true; }
        if (MediaNext.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.MediaNext); return true; }
        if (MediaPrevious.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.MediaPrevious); return true; }
        if (MediaPlay.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.MediaPlayPause); return true; }
        if (MediaPause.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.MediaPlayPause); return true; }

        var appMatch = MediaApp.Match(text);
        if (appMatch.Success)
        {
            var verb = appMatch.Groups[1].Value;
            var target = VoiceCommandText.CleanRequestedTarget(appMatch.Groups[2].Value).Trim();
            if (target.Length > 0 && !GenericMediaTargets.Contains(target))
            {
                command = new SystemCommand(SystemCommandKind.MediaApp, AppTarget: target, Pause: verb == "pause");
                return true;
            }
            // "play something", "play a song", "pause media" etc. stay generic PlayPause.
            command = new SystemCommand(SystemCommandKind.MediaPlayPause);
            return true;
        }

        if (VolumeUp.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.VolumeUp); return true; }
        if (VolumeDown.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.VolumeDown); return true; }
        if (Mute.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Mute); return true; }
        if (Unmute.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Unmute); return true; }
        var setVolume = SetVolume.Match(text);
        if (setVolume.Success && int.TryParse(setVolume.Groups[1].Value, out var percent))
        {
            command = new SystemCommand(SystemCommandKind.SetVolume, Math.Clamp(percent, 0, 100));
            return true;
        }

        if (CancelShutdown.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.CancelShutdown); return true; }
        if (Sleep.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Sleep); return true; }
        if (SignOut.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.SignOut); return true; }
        if (Restart.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Restart); return true; }
        if (Shutdown.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Shutdown); return true; }
        if (Screenshot.IsMatch(text)) { command = new SystemCommand(SystemCommandKind.Screenshot); return true; }
        return false;
    }

    public static SystemCommand? Parse(string? transcript) => TryParse(transcript, out var command) ? command : null;
}
