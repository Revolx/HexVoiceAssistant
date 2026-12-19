namespace HexVoiceAssistant;

/// <summary>
/// One session-only entry for the Home page Recent voice commands list. Hands-free entries contain only the
/// post-wake command text passed to the command executor (never pre-wake or ambient speech). This is held in
/// memory by the UI; it is not written to the activity log or to disk.
/// </summary>
public sealed record VoiceCommandHistoryEntry(
    DateTimeOffset Timestamp,
    string Mode,
    string Transcript,
    string Result,
    bool Success,
    string? Detail = null);
