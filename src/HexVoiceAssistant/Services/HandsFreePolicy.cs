namespace HexVoiceAssistant;

/// <summary>
/// Configuration for <see cref="HandsFreePolicy"/>.
/// </summary>
/// <remarks>
/// <para>
/// Phrases are matched after <see cref="VoiceCommandText.Normalize"/>: case- and
/// punctuation-insensitive and whole-word. <see cref="WakePhrase"/> must contain at least one
/// letter or digit. A <see cref="StopPhrase"/> that is empty, whitespace, or punctuation only
/// disables stop-phrase handling.
/// </para>
/// <para>
/// <see cref="MaxUtterance"/> defaults to 30 seconds. C# cannot use a <see cref="TimeSpan"/> as a
/// compile-time optional parameter default, so the positional parameter defaults to
/// <c>default(TimeSpan)</c> and this property maps omitted/zero values to 30 seconds.
/// </para>
/// </remarks>
public sealed record HandsFreeOptions(
    string WakePhrase,
    string StopPhrase,
    TimeSpan SilenceGrace,
    TimeSpan ResetGrace,
    double VoiceRmsDb = -50,
    double VoicePeakDb = -40,
    TimeSpan MaxUtterance = default)
{
    /// <summary>The maximum awake duration used when <see cref="MaxUtterance"/> is omitted or zero.</summary>
    public static readonly TimeSpan DefaultMaxUtterance = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Maximum time a wake session may stay awake before it finishes with reason
    /// <c>max-duration</c>. Defaults to 30 seconds when omitted or passed as <see cref="TimeSpan.Zero"/>.
    /// </summary>
    public TimeSpan MaxUtterance { get; init; } = MaxUtterance == default ? DefaultMaxUtterance : MaxUtterance;
}

/// <summary>What the hands-free policy wants the caller to do after an event.</summary>
public enum HandsFreeActionKind
{
    /// <summary>Keep listening; nothing to finish or restart.</summary>
    None,

    /// <summary>The wake session ended; the caller should use the command and then call <see cref="HandsFreePolicy.Reset"/>.</summary>
    Finish,

    /// <summary>Passive listening saw activity but no wake; the caller should reset and restart listening.</summary>
    CancelAndRestart,
}

/// <summary>
/// Result of an event passed to <see cref="HandsFreePolicy"/>.
/// </summary>
/// <param name="Kind">What the caller should do.</param>
/// <param name="Reason">
/// Trigger for <see cref="HandsFreeActionKind.Finish"/> (<c>silence</c>, <c>max-duration</c>, or
/// <c>stop-phrase</c>) or <c>no-wake</c> for <see cref="HandsFreeActionKind.CancelAndRestart"/>;
/// empty for <see cref="HandsFreeActionKind.None"/>.
/// </param>
/// <param name="Command">
/// Normalized post-wake command for <see cref="HandsFreeActionKind.Finish"/> (empty string when
/// there is no command); <c>null</c> for other actions.
/// </param>
/// <param name="Caption">
/// Normalized post-wake caption snapshot with everything from the stop phrase onward removed.
/// Carried by <see cref="HandsFreeActionKind.Finish"/> and by <see cref="HandsFreeActionKind.None"/>
/// results from <see cref="HandsFreePolicy.OnPartial"/> while awake or on the wake transition;
/// <c>null</c> for passive <see cref="HandsFreeActionKind.None"/> results,
/// <see cref="HandsFreeActionKind.CancelAndRestart"/>, and the <c>None</c> results from
/// <see cref="HandsFreePolicy.OnLevel"/> and <see cref="HandsFreePolicy.Tick"/>.
/// </param>
public sealed record HandsFreeAction(
    HandsFreeActionKind Kind,
    string Reason = "",
    string? Command = null,
    string? Caption = null);

/// <summary>Result of extracting the command from a final transcript.</summary>
/// <param name="HasWake">
/// Whether the transcript starts with the configured wake phrase, or the caller confirmed the
/// session was already awake from live partials (see <see cref="HandsFreePolicy.ExtractFinal(string?, string?)"/>).
/// </param>
/// <param name="Command">Normalized command after removing the wake phrase and any stop phrase; empty when none.</param>
/// <param name="Reason"><c>no-wake</c>, <c>empty</c>, or <c>ok</c>.</param>
public sealed record HandsFreeCommandResult(bool HasWake, string Command, string Reason);

/// <summary>
/// Pure, deterministic state machine for hands-free wake, stop, and silence handling.
/// </summary>
/// <remarks>
/// <para>
/// The policy performs no I/O, raises no timers, and does not execute or log commands. All times
/// are supplied by the caller through <see cref="DateTimeOffset"/> values. The instance is not
/// thread-safe; callers should serialize calls or lock around them.
/// </para>
/// <para>
/// <b>Wake matching.</b> Text is normalized with <see cref="VoiceCommandText.Normalize"/>. While
/// passive, the wake phrase must appear at the absolute start of the combined text as a whole-word
/// prefix. The comparison ignores spaces inside the matched prefix, so <c>hey pc</c> also matches
/// <c>Hey, P.C.</c>, <c>hey p c</c>, and <c>heypc</c>, but the match must end at a word boundary
/// (end of text or a following space), so <c>heypcopen</c> does not wake. A shorter prefix of the
/// (space-free) wake phrase (for example <c>hey</c> for <c>hey computer</c>, or <c>hey p</c> for
/// <c>hey pc</c>) waits; any other text marks a mismatch. Once a mismatch is seen, further text
/// does not wake until <see cref="Reset"/> is called; <see cref="CancelAndRestart"/> is returned
/// after <see cref="HandsFreeOptions.ResetGrace"/> of silence from the last voice frame or partial
/// change. Ambient speech before the wake phrase therefore never wakes and never appears in
/// <see cref="Caption"/>, actions, or results. With no voice or text at all, passive listening
/// stays <see cref="HandsFreeActionKind.None"/> indefinitely.
/// </para>
/// <para>
/// <b>Partial snapshots.</b> <see cref="OnPartial"/> takes the current recognition snapshot: the
/// stable finalized prefix and the tentative hypothesis. They are combined as
/// <c>normalize(stable + " " + tentative)</c>. While awake, the wake prefix is stripped when it is
/// still present; otherwise the snapshot is treated as post-wake text, so callers may pass either
/// the full utterance or only the continuation after the wake was committed.
/// </para>
/// <para>
/// <b>Final transcript salvage.</b> <see cref="ExtractFinal(string?)"/> requires the final
/// transcript to start with the wake phrase. <see cref="ExtractFinal(string?, string?)"/> is for a
/// session that already woke from live partials: when the final transcript does not repeat the
/// wake (or is empty), the command is taken from the post-wake final transcript, or from the last
/// awake caption when the transcript yields nothing. A session that never woke is cancelled, never
/// finished, so ambient pre-wake speech cannot become a command.
/// </para>
/// <para>
/// <b>Voice activity.</b> A level frame is voice when <c>rmsDb &gt;= VoiceRmsDb</c> or
/// <c>peakDb &gt;= VoicePeakDb</c>. Voice frames and partial changes update the last-activity
/// timestamp; unchanged snapshots and non-voice frames do not.
/// </para>
/// <para>
/// <b>Awake timeouts.</b> While awake, reaching <see cref="HandsFreeOptions.SilenceGrace"/> of
/// silence since the last activity returns <c>Finish("silence")</c>; reaching the awake age of
/// <see cref="HandsFreeOptions.MaxUtterance"/> returns <c>Finish("max-duration")</c>. Timeouts are
/// evaluated by <see cref="Tick"/>, <see cref="OnLevel"/>, and <see cref="OnPartial"/> (after
/// updating activity). If both deadlines have passed, the deadline that expired first is reported;
/// an exact tie reports <c>silence</c>. A voice frame or partial change at a deadline resets the
/// relevant timer instead of finishing.
/// </para>
/// <para>
/// <b>Stop phrase.</b> When configured, the stop phrase is matched case- and
/// punctuation-insensitively as a whole word anywhere after the wake phrase. On a live partial it
/// takes precedence over elapsed timeouts and returns <c>Finish("stop-phrase")</c>, cutting the
/// caption and command from the first occurrence onward (so <c>stop listening now</c> cuts at
/// <c>stop</c> and <c>stop listening to music</c> also cuts at <c>stop</c>). A bare <c>stop</c> is
/// only a stop phrase when configured exactly as <c>stop</c>. With no stop phrase configured, stop
/// words are ordinary command text.
/// </para>
/// <para>
/// <b>Completion.</b> <c>Finish</c> is only returned while awake; <c>CancelAndRestart</c> only
/// while passive. After either is returned the policy is latched until <see cref="Reset"/>:
/// <see cref="IsAwake"/> is <c>false</c>, <see cref="Caption"/> is empty, and every further call
/// returns <see cref="HandsFreeActionKind.None"/> with default fields. The final action carries a
/// snapshot of the caption and command, so callers should handle it before resetting.
/// </para>
/// </remarks>
public sealed class HandsFreePolicy
{
    private const string NoWakeReason = "no-wake";
    private const string EmptyReason = "empty";
    private const string OkReason = "ok";
    private const string SilenceReason = "silence";
    private const string MaxDurationReason = "max-duration";
    private const string StopPhraseReason = "stop-phrase";

    private enum PolicyState
    {
        Passive,
        Awake,
        Finished,
    }

    private readonly string _wakeCompact;
    private readonly string? _stop;
    private readonly TimeSpan _silenceGrace;
    private readonly TimeSpan _resetGrace;
    private readonly TimeSpan _maxUtterance;
    private readonly double _voiceRmsDb;
    private readonly double _voicePeakDb;

    private PolicyState _state = PolicyState.Passive;
    private bool _mismatch;
    private bool _hasActivity;
    private DateTimeOffset? _lastActivity;
    private DateTimeOffset _awakeStartedAt;
    private string _caption = string.Empty;
    private string _lastCombined = string.Empty;

    /// <summary>
    /// Creates a policy from <paramref name="options"/> and validates them.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><see cref="HandsFreeOptions.WakePhrase"/> has no letters or digits.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A grace period is not positive, <see cref="HandsFreeOptions.MaxUtterance"/> is negative, or a
    /// voice threshold is not finite.
    /// </exception>
    public HandsFreePolicy(HandsFreeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var wake = VoiceCommandText.Normalize(options.WakePhrase);
        if (wake.Length == 0)
            throw new ArgumentException("WakePhrase must contain at least one letter or digit.", nameof(options.WakePhrase));

        if (options.SilenceGrace <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(options.SilenceGrace), "SilenceGrace must be greater than zero.");
        if (options.ResetGrace <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(options.ResetGrace), "ResetGrace must be greater than zero.");
        if (!double.IsFinite(options.VoiceRmsDb))
            throw new ArgumentOutOfRangeException(nameof(options.VoiceRmsDb), "VoiceRmsDb must be a finite number.");
        if (!double.IsFinite(options.VoicePeakDb))
            throw new ArgumentOutOfRangeException(nameof(options.VoicePeakDb), "VoicePeakDb must be a finite number.");

        // TimeSpan.Zero (including a with-expression that clears MaxUtterance) selects the 30s default.
        var maxUtterance = options.MaxUtterance == default ? HandsFreeOptions.DefaultMaxUtterance : options.MaxUtterance;
        if (maxUtterance <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(options.MaxUtterance), "MaxUtterance must be greater than zero.");

        var stop = VoiceCommandText.Normalize(options.StopPhrase);

        _wakeCompact = wake.Replace(" ", string.Empty);
        _stop = stop.Length == 0 ? null : stop;
        _silenceGrace = options.SilenceGrace;
        _resetGrace = options.ResetGrace;
        _voiceRmsDb = options.VoiceRmsDb;
        _voicePeakDb = options.VoicePeakDb;
        _maxUtterance = maxUtterance;
    }

    /// <summary>True only while a wake session is active and has not finished or been reset.</summary>
    public bool IsAwake => _state == PolicyState.Awake;

    /// <summary>
    /// Normalized post-wake command text currently being heard (everything from the stop phrase
    /// onward removed). Empty when passive, after finish/cancel, or before any command text.
    /// </summary>
    public string Caption => _state == PolicyState.Awake ? _caption : string.Empty;

    /// <summary>
    /// Processes the current recognition snapshot. While passive, a leading wake phrase starts a
    /// session; while awake, the snapshot updates the caption and can detect the stop phrase or an
    /// elapsed timeout.
    /// </summary>
    /// <param name="stable">Finalized transcript prefix for the current utterance.</param>
    /// <param name="tentative">Unfinalized transcript continuation for the current utterance.</param>
    /// <param name="nowUtc">Current UTC time supplied by the caller.</param>
    /// <returns>The action to take; <see cref="HandsFreeActionKind.None"/> when listening continues.</returns>
    public HandsFreeAction OnPartial(string stable, string tentative, DateTimeOffset nowUtc)
    {
        if (_state == PolicyState.Finished) return NoAction();

        var combined = Combine(stable, tentative);
        var changed = !string.Equals(combined, _lastCombined, StringComparison.Ordinal);
        if (changed)
        {
            _lastCombined = combined;
            _hasActivity = true;
            _lastActivity = nowUtc;
        }

        if (_state == PolicyState.Passive)
        {
            if (combined.Length == 0 || _mismatch)
                return EvaluatePassiveTimeout(nowUtc);

            var wake = MatchWakeAt(combined, 0, out _);
            if (wake == WakeMatch.Full)
            {
                _state = PolicyState.Awake;
                _awakeStartedAt = nowUtc;
                _lastActivity = nowUtc;
                _caption = string.Empty;
                return UpdateAwakeText(combined, nowUtc);
            }

            if (wake == WakeMatch.Prefix)
                return EvaluatePassiveTimeout(nowUtc);

            // Speech that is neither the wake phrase nor a prefix of it: this attempt cannot wake.
            _mismatch = true;
            return EvaluatePassiveTimeout(nowUtc);
        }

        return UpdateAwakeText(combined, nowUtc);
    }

    /// <summary>
    /// Processes one audio-level frame. A voice frame updates the last-activity timestamp;
    /// non-voice frames only let timeouts advance.
    /// </summary>
    /// <param name="rmsDb">Frame RMS level in decibels.</param>
    /// <param name="peakDb">Frame peak level in decibels.</param>
    /// <param name="nowUtc">Current UTC time supplied by the caller.</param>
    /// <returns>The action to take; <see cref="HandsFreeActionKind.None"/> when listening continues.</returns>
    public HandsFreeAction OnLevel(double rmsDb, double peakDb, DateTimeOffset nowUtc)
    {
        if (_state == PolicyState.Finished) return NoAction();

        if (IsVoice(rmsDb, peakDb))
        {
            _hasActivity = true;
            _lastActivity = nowUtc;
        }

        return _state == PolicyState.Passive
            ? EvaluatePassiveTimeout(nowUtc)
            : EvaluateAwakeTimeout(nowUtc);
    }

    /// <summary>
    /// Advances timers to <paramref name="nowUtc"/>. Call periodically while listening; it is the
    /// only way passive reset and awake silence/max-duration can fire when no other events arrive.
    /// </summary>
    /// <param name="nowUtc">Current UTC time supplied by the caller.</param>
    /// <returns>The action to take; <see cref="HandsFreeActionKind.None"/> when listening continues.</returns>
    public HandsFreeAction Tick(DateTimeOffset nowUtc)
    {
        if (_state == PolicyState.Finished) return NoAction();

        return _state == PolicyState.Passive
            ? EvaluatePassiveTimeout(nowUtc)
            : EvaluateAwakeTimeout(nowUtc);
    }

    /// <summary>
    /// Extracts the command from a final transcript without reading or changing live state.
    /// The transcript must start with the wake phrase at a word boundary; the comparison ignores
    /// spaces inside the wake, so <c>hey pc</c> also matches <c>Hey, P.C.</c>, <c>hey p c</c>, and
    /// <c>heypc</c>. The leading wake is removed and, when configured, everything from the first
    /// whole-word stop phrase onward is cut. The remaining normalized text is returned as-is;
    /// polite lead-ins are left for <see cref="VoiceCommandParser.Parse"/> to handle.
    /// </summary>
    /// <param name="transcript">Final transcript, or <c>null</c>.</param>
    /// <returns>
    /// <c>HasWake=false</c> / <c>Reason="no-wake"</c> when the wake phrase is not at the absolute
    /// start; otherwise <c>HasWake=true</c> with <c>Reason="empty"</c> (empty command) or
    /// <c>Reason="ok"</c>.
    /// </returns>
    public HandsFreeCommandResult ExtractFinal(string? transcript)
    {
        var text = VoiceCommandText.Normalize(transcript);
        if (MatchWakeAt(text, 0, out var afterWake) != WakeMatch.Full)
            return new HandsFreeCommandResult(false, string.Empty, NoWakeReason);

        return BuildFinalResult(CutToCommand(text.Substring(afterWake)));
    }

    /// <summary>
    /// Extracts the command from the final transcript of a session that was already awake from
    /// live partials, without reading or changing live state. A final transcript that does not
    /// start with the wake phrase (or is empty) is not discarded: the post-wake text is taken from
    /// the final transcript, dropping anything before an embedded wake phrase so ambient pre-wake
    /// speech cannot become command text, and the last awake caption is used when the transcript
    /// yields no command. The stop phrase is still cut. Pass <c>null</c> for
    /// <paramref name="awakeCaption"/> when the session was never awake to keep the strict
    /// <see cref="ExtractFinal(string?)"/> behavior.
    /// </summary>
    /// <param name="transcript">Final transcript, or <c>null</c>.</param>
    /// <param name="awakeCaption">
    /// Caption snapshot carried by the <see cref="HandsFreeActionKind.Finish"/> action: the last
    /// normalized post-wake caption of the live session. Non-null confirms the session woke from
    /// live partials; it may be empty when the wake phrase was heard without a command.
    /// </param>
    /// <returns>
    /// <c>HasWake=true</c> whenever <paramref name="awakeCaption"/> is non-null, even when the
    /// final transcript lacked the wake phrase. <c>Reason</c> is <c>"ok"</c> when a command is
    /// returned and <c>"empty"</c> when neither the transcript nor the caption has command text.
    /// </returns>
    public HandsFreeCommandResult ExtractFinal(string? transcript, string? awakeCaption)
    {
        if (awakeCaption is null) return ExtractFinal(transcript);

        var text = VoiceCommandText.Normalize(transcript);
        string command;
        if (MatchWakeAt(text, 0, out var afterWake) == WakeMatch.Full)
        {
            command = CutToCommand(text.Substring(afterWake));
        }
        else
        {
            // The live partials woke this session, but Hex's final transcript did not repeat the
            // wake phrase. If the full-clip transcript contains a later wake phrase, drop everything
            // through it so ambient pre-wake speech never becomes command text.
            var embeddedWakeEnd = FindEmbeddedWakeEnd(text);
            command = CutToCommand(embeddedWakeEnd >= 0 ? text.Substring(embeddedWakeEnd) : text);
        }

        if (command.Length == 0)
            command = CutToCommand(VoiceCommandText.Normalize(awakeCaption));

        return BuildFinalResult(command);
    }

    private static HandsFreeCommandResult BuildFinalResult(string command) =>
        command.Length == 0
            ? new HandsFreeCommandResult(true, string.Empty, EmptyReason)
            : new HandsFreeCommandResult(true, command, OkReason);

    /// <summary>
    /// Returns the policy to fresh passive listening: clears awake/finished state, the mismatch
    /// latch, activity timers, and the caption. Configured options are kept. Safe to call in any
    /// state and more than once.
    /// </summary>
    public void Reset()
    {
        _state = PolicyState.Passive;
        _mismatch = false;
        _hasActivity = false;
        _lastActivity = null;
        _awakeStartedAt = default;
        _caption = string.Empty;
        _lastCombined = string.Empty;
    }

    private static HandsFreeAction NoAction() => new(HandsFreeActionKind.None);

    private static string Combine(string? stable, string? tentative) =>
        VoiceCommandText.Normalize((stable ?? string.Empty) + " " + (tentative ?? string.Empty));

    private enum WakeMatch
    {
        None,
        Prefix,
        Full,
    }

    /// <summary>
    /// Matches the configured wake phrase against <paramref name="normalized"/> from
    /// <paramref name="start"/> (which must be a word boundary), ignoring spaces so
    /// <c>hey pc</c> matches <c>hey p c</c> and <c>heypc</c>. A full match must end at a word
    /// boundary; <paramref name="afterWake"/> is the index just past the matched wake and its
    /// separating space.
    /// </summary>
    private WakeMatch MatchWakeAt(string normalized, int start, out int afterWake)
    {
        afterWake = -1;
        var matched = 0;
        for (var i = start; i < normalized.Length; i++)
        {
            var c = normalized[i];
            if (c == ' ') continue;
            if (c != _wakeCompact[matched]) return WakeMatch.None;
            matched++;
            if (matched < _wakeCompact.Length) continue;

            // Require a word boundary so "heypcopen" is not treated as the wake "hey pc".
            if (i + 1 == normalized.Length)
            {
                afterWake = normalized.Length;
                return WakeMatch.Full;
            }

            if (normalized[i + 1] == ' ')
            {
                afterWake = i + 2;
                return WakeMatch.Full;
            }

            return WakeMatch.None;
        }

        return matched > 0 ? WakeMatch.Prefix : WakeMatch.None;
    }

    /// <summary>
    /// Finds a whole-word wake phrase after the start of <paramref name="normalized"/> and returns
    /// the index just past it, or -1. Used to drop ambient pre-wake text from a final transcript.
    /// </summary>
    private int FindEmbeddedWakeEnd(string normalized)
    {
        for (var start = 1; start < normalized.Length; start++)
        {
            if (normalized[start - 1] != ' ' || normalized[start] == ' ') continue;
            if (MatchWakeAt(normalized, start, out var afterWake) == WakeMatch.Full)
                return afterWake;
        }

        return -1;
    }

    private string CutToCommand(string normalizedPostWake)
    {
        var stopIndex = FindStopIndex(normalizedPostWake);
        if (stopIndex >= 0) normalizedPostWake = normalizedPostWake.Substring(0, stopIndex);
        return normalizedPostWake.Trim();
    }

    private int FindStopIndex(string normalizedPostWake)
    {
        if (_stop is null || normalizedPostWake.Length == 0) return -1;

        // Padding with spaces enforces whole-word boundaries at both ends. The match index in the
        // padded string equals the stop phrase start index in normalizedPostWake.
        return (" " + normalizedPostWake + " ").IndexOf(" " + _stop + " ", StringComparison.Ordinal);
    }

    private bool IsVoice(double rmsDb, double peakDb) =>
        rmsDb >= _voiceRmsDb || peakDb >= _voicePeakDb;

    private HandsFreeAction EvaluatePassiveTimeout(DateTimeOffset nowUtc)
    {
        if (_hasActivity && _lastActivity is { } last && nowUtc - last >= _resetGrace)
        {
            _state = PolicyState.Finished;
            _caption = string.Empty;
            return new HandsFreeAction(HandsFreeActionKind.CancelAndRestart, NoWakeReason);
        }

        return NoAction();
    }

    private HandsFreeAction EvaluateAwakeTimeout(DateTimeOffset nowUtc)
    {
        if (_lastActivity is not { } last) return NoAction();

        var silenceElapsed = nowUtc - last >= _silenceGrace;
        var maxElapsed = nowUtc - _awakeStartedAt >= _maxUtterance;
        if (!silenceElapsed && !maxElapsed) return NoAction();

        string reason;
        if (silenceElapsed && maxElapsed)
        {
            // Both deadlines passed between calls: report whichever would have fired first.
            // Equal deadlines report silence.
            reason = (last - _awakeStartedAt) + _silenceGrace <= _maxUtterance
                ? SilenceReason
                : MaxDurationReason;
        }
        else
        {
            reason = silenceElapsed ? SilenceReason : MaxDurationReason;
        }

        return Finish(reason);
    }

    private HandsFreeAction Finish(string reason)
    {
        var command = _caption;
        var caption = _caption;
        _state = PolicyState.Finished;
        _caption = string.Empty;
        return new HandsFreeAction(HandsFreeActionKind.Finish, reason, command, caption);
    }

    private HandsFreeAction UpdateAwakeText(string combined, DateTimeOffset nowUtc)
    {
        var postWake = MatchWakeAt(combined, 0, out var afterWake) == WakeMatch.Full
            ? combined.Substring(afterWake)
            : combined;
        var stopIndex = FindStopIndex(postWake);
        if (stopIndex >= 0)
        {
            _caption = postWake.Substring(0, stopIndex).Trim();
            return Finish(StopPhraseReason);
        }

        _caption = postWake;

        var timeout = EvaluateAwakeTimeout(nowUtc);
        if (timeout.Kind != HandsFreeActionKind.None) return timeout;

        return new HandsFreeAction(HandsFreeActionKind.None, string.Empty, null, _caption);
    }
}
