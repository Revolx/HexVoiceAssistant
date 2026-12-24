namespace HexVoiceAssistant;

/// <summary>
/// In-memory OP Auto Clicker stand-in for the UI harness and unit tests. Seeded from
/// HEXVOICE_E2E_SMART_OP_VALUES, then owned by the app process so reads/writes round-trip exactly like the real
/// adapter. Inert unless that environment variable is set; never touches Win32 or a real OP Auto Clicker.
/// Specification: "click_interval_ms=200;random_offset_ms=40;repeat_count=1;cursor_x=0;cursor_y=0;mouse_button=Left;click_type=Single".
/// </summary>
public sealed class FakeOpAutoClickerAdapter : ISmartAppAdapter
{
    public const string DefaultSeed = "click_interval_ms=100;random_offset_ms=0;repeat_count=1;cursor_x=0;cursor_y=0;mouse_button=Left;click_type=Single";

    private readonly Dictionary<string, string> _values;
    private bool _closed;

    public FakeOpAutoClickerAdapter(string? seed = null)
    {
        _values = Seed(seed);
    }

    public string AppId => SmartActionCatalog.OpAutoClickerAppId;

    /// <summary>True unless the harness seeded this fake as closed (HEXVOICE_E2E_SMART_OP_CLOSED=1).</summary>
    public bool IsRunning => !_closed;

    /// <summary>Harness seam: pretends the app opens (used by the fake launch path) so the launch-first flow is testable.</summary>
    public void MarkOpen() => _closed = false;

    /// <summary>Harness seam: pretends the app is not open until a launch happens.</summary>
    public void MarkClosed() => _closed = true;

    /// <summary>Parses an environment-style seed tolerantly: unknown keys/tokens and invalid values are ignored (defaults stay).</summary>
    public static FakeOpAutoClickerAdapter Parse(string? spec) => new(spec);

    /// <summary>Copy of the current in-memory values (canonical), for tests and diagnostics.</summary>
    public IReadOnlyDictionary<string, string> Snapshot => new Dictionary<string, string>(_values, StringComparer.Ordinal);

    public SmartSettingReadResult Read(string settingId)
    {
        var definition = SmartActionCatalog.GetSetting(AppId, settingId);
        if (definition is null) return SmartSettingReadResult.Failure("That OP Auto Clicker setting isn't supported by app actions.");
        if (_closed) return SmartSettingReadResult.Failure(SmartActionLaunch.OpNotOpenMessage);
        if (!_values.TryGetValue(settingId, out var value))
            return SmartSettingReadResult.Failure("The OP Auto Clicker test seam has no value for " + definition.DisplayName + ".");
        return SmartSettingReadResult.Success(value);
    }

    public SmartSettingApplyResult Apply(string settingId, string value)
    {
        var definition = SmartActionCatalog.GetSetting(AppId, settingId);
        if (definition is null) return SmartSettingApplyResult.Failure("That OP Auto Clicker setting isn't supported by app actions.");
        if (_closed) return SmartSettingApplyResult.Failure(SmartActionLaunch.OpNotOpenMessage);
        if (!SmartActionValues.IsValidCanonical(definition, value))
            return SmartSettingApplyResult.Failure("App actions won't write an invalid value for " + definition.DisplayName + ".");
        _values[settingId] = value;
        return SmartSettingApplyResult.Success();
    }

    private static Dictionary<string, string> Seed(string? spec)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in ParsePairs(DefaultSeed)) values[key] = value;
        foreach (var (key, value) in ParsePairs(spec)) values[key] = value;
        return values;
    }

    private static IEnumerable<(string Key, string Canonical)> ParsePairs(string? spec)
    {
        if (string.IsNullOrWhiteSpace(spec)) yield break;
        foreach (var part in spec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var equals = part.IndexOf('=');
            if (equals <= 0) continue;
            var key = part.Substring(0, equals).Trim();
            var raw = part.Substring(equals + 1).Trim();
            var definition = SmartActionCatalog.GetSetting(SmartActionCatalog.OpAutoClickerAppId, key);
            if (definition is null) continue;
            if (!SmartActionValues.TryParse(definition, raw, out var canonical, out _)) continue;
            yield return (key, canonical);
        }
    }
}
