using System.Text;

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
    TimeSpan MaxUtterance = default,
    string WakeSensitivity = HandsFreeSettings.LegacyWakeSensitivity,
    bool IgnoreSpeakerAudio = false)
{
    // 0.48: WakeSensitivity defaults to Broad for direct low-level callers so existing HandsFreePolicy tests and
    // ad-hoc construction keep the old tolerant matching; production goes through HandsFreeRunner.OptionsFromSettings,
    // which always passes the persisted setting (Strict by default). IgnoreSpeakerAudio defaults to false for direct
    // callers (no meter is read); OptionsFromSettings passes the persisted default true for production runners.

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
/// passive, the wake phrase must appear at the start of the combined text as a whole-word prefix,
/// optionally after one or more common attention lead-ins (<c>hey</c>, <c>okay</c>, <c>ok</c>,
/// <c>hi</c>, <c>hello</c>, <c>um</c>, <c>uh</c>, <c>so</c>). A lead-in the wake phrase itself starts
/// with is not treated as a lead-in, so <c>hey computer</c> matches directly (there is no double
/// lead-in rule), while <c>hey rev</c> and <c>okay rev</c> wake a configured <c>rev</c> and strip both
/// the lead-in and the wake. The comparison ignores spaces inside the matched wake, so <c>hey pc</c>
/// also matches <c>Hey, P.C.</c>, <c>hey p c</c>, and <c>heypc</c>, and the match must end at a word
/// boundary, so <c>heypcopen</c> does not wake. Short wake phrases (three to five letters) tolerate one
/// edit and longer ones two edits for near-homophones: substitutions and extra letters, with doubled
/// letters collapsed, so <c>rev</c> accepts <c>red</c>, <c>ref</c>, <c>rav</c>, <c>revs</c> and
/// <c>reff</c> (but not <c>re</c>, <c>revelation</c> or <c>rest</c>; a dropped letter never matches),
/// and <c>hey computer</c> accepts <c>hey computor</c>, <c>they computer</c> and <c>hey computerx</c>.
/// Wake phrases under three letters match exactly only. A single-word wake of three or four letters also
/// accepts a prefix-family spelling that starts with the whole wake and adds at most five letters (for
/// <c>rev</c>: <c>reverend</c>, <c>revrent</c>, <c>review</c>, <c>reverse</c>), because tiny.en often
/// completes a short wake word; longer words such as <c>revelation</c>/<c>revolution</c> do not match. A
/// shorter prefix of the (space-free) wake phrase (for example <c>hey</c> for <c>hey computer</c>, or
/// <c>hey p</c> for <c>hey pc</c>), a leading lead-in word, or a prefix of one (<c>h</c>, <c>he</c>,
/// <c>hel</c>) waits; any other text marks a mismatch. A mismatch only blocks snapshots that do not start
/// with the wake: a LATER snapshot that starts with the wake (fuzzy, lead-in or prefix family included)
/// recovers and wakes, because tiny.en's first fragment is often junk and the rolling partial window
/// slides an earlier non-wake start out. Ambient speech before the wake phrase never wakes and never
/// appears in <see cref="Caption"/>, actions, or results. <see cref="CancelAndRestart"/> is returned
/// after <see cref="HandsFreeOptions.ResetGrace"/> of silence from the last voice frame or partial
/// change. With no voice or text at all, passive listening stays <see cref="HandsFreeActionKind.None"/>
/// indefinitely.
/// </para>
/// <para>
/// <b>Attention-word variants.</b> When the configured wake phrase itself begins with an attention word
/// (<c>hey</c>, <c>okay</c>, <c>ok</c>, <c>hi</c> or <c>hello</c>), any other attention word from that set
/// before the same core phrase also wakes: for <c>hey computer</c>, <c>okay computer</c>,
/// <c>ok computer</c>, <c>hi computer</c> and <c>hello computer</c> all wake, strip the attention word and
/// core phrase, and report <see cref="LastWakeMatchedLeadIn"/> as <c>true</c> without marking the exact
/// core as fuzzy or prefix-family. A bare core (<c>computer</c>), filler words (<c>um computer</c>,
/// <c>so computer</c>, <c>uh computer</c>), and a repeated attention word (<c>hey hey computer</c>) do not
/// wake. The core phrase follows the configured wake sensitivity: Strict requires it exactly, Balanced
/// adds its fuzzy near-homophones, and Broad also allows its short-wake prefix family. Wakes not starting
/// with an attention word keep the existing lead-in rules.
/// </para>
/// <para>
/// <b>Partial snapshots.</b> <see cref="OnPartial"/> takes the current recognition snapshot: the
/// stable finalized prefix and the tentative hypothesis. They are combined as
/// <c>normalize(stable + " " + tentative)</c>. While awake, the wake prefix is stripped when it is
/// still present; otherwise the snapshot is treated as post-wake text, so callers may pass either
/// the full utterance or only the continuation after the wake was committed. A prefix-family spelling
/// is only stripped from an awake snapshot when the session woke through a prefix-family variant or
/// the same variant, so command text such as "reverse camera" survives an exact "rev" wake.
/// </para>
/// <para>
/// <b>Repeated wakes and retry boundaries.</b> Repeated wake words after a match ("rev rev open",
/// "Reverend Reverend open") are stripped. Inside command text a later standalone wake token is a retry
/// boundary: only the text after the LAST one is the command ("rev play spotify rev play spotify" ->
/// "play spotify", "rev spotify rev play spotify" -> "play spotify"), and a trailing wake word with no
/// text after it is trimmed. Retry boundaries are exact wake spellings or the session's matched variant,
/// not fuzzy near-homophones, so "rev open red dead redemption" keeps "red"; a leading fuzzy repeat
/// directly after the wake ("rev reff open") is still stripped. The same rules apply to live captions,
/// strict final extraction and awake-session final salvage.
/// </para>
/// <para>
/// <b>Final transcript salvage.</b> <see cref="ExtractFinal(string?)"/> requires the final
/// transcript to start with the wake phrase (fuzzy, lead-in and prefix-family rules included, with
/// repeated wake words and retry boundaries stripped). <see cref="ExtractFinal(string?, string?)"/> is for
/// a session that already woke from live partials: when the final transcript does not repeat the wake (or
/// is empty), the command is taken from the post-wake final transcript, dropping anything through the LAST
/// embedded wake phrase so ambient pre-wake speech never becomes command text, or from the last awake
/// caption when the transcript yields nothing. A session that never woke is cancelled, never finished, so
/// ambient pre-wake speech cannot become a command.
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
/// relevant timer instead of finishing. A session primed with <see cref="WakeWithoutText"/> (after a
/// wake-only final transcript) waits for its first command text for the supplied first-command grace
/// before silence may end it; after command text arrives the normal silence grace applies.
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
    private readonly string _wakeSqueezed;
    private readonly string _wakeSensitivity;
    private readonly int _wakeFuzzyTolerance;
    private readonly int _wakeFirstWordLength;
    private readonly int _wakePrefixFamilyMaxLength;
    private readonly string? _wakeAttentionWord;
    private readonly string _wakeCoreCompact;
    private readonly string _wakeCoreSqueezed;
    private readonly int _wakeCoreFuzzyTolerance;
    private readonly int _wakeCorePrefixFamilyMaxLength;
    private readonly int _wakeCoreFirstWordLength;
    private readonly HashSet<string> _exactWakeSpellings;
    private readonly HashSet<string> _leadIns;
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
    private DateTimeOffset? _pendingCommandUntil;
    // 0.45: the compact spelling that matched when this session woke ("rev", "reverend", "reff", ...), used to
    // recognise the same variant at the start of later rolling partials and at retry boundaries. Never logged.
    private string _wakeVariant = string.Empty;
    private bool _wakeIsPrefixFamily;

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
        _wakeSqueezed = HandsFreeWakeText.Squeeze(_wakeCompact);
        // 0.48 wake sensitivity: Strict = exact only (no fuzzy edits, no doubled-letter squeeze, no prefix family);
        // Balanced = old fuzzy tolerance but no prefix family; Broad = old fuzzy tolerance + prefix family.
        _wakeSensitivity = HandsFreeSettings.NormalizeOptionWakeSensitivity(options.WakeSensitivity);
        _wakeFuzzyTolerance = _wakeSensitivity == HandsFreeSettings.WakeSensitivityStrict ? 0 : HandsFreeWakeText.FuzzyTolerance(_wakeCompact);
        _wakePrefixFamilyMaxLength = _wakeSensitivity == HandsFreeSettings.WakeSensitivityBroad ? HandsFreeWakeText.PrefixFamilyMaxLength(_wakeCompact) : 0;
        var firstSpace = wake.IndexOf(' ');
        _wakeFirstWordLength = firstSpace < 0 ? wake.Length : firstSpace;
        _exactWakeSpellings = new HashSet<string>(StringComparer.Ordinal) { _wakeCompact };
        _wakeAttentionWord = null;
        _wakeCoreCompact = string.Empty;
        _wakeCoreSqueezed = string.Empty;
        _wakeCoreFuzzyTolerance = 0;
        _wakeCorePrefixFamilyMaxLength = 0;
        _wakeCoreFirstWordLength = 0;
        if (firstSpace > 0 && HandsFreeWakeText.IsAttentionWord(wake.Substring(0, firstSpace)))
        {
            // 0.54 attention-word variants: when the configured wake phrase starts with an attention word
            // ("hey computer"), any other common attention word before the same core phrase also wakes
            // ("okay computer", "ok computer", "hi computer", "hello computer"). The core phrase follows the
            // configured wake sensitivity, so Strict still requires the core exactly. Bare "computer" and
            // filler words ("um computer", "so computer", "uh computer") are not variants.
            _wakeAttentionWord = wake.Substring(0, firstSpace);
            var core = wake.Substring(firstSpace + 1);
            _wakeCoreCompact = core.Replace(" ", string.Empty);
            _wakeCoreSqueezed = HandsFreeWakeText.Squeeze(_wakeCoreCompact);
            _wakeCoreFuzzyTolerance = _wakeSensitivity == HandsFreeSettings.WakeSensitivityStrict ? 0 : HandsFreeWakeText.FuzzyTolerance(_wakeCoreCompact);
            _wakeCorePrefixFamilyMaxLength = _wakeSensitivity == HandsFreeSettings.WakeSensitivityBroad ? HandsFreeWakeText.PrefixFamilyMaxLength(_wakeCoreCompact) : 0;
            var coreFirstSpace = core.IndexOf(' ');
            _wakeCoreFirstWordLength = coreFirstSpace < 0 ? core.Length : coreFirstSpace;
            foreach (var attentionWord in HandsFreeWakeText.AttentionWords)
            {
                if (!string.Equals(attentionWord, _wakeAttentionWord, StringComparison.Ordinal))
                    _exactWakeSpellings.Add(attentionWord + _wakeCoreCompact);
            }
        }

        _leadIns = new HashSet<string>(StringComparer.Ordinal);
        foreach (var leadIn in HandsFreeWakeText.LeadIns)
        {
            // A wake phrase that already starts with an attention word ("hey computer") matches directly;
            // that word is not treated as a separate lead-in, so there is no double-lead-in rule to apply.
            if (HandsFreeWakeText.WakeStartsWithLeadIn(wake, leadIn)) continue;
            _leadIns.Add(leadIn);
        }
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
    /// Normalized 0.48 wake sensitivity in effect for this policy: "strict", "balanced" or "broad". Metadata only;
    /// direct callers that omit <see cref="HandsFreeOptions.WakeSensitivity"/> keep the legacy "broad" default.
    /// </summary>
    public string WakeSensitivity => _wakeSensitivity;

    /// <summary>
    /// True when the most recent live wake match needed fuzzy tolerance (a near-homophone spelling such as
    /// "red" for "rev"). Metadata only; never carries transcript text. Cleared by <see cref="Reset"/>.
    /// </summary>
    public bool LastWakeMatchedFuzzy { get; private set; }

    /// <summary>
    /// True when the most recent live wake match skipped an allowed attention lead-in ("hey", "okay", ...).
    /// or used another attention word before the configured core phrase ("okay computer" for "hey computer").
    /// False for the exact configured phrase. Metadata only; cleared by <see cref="Reset"/>.
    /// </summary>
    public bool LastWakeMatchedLeadIn { get; private set; }

    /// <summary>
    /// True when the most recent live wake match was a short-wake prefix-family variant ("Reverend" for "rev").
    /// Metadata only; cleared by <see cref="Reset"/>.
    /// </summary>
    public bool LastWakeMatchedPrefixFamily { get; private set; }

    /// <summary>
    /// True while a passive attempt has seen a snapshot that did not start with the wake phrase. The latch
    /// only blocks non-wake snapshots: a later snapshot that starts with the wake (fuzzy, lead-in or prefix
    /// family) still recovers and wakes. Cleared by <see cref="Reset"/> and on wake. Metadata only.
    /// </summary>
    public bool HasMismatch => _mismatch;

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
            if (combined.Length == 0)
                return EvaluatePassiveTimeout(nowUtc);

            var words = SplitWords(combined);
            var wake = MatchWake(words, 0);
            if (wake.Match == WakeMatch.Full)
            {
                // 0.45 recovery: a snapshot that STARTS with the wake may wake even when an earlier partial of
                // this attempt latched a mismatch. tiny.en often emits a useless first fragment, and with the
                // 3 s rolling partial window an earlier non-wake start slides out; this is what lets a repeated
                // "rev" (or a late clean snapshot) recover instead of waiting for the base final. Ambient text
                // before the wake never wakes: only the start of the CURRENT snapshot is matched, and ambient
                // prefixes stay out of the caption/command.
                _mismatch = false;
                _state = PolicyState.Awake;
                _awakeStartedAt = nowUtc;
                _lastActivity = nowUtc;
                _caption = string.Empty;
                _pendingCommandUntil = null;
                LastWakeMatchedFuzzy = wake.Fuzzy;
                LastWakeMatchedLeadIn = wake.LeadIn;
                LastWakeMatchedPrefixFamily = wake.PrefixFamily;
                _wakeIsPrefixFamily = wake.PrefixFamily;
                _wakeVariant = wake.MatchedCompact;
                return UpdateAwakeText(combined, nowUtc);
            }

            if (_mismatch)
                return EvaluatePassiveTimeout(nowUtc);

            if (wake.Match == WakeMatch.Prefix)
                return EvaluatePassiveTimeout(nowUtc);

            // Speech that is neither the wake phrase nor a prefix of it: this attempt cannot wake yet; it is
            // latched (so text that starts with ambient speech never wakes) but a later snapshot that starts
            // with the wake can still recover, and the reset timer keeps running.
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
    /// The transcript must start with the wake phrase at a word boundary, optionally after allowed
    /// attention lead-ins ("hey", "okay", "ok", "hi", "hello", "um", "uh", "so") and with fuzzy
    /// tolerance for near-homophones (for example "red" / "ref" / "revs" for "rev"). The comparison
    /// ignores spaces inside the wake, so <c>hey pc</c> also matches <c>Hey, P.C.</c>, <c>hey p c</c>,
    /// and <c>heypc</c>. The leading lead-ins and wake are removed and, when configured, everything
    /// from the first whole-word stop phrase onward is cut. The remaining normalized text is returned
    /// as-is; polite lead-ins are left for <see cref="VoiceCommandParser.Parse"/> to handle.
    /// When the wake phrase begins with an attention word, another common attention word before the same
    /// core phrase also matches (for example <c>okay computer</c> for <c>hey computer</c>).
    /// </summary>
    /// <param name="transcript">Final transcript, or <c>null</c>.</param>
    /// <returns>
    /// <c>HasWake=false</c> / <c>Reason="no-wake"</c> when the wake phrase is not at the absolute
    /// start; otherwise <c>HasWake=true</c> with <c>Reason="empty"</c> (empty command) or
    /// <c>Reason="ok"</c>.
    /// </returns>
    public HandsFreeCommandResult ExtractFinal(string? transcript) => ExtractFinal(transcript, out _, out _);

    /// <summary>
    /// Same as <see cref="ExtractFinal(string?)"/>, also reporting privacy-safe match metadata: whether
    /// the start-of-transcript wake match needed fuzzy tolerance and/or skipped an attention lead-in
    /// (including using an alternative attention word before the configured core phrase).
    /// </summary>
    public HandsFreeCommandResult ExtractFinal(string? transcript, out bool fuzzy, out bool leadIn) =>
        ExtractFinal(transcript, out fuzzy, out leadIn, out _);

    /// <summary>
    /// Same as <see cref="ExtractFinal(string?, out bool, out bool)"/>, also reporting whether the wake matched
    /// through the short-wake prefix family (for example "Reverend" for "rev"). Metadata only; an exact
    /// attention-word variant such as "okay computer" for "hey computer" reports no fuzzy or prefix family.
    /// </summary>
    public HandsFreeCommandResult ExtractFinal(string? transcript, out bool fuzzy, out bool leadIn, out bool prefixFamily)
    {
        fuzzy = false;
        leadIn = false;
        prefixFamily = false;
        var text = VoiceCommandText.Normalize(transcript);
        var words = SplitWords(text);
        if (words.Length == 0) return new HandsFreeCommandResult(false, string.Empty, NoWakeReason);

        var match = MatchWake(words, 0);
        if (match.Match != WakeMatch.Full)
            return new HandsFreeCommandResult(false, string.Empty, NoWakeReason);

        fuzzy = match.Fuzzy;
        leadIn = match.LeadIn;
        prefixFamily = match.PrefixFamily;
        // Repeated leading wake words and retry boundaries ("rev play spotify rev play spotify") are stripped
        // here too; the reset base-final check goes through this same method.
        var familyWake = match.PrefixFamily || _wakeIsPrefixFamily;
        var variant = match.PrefixFamily ? match.MatchedCompact : _wakeVariant;
        var command = NormalizePostWakeCommand(words, match.AfterWord, familyWake, variant, out _);
        return BuildFinalResult(command);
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
        var words = SplitWords(text);
        var match = words.Length == 0 ? default : MatchWake(words, 0);
        string command;
        if (match.Match == WakeMatch.Full)
        {
            var familyWake = match.PrefixFamily || _wakeIsPrefixFamily;
            var variant = match.PrefixFamily ? match.MatchedCompact : _wakeVariant;
            command = NormalizePostWakeCommand(words, match.AfterWord, familyWake, variant, out _);
        }
        else
        {
            // The live partials woke this session, but the final transcript did not repeat the wake phrase.
            // If the full-clip transcript contains a later wake phrase, drop everything through the LAST one
            // (a repeated wake / retry boundary) so ambient pre-wake speech never becomes command text.
            var embeddedAfterWord = FindEmbeddedWakeAfterWord(words, _wakeIsPrefixFamily, _wakeVariant);
            command = embeddedAfterWord >= 0
                ? NormalizePostWakeCommand(words, embeddedAfterWord, _wakeIsPrefixFamily, _wakeVariant, out _)
                : NormalizePostWakeCommand(words, 0, false, _wakeVariant, out _);
        }

        if (command.Length == 0)
            command = CutToCommand(VoiceCommandText.Normalize(awakeCaption));

        return BuildFinalResult(command);
    }

    /// <summary>
    /// Primes the policy as awake without any transcript. Used by the local hands-free runner when the
    /// base-model final transcript contained only the wake phrase: the next listening session then accepts
    /// the command without the user repeating the wake. Until the first caption text arrives the awake
    /// silence timeout is extended to <paramref name="firstCommandGrace"/> (measured from
    /// <paramref name="nowUtc"/>); once command text is heard the normal silence grace applies. Ordinary
    /// wake sessions are unaffected.
    /// </summary>
    /// <param name="nowUtc">Current UTC time supplied by the caller.</param>
    /// <param name="firstCommandGrace">How long to wait for the first command text before normal silence rules apply.</param>
    public void WakeWithoutText(DateTimeOffset nowUtc, TimeSpan firstCommandGrace)
    {
        _state = PolicyState.Awake;
        _mismatch = false;
        _hasActivity = false;
        _lastActivity = nowUtc;
        _awakeStartedAt = nowUtc;
        _caption = string.Empty;
        _lastCombined = string.Empty;
        _pendingCommandUntil = firstCommandGrace > TimeSpan.Zero ? nowUtc + firstCommandGrace : null;
        _wakeVariant = string.Empty;
        _wakeIsPrefixFamily = false;
        LastWakeMatchedFuzzy = false;
        LastWakeMatchedLeadIn = false;
        LastWakeMatchedPrefixFamily = false;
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
        _pendingCommandUntil = null;
        _wakeVariant = string.Empty;
        _wakeIsPrefixFamily = false;
        LastWakeMatchedFuzzy = false;
        LastWakeMatchedLeadIn = false;
        LastWakeMatchedPrefixFamily = false;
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
    /// Result of matching the wake phrase at a word boundary: where it ends, how it matched, and the compact
    /// spelling that actually matched (<see cref="MatchedCompact"/>) so retry boundaries can compare it exactly.
    /// </summary>
    private readonly record struct WakeCandidate(
        WakeMatch Match,
        int AfterWord,
        bool Fuzzy,
        bool LeadIn,
        bool PrefixFamily = false,
        string MatchedCompact = "");

    private static string[] SplitWords(string normalized) =>
        normalized.Length == 0 ? Array.Empty<string>() : normalized.Split(' ');

    private static string JoinWords(string[] words, int startWord) =>
        startWord >= words.Length ? string.Empty : string.Join(" ", words, startWord, words.Length - startWord);

    /// <summary>
    /// Matches the configured wake phrase at the word boundary <paramref name="startWord"/>: directly, as an
    /// attention-word alias, or after one or more allowed attention lead-ins ("hey", "okay", ...). Matching
    /// ignores spaces inside the wake phrase, so <c>hey pc</c> matches <c>hey p c</c> and <c>heypc</c>, and
    /// requires a word boundary so <c>heypcopen</c> never matches. A wake of at least three letters tolerates
    /// one edit (two from six letters on) for near-homophones ("red" / "ref" / "revs" for "rev"); the tolerated
    /// edits are substitutions or extra letters, so dropping letters from the wake ("hey p", "re") never wakes.
    /// When the wake begins with an attention word, another attention word before the same core phrase also
    /// matches ("okay computer" for "hey computer"). A proper prefix of the wake or core (or of an allowed
    /// lead-in) waits for more text.
    /// </summary>
    private WakeCandidate MatchWake(string[] words, int startWord)
    {
        if (startWord >= words.Length) return new WakeCandidate(WakeMatch.None, 0, false, false);

        // 0.54 attention-word alias: when the configured wake starts with an attention word ("hey computer"),
        // another common attention word may replace it before the same core phrase ("okay computer"). This is
        // checked before the generic matcher so an exact-core alias such as "hi computer" is reported as a
        // lead-in variant rather than a fuzzy spelling of the whole configured phrase in Balanced/Broad.
        var alias = MatchAttentionAlias(words, startWord);
        if (alias.Match != WakeMatch.None) return alias;

        var direct = MatchWakeDirect(words, startWord);
        if (direct.Match != WakeMatch.None) return direct;

        // One or more attention lead-ins may precede the full wake phrase. A lead-in is only allowed when the
        // wake phrase itself does not start with it, so "hey computer" still matches directly.
        var word = startWord;
        while (word < words.Length && _leadIns.Contains(words[word]))
        {
            word++;
            if (word >= words.Length) return new WakeCandidate(WakeMatch.Prefix, 0, false, true);

            var afterLeadIn = MatchWakeDirect(words, word);
            if (afterLeadIn.Match == WakeMatch.Full)
                return new WakeCandidate(WakeMatch.Full, afterLeadIn.AfterWord, afterLeadIn.Fuzzy, true, false, afterLeadIn.MatchedCompact);
            if (afterLeadIn.Match == WakeMatch.Prefix)
                return new WakeCandidate(WakeMatch.Prefix, 0, false, true);
        }

        // A lone trailing partial lead-in ("h", "he", "hel", "o", "u", ...) may still grow into a lead-in
        // word followed by the wake phrase; wait for more text instead of latching a mismatch.
        if (word == words.Length - 1 && HandsFreeWakeText.IsLeadInPrefix(words[word]))
            return new WakeCandidate(WakeMatch.Prefix, 0, false, false);

        return new WakeCandidate(WakeMatch.None, 0, false, false);
    }

    /// <summary>
    /// 0.54: matches an alternative attention word followed by the configured wake's core phrase, for example
    /// "okay computer" / "hi computer" for "hey computer". The configured leading attention word cannot be
    /// repeated as a substitute ("hey hey computer" stays unmatched), and filler words are not attention words.
    /// </summary>
    private WakeCandidate MatchAttentionAlias(string[] words, int startWord)
    {
        if (_wakeAttentionWord is null || startWord >= words.Length) return new WakeCandidate(WakeMatch.None, 0, false, false);

        var attention = words[startWord];
        if (!HandsFreeWakeText.IsAttentionWord(attention)
            || string.Equals(attention, _wakeAttentionWord, StringComparison.Ordinal))
            return new WakeCandidate(WakeMatch.None, 0, false, false);

        var core = MatchPhraseDirect(words, startWord + 1, _wakeCoreCompact, _wakeCoreSqueezed,
            _wakeCoreFuzzyTolerance, _wakeCorePrefixFamilyMaxLength, _wakeCoreFirstWordLength);
        if (core.Match == WakeMatch.Prefix)
            return new WakeCandidate(WakeMatch.Prefix, 0, false, true);
        if (core.Match != WakeMatch.Full)
            return new WakeCandidate(WakeMatch.None, 0, false, false);

        return new WakeCandidate(WakeMatch.Full, core.AfterWord, core.Fuzzy, true, core.PrefixFamily,
            attention + core.MatchedCompact);
    }

    private WakeCandidate MatchWakeDirect(string[] words, int startWord) =>
        MatchPhraseDirect(words, startWord, _wakeCompact, _wakeSqueezed, _wakeFuzzyTolerance,
            _wakePrefixFamilyMaxLength, _wakeFirstWordLength);

    /// <summary>
    /// Matches one normalized phrase compact (the configured wake phrase, or its core phrase for an attention
    /// word alias) at <paramref name="startWord"/>. Matching ignores spaces inside the phrase, accepts fuzzy
    /// near-homophones when <paramref name="fuzzyTolerance"/> is positive and the short-wake prefix family
    /// when <paramref name="prefixFamilyMaxLength"/> is positive. A proper prefix waits for more text.
    /// </summary>
    private static WakeCandidate MatchPhraseDirect(string[] words, int startWord, string phraseCompact,
        string phraseSqueezed, int fuzzyTolerance, int prefixFamilyMaxLength, int firstWordLength)
    {
        var count = words.Length - startWord;
        if (count <= 0) return new WakeCandidate(WakeMatch.None, 0, false, false);

        // 1) Exact match on the space-free phrase, shortest span first (so "hey p c" wins over a shorter
        //    fuzzy prefix).
        var compact = new StringBuilder();
        for (var k = 1; k <= count; k++)
        {
            compact.Append(words[startWord + k - 1]);
            if (compact.Length == phraseCompact.Length && compact.ToString() == phraseCompact)
                return new WakeCandidate(WakeMatch.Full, startWord + k, false, false, false, compact.ToString());
            if (compact.Length > phraseCompact.Length) break;
        }

        // 2) A proper prefix of the phrase waits for the rest of it.
        compact.Clear();
        for (var k = startWord; k < words.Length; k++) compact.Append(words[k]);
        if (compact.Length < phraseCompact.Length && phraseCompact.StartsWith(compact.ToString(), StringComparison.Ordinal))
            return new WakeCandidate(WakeMatch.Prefix, 0, false, false);

        // 3) Fuzzy near-homophones. Only candidate spans at least as long as the phrase (after collapsing
        //    doubled letters) are considered: substitutions and extra letters, never dropped ones.
        if (fuzzyTolerance > 0)
        {
            // The first word must be at least as long as the phrase's first word (and at least three letters):
            // a stray short token before the wake ("x hey computer") is not swallowed as a fuzzy insertion.
            // This keeps fuzzy matching anchored to the start of the utterance (or after a lead-in).
            var firstWordMinimum = Math.Min(3, firstWordLength);
            if (words[startWord].Length < firstWordMinimum)
                return new WakeCandidate(WakeMatch.None, 0, false, false);

            var bestDistance = int.MaxValue;
            var bestWords = 0;
            var candidate = new StringBuilder();
            for (var k = 1; k <= count; k++)
            {
                candidate.Append(words[startWord + k - 1]);
                var squeezed = HandsFreeWakeText.Squeeze(candidate.ToString());
                if (squeezed.Length < 3 || squeezed.Length < phraseSqueezed.Length) continue;
                if (squeezed.Length - phraseSqueezed.Length > fuzzyTolerance) continue;
                var distance = HandsFreeWakeText.EditDistance(squeezed, phraseSqueezed);
                if (distance > fuzzyTolerance) continue;
                if (distance < bestDistance || (distance == bestDistance && k > bestWords))
                {
                    bestDistance = distance;
                    bestWords = k;
                }
            }

            if (bestWords > 0)
            {
                var matched = new StringBuilder();
                for (var k = 0; k < bestWords; k++) matched.Append(words[startWord + k]);
                var fuzzy = !string.Equals(matched.ToString(), phraseCompact, StringComparison.Ordinal);
                return new WakeCandidate(WakeMatch.Full, startWord + bestWords, fuzzy, false, false, matched.ToString());
            }
        }

        // 4) 0.45 short-wake prefix family: tiny.en frequently completes a short wake to a longer word that
        //    starts with the whole wake ("Reverend", "Revrent", "review" for "rev"). Only a phrase of three or
        //    four letters gets this, only a single candidate word, and only up to five extra letters
        //    ("reverend"/"revrent" match; "revelation"/"revolution" do not). The word boundary is still
        //    required: "reverend open notepad" wakes, "revopen" stays unmatched.
        if (prefixFamilyMaxLength > 0)
        {
            var firstWord = HandsFreeWakeText.Squeeze(words[startWord]);
            if (firstWord.Length > phraseSqueezed.Length
                && firstWord.Length <= prefixFamilyMaxLength
                && firstWord.StartsWith(phraseSqueezed, StringComparison.Ordinal))
            {
                return new WakeCandidate(WakeMatch.Full, startWord + 1, true, false, true, words[startWord]);
            }
        }

        return new WakeCandidate(WakeMatch.None, 0, false, false);
    }

    /// <summary>
    /// Finds a wake phrase after the start of the utterance (at any later word boundary) and returns the
    /// word index just past the LAST one, or -1. Used to drop ambient pre-wake text from an awake session's
    /// final transcript (and to skip over a repeated wake attempt). Applies the same fuzzy, attention-variant
    /// and lead-in rules as a start-of-utterance match; a prefix-family variant only counts when this session
    /// woke through that variant, so "reverse camera" is not mistaken for the wake "rev".
    /// </summary>
    private int FindEmbeddedWakeAfterWord(string[] words, bool familyWake, string variant)
    {
        var found = -1;
        for (var start = 1; start < words.Length; start++)
        {
            var match = MatchWake(words, start);
            if (match.Match != WakeMatch.Full) continue;
            if (match.PrefixFamily)
            {
                var allowed = familyWake
                    || (variant.Length > 0 && string.Equals(match.MatchedCompact, variant, StringComparison.Ordinal));
                if (!allowed) continue;
            }
            found = match.AfterWord; // keep the LAST occurrence: a later wake marks a retry boundary
        }

        return found;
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
        // A session primed awake from a wake-only final transcript waits a little longer for the first
        // command word before silence may end it; ordinary wake sessions have no pending grace.
        if (silenceElapsed && _caption.Length == 0 && _pendingCommandUntil is { } pendingUntil && nowUtc < pendingUntil)
            silenceElapsed = false;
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
        _pendingCommandUntil = null;
        return new HandsFreeAction(HandsFreeActionKind.Finish, reason, command, caption);
    }

    private HandsFreeAction UpdateAwakeText(string combined, DateTimeOffset nowUtc)
    {
        var words = SplitWords(combined);
        var wake = words.Length == 0 ? default : MatchWake(words, 0);
        var usableStartWake = wake.Match == WakeMatch.Full && IsUsableAwakeStartWake(wake);
        // While awake the wake prefix is stripped only when the snapshot still starts with it; repeated
        // leading wake words and later retry boundaries are stripped from the command text, and the stop
        // phrase is cut. A rolling snapshot like "rev play spotify rev play spotify" therefore yields
        // "play spotify" as the live caption/command too.
        var command = NormalizePostWakeCommand(words, usableStartWake ? wake.AfterWord : 0, _wakeIsPrefixFamily, _wakeVariant, out var stopped);
        if (stopped)
        {
            _caption = command;
            return Finish(StopPhraseReason);
        }

        _caption = command;
        if (_caption.Length > 0) _pendingCommandUntil = null;

        var timeout = EvaluateAwakeTimeout(nowUtc);
        if (timeout.Kind != HandsFreeActionKind.None) return timeout;

        return new HandsFreeAction(HandsFreeActionKind.None, string.Empty, null, _caption);
    }

    private bool IsUsableAwakeStartWake(WakeCandidate match)
    {
        if (match.Match != WakeMatch.Full) return false;
        if (!match.PrefixFamily) return true;
        if (_wakeIsPrefixFamily) return true;
        return _wakeVariant.Length > 0
            && string.Equals(match.MatchedCompact, _wakeVariant, StringComparison.Ordinal);
    }

    /// <summary>
    /// Skips repeated wake words immediately after a matched wake ("rev rev open", "Reverend Reverend open").
    /// Exact, fuzzy and lead-in-shaped repeats strip; a prefix-family repeat ("reverse" for "rev") only strips
    /// when the session's own wake was a prefix-family variant, so an exact "rev" wake followed by a command
    /// that starts with "reverse" keeps that word.
    /// </summary>
    private int SkipLeadingRepeatWakes(string[] words, int afterWord, bool familyWake, string variant)
    {
        while (afterWord < words.Length)
        {
            var match = MatchWake(words, afterWord);
            if (match.Match != WakeMatch.Full) break;
            if (match.PrefixFamily)
            {
                var allowed = familyWake
                    || (variant.Length > 0 && string.Equals(match.MatchedCompact, variant, StringComparison.Ordinal));
                if (!allowed) break;
            }
            afterWord = match.AfterWord;
        }

        return afterWord;
    }

    /// <summary>
    /// Finds the word index just past the LAST later standalone wake token inside command text: the user
    /// repeated the wake after an attempt ("rev play spotify rev play spotify"), so only text after the last
    /// retry boundary is the command. Only an exact wake spelling - the configured phrase or an exact
    /// attention-word alias such as "okay computer" for "hey computer" - or the session's own matched variant
    /// cuts here; a fuzzy near-homophone inside a command ("rev open red dead redemption") is left alone, and
    /// a trailing wake token with no text after it is not treated as a boundary.
    /// </summary>
    private int FindLastRetryBoundary(string[] words, string variant)
    {
        var found = -1;
        for (var start = 1; start < words.Length; start++)
        {
            var match = MatchWake(words, start);
            if (match.Match != WakeMatch.Full || match.AfterWord >= words.Length) continue;
            var allowed = IsExactWakeMatchSpelling(match)
                || (variant.Length > 0 && string.Equals(match.MatchedCompact, variant, StringComparison.Ordinal));
            if (!allowed) continue;
            if (match.AfterWord > found) found = match.AfterWord;
        }

        return found;
    }

    /// <summary>
    /// True when a full match is one of the exact wake spellings: the configured phrase or an exact
    /// attention-word alias ("okay computer" for "hey computer"). Fuzzy near-homophones and prefix-family
    /// look-alikes are not exact spellings.
    /// </summary>
    private bool IsExactWakeMatchSpelling(WakeCandidate match) =>
        match.Match == WakeMatch.Full
        && !match.Fuzzy
        && !match.PrefixFamily
        && _exactWakeSpellings.Contains(match.MatchedCompact);

    /// <summary>
    /// Builds the normalized post-wake command from <paramref name="words"/> starting at
    /// <paramref name="afterWord"/>: strips repeated leading wake words, cuts at the first stop phrase, and
    /// drops everything through the last later wake occurrence (retry boundary). Returns empty when there is
    /// no command; <paramref name="stoppedAtStopPhrase"/> reports whether a stop phrase cut the text.
    /// </summary>
    private string NormalizePostWakeCommand(string[] words, int afterWord, bool familyWake, string variant, out bool stoppedAtStopPhrase)
    {
        stoppedAtStopPhrase = false;
        afterWord = SkipLeadingRepeatWakes(words, afterWord, familyWake, variant);
        var text = JoinWords(words, afterWord);
        var stopIndex = FindStopIndex(text);
        if (stopIndex >= 0)
        {
            stoppedAtStopPhrase = true;
            text = text.Substring(0, stopIndex).Trim();
        }
        if (text.Length == 0) return string.Empty;

        var commandWords = SplitWords(text);
        var retryAfter = FindLastRetryBoundary(commandWords, variant);
        if (retryAfter > 0)
        {
            commandWords = SplitWords(JoinWords(commandWords, retryAfter));
            var againAfter = SkipLeadingRepeatWakes(commandWords, 0, familyWake, variant);
            text = CutToCommand(JoinWords(commandWords, againAfter));
        }

        // A trailing wake phrase with no text after it ("rev play spotify rev", "okay computer open chrome hi
        // computer") is a retry cue, not command text. Only an exact wake spelling (including an exact
        // attention-word alias) or the session's own matched variant is trimmed; fuzzy near-homophones and
        // prefix-family look-alikes are left alone.
        var trailingWords = SplitWords(text);
        var kept = trailingWords.Length;
        while (kept > 0)
        {
            if (IsWakeWordSpelling(trailingWords[kept - 1], variant))
            {
                kept--;
                continue;
            }

            var phraseStart = FindTrailingWakePhraseStart(trailingWords, kept, familyWake, variant);
            if (phraseStart < 0) break;
            kept = phraseStart;
        }

        if (kept != trailingWords.Length)
            text = kept == 0 ? string.Empty : string.Join(" ", trailingWords, 0, kept);

        return text.Trim();
    }

    /// <summary>
    /// Returns the start index of a whole wake phrase (configured spelling, exact attention-word alias or the
    /// session's matched variant) that ends exactly at <paramref name="kept"/> in <paramref name="words"/>, or
    /// -1. The latest such phrase wins, matching the retry-boundary rule.
    /// </summary>
    private int FindTrailingWakePhraseStart(string[] words, int kept, bool familyWake, string variant)
    {
        for (var start = kept - 1; start >= 0; start--)
        {
            var match = MatchWake(words, start);
            if (match.Match != WakeMatch.Full || match.AfterWord != kept) continue;
            if (match.PrefixFamily)
            {
                var allowed = familyWake
                    || (variant.Length > 0 && string.Equals(match.MatchedCompact, variant, StringComparison.Ordinal));
                if (!allowed) continue;
            }
            else if (!IsExactWakeMatchSpelling(match)
                     && !(variant.Length > 0 && string.Equals(match.MatchedCompact, variant, StringComparison.Ordinal)))
            {
                continue;
            }

            return start;
        }

        return -1;
    }

    private bool IsWakeWordSpelling(string word, string variant) =>
        string.Equals(word, _wakeCompact, StringComparison.Ordinal)
        || (variant.Length > 0 && string.Equals(word, variant, StringComparison.Ordinal));
}

/// <summary>
/// Pure text helpers shared by the hands-free wake matcher and the privacy-safe diagnostics: attention
/// lead-ins, fuzzy spelling tolerance and the edit-distance primitives. Nothing here logs or exposes
/// transcript text.
/// </summary>
internal static class HandsFreeWakeText
{
    /// <summary>Common attention words that may precede the wake phrase without being part of the command.</summary>
    public static readonly string[] LeadIns = { "hey", "okay", "ok", "hi", "hello", "um", "uh", "so" };

    /// <summary>
    /// Natural attention words that can open a wake phrase ("hey computer") or replace that opening word
    /// before the same core phrase ("okay computer", "hi computer"). Filler words ("um", "uh", "so") are
    /// lead-ins for other wakes but are not attention-word substitutes.
    /// </summary>
    public static readonly string[] AttentionWords = { "hey", "okay", "ok", "hi", "hello" };

    /// <summary>True when <paramref name="word"/> is one of <see cref="AttentionWords"/>.</summary>
    public static bool IsAttentionWord(string word) => Array.IndexOf(AttentionWords, word) >= 0;

    /// <summary>True when <paramref name="wake"/> starts with <paramref name="leadIn"/> as a whole word.</summary>
    public static bool WakeStartsWithLeadIn(string wake, string leadIn) =>
        wake == leadIn || wake.StartsWith(leadIn + " ", StringComparison.Ordinal);

    /// <summary>
    /// Maximum squeezed length of a prefix-family spelling for a short single-word wake (3-4 letters): the
    /// whole wake plus up to five extra letters ("rev" -> reverend/revrent/review). Zero disables it.
    /// </summary>
    public static int PrefixFamilyMaxLength(string wakeCompact) =>
        wakeCompact.Length is 3 or 4 ? wakeCompact.Length + 5 : 0;

    /// <summary>True when <paramref name="word"/> is a proper prefix of an attention lead-in ("h", "he", "hel", "o", "u").</summary>
    public static bool IsLeadInPrefix(string word)
    {
        foreach (var leadIn in LeadIns)
        {
            if (leadIn.Length > word.Length && leadIn.StartsWith(word, StringComparison.Ordinal)) return true;
        }

        return false;
    }

    /// <summary>
    /// Maximum edit distance tolerated for a wake phrase, measured on its space-free form: 1 for a short
    /// wake (3-5 letters), 2 for a longer one (6+), and none for wake phrases under three letters.
    /// </summary>
    public static int FuzzyTolerance(string wakeCompact) =>
        wakeCompact.Length >= 6 ? 2 : wakeCompact.Length >= 3 ? 1 : 0;

    /// <summary>Collapses runs of the same letter ("reff" -> "ref", "revv" -> "rev") so doubled-letter misses count as one edit.</summary>
    public static string Squeeze(string value)
    {
        if (value.Length < 2) return value;
        var builder = new StringBuilder(value.Length);
        var previous = '\0';
        foreach (var c in value)
        {
            if (c == previous) continue;
            builder.Append(c);
            previous = c;
        }

        return builder.ToString();
    }

    /// <summary>Levenshtein edit distance (substitute / insert / delete) between two short normalized strings.</summary>
    public static int EditDistance(string left, string right)
    {
        if (left.Length == 0) return right.Length;
        if (right.Length == 0) return left.Length;

        var previous = new int[right.Length + 1];
        var current = new int[right.Length + 1];
        for (var j = 0; j <= right.Length; j++) previous[j] = j;
        for (var i = 1; i <= left.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= right.Length; j++)
            {
                var cost = left[i - 1] == right[j - 1] ? 0 : 1;
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[right.Length];
    }
}
