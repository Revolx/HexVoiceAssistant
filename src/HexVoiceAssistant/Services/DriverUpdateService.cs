using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace HexVoiceAssistant;

/// <summary>One available driver update reported by Windows Update (title plus parsed version/date/class/provider).</summary>
internal sealed record DriverUpdateItem(string Title, string Version, string DateText, string ClassName, string Provider);

/// <summary>Result of a Windows Update driver search: status sentence, optional items, Success=false for errors.</summary>
internal sealed record DriverUpdateCheckResult(bool Success, string StatusText, IReadOnlyList<DriverUpdateItem> Items);

/// <summary>Test seam over the (slow, side-effect-free) Windows Update driver search.</summary>
internal interface IDriverUpdateChecker
{
    Task<DriverUpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Read-only Windows Update Agent driver check (Microsoft.Update.Session -> CreateUpdateSearcher -> ServerSelection=2 ->
/// Search("IsInstalled=0 and Type='Driver'")). Never installs or downloads anything. Runs off the UI thread; fake
/// implementations selected by HEXVOICE_E2E_DRIVER_CHECK_FAKE keep harnesses away from the ~10-20 s WUA query.
/// </summary>
internal static class DriverUpdateService
{
    public const string FakeEnvVar = "HEXVOICE_E2E_DRIVER_CHECK_FAKE";
    public const string SearchQuery = "IsInstalled=0 and Type='Driver'";
    public const string NoUpdatesMessage = "No driver updates offered by Windows Update.";
    private static readonly Regex VersionRegex = new(@"(?<![\d.])(\d+(?:\.\d+){2,})(?![\d.])", RegexOptions.Compiled);

    public static DriverUpdateCheckResult Empty() => new(true, NoUpdatesMessage, Array.Empty<DriverUpdateItem>());

    public static DriverUpdateCheckResult Available(IReadOnlyList<DriverUpdateItem> items)
    {
        if (items is null || items.Count == 0) return Empty();
        var count = items.Count;
        var status = "Windows Update offers " + count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " driver update." : " driver updates.");
        return new DriverUpdateCheckResult(true, status, items);
    }

    /// <summary>Failure wording: honest reason plus the manual route, always ending with "Open Windows Update to check manually."</summary>
    public static DriverUpdateCheckResult Failed(string? detail)
    {
        var reason = (detail ?? string.Empty).Trim().TrimEnd('.');
        if (reason.Length == 0) reason = "Windows Update returned an error";
        if (reason.Length > 160) reason = reason[..159] + "\u2026";
        return new DriverUpdateCheckResult(false, "Couldn't check Windows Update: " + reason + ". Open Windows Update to check manually.", Array.Empty<DriverUpdateItem>());
    }

    /// <summary>Regex-parsed version from a Windows Update title ("... - Display - 32.0.16.2000" -> "32.0.16.2000").</summary>
    public static string ExtractVersion(string? title)
    {
        var text = title ?? string.Empty;
        var matches = VersionRegex.Matches(text);
        return matches.Count == 0 ? string.Empty : matches[matches.Count - 1].Groups[1].Value;
    }

    /// <summary>Plain text shown in the dialog results row and copied by Copy details: status plus readable update lines.</summary>
    public static string FormatResultText(DriverUpdateCheckResult? result)
    {
        if (result is null) return "Not checked yet.";
        if (result.Items is null || result.Items.Count == 0) return result.StatusText;
        var lines = new List<string> { result.StatusText };
        foreach (var item in result.Items) lines.Add(FormatItemLine(item));
        return string.Join("\n", lines);
    }

    public static string FormatItemLine(DriverUpdateItem item)
    {
        var parts = new List<string>(4);
        if (!string.IsNullOrWhiteSpace(item.Version)) parts.Add("version " + item.Version.Trim());
        if (!string.IsNullOrWhiteSpace(item.DateText)) parts.Add(item.DateText.Trim());
        if (!string.IsNullOrWhiteSpace(item.ClassName)) parts.Add(item.ClassName.Trim());
        if (!string.IsNullOrWhiteSpace(item.Provider)) parts.Add(item.Provider.Trim());
        var title = string.IsNullOrWhiteSpace(item.Title) ? "Driver update" : item.Title.Trim();
        return parts.Count == 0 ? "• " + title : "• " + title + " — " + string.Join(" · ", parts);
    }

    public static IReadOnlyList<DriverUpdateItem> SampleFakeItems { get; } = new[]
    {
        new DriverUpdateItem("NVIDIA - Display - 32.0.16.2000", "32.0.16.2000", "12 November 2026", "Display", "NVIDIA"),
        new DriverUpdateItem("Intel Corporation - Display - 32.0.101.7600", "32.0.101.7600", "3 December 2026", "Display", "Intel Corporation"),
    };

    private static int _fakeSequenceIndex;

    /// <summary>
    /// Chooses the fake checker when HEXVOICE_E2E_DRIVER_CHECK_FAKE is set (sample/empty/error/slow...); real WUA otherwise.
    /// A comma/semicolon-separated list ("slow,error,empty,sample") is consumed one token per dialog, so a harness can
    /// exercise several fake outcomes in one app run.
    /// </summary>
    public static IDriverUpdateChecker CreateFromEnvironment()
    {
        var fake = Environment.GetEnvironmentVariable(FakeEnvVar);
        if (!string.IsNullOrWhiteSpace(fake))
        {
            var tokens = fake.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0) return new FakeDriverUpdateChecker(fake);
            var index = Math.Abs(Interlocked.Increment(ref _fakeSequenceIndex) - 1) % tokens.Length;
            // "slow" waits long enough for a UI harness to observe the Checking… state through UIA (which is slow here).
            return new FakeDriverUpdateChecker(tokens[index].Trim(), slowDelayMs: 6000);
        }
        return new WindowsUpdateDriverChecker();
    }

    /// <summary>Explicit fake for unit tests; spec: sample (default), empty, error, slow, slowempty, slowerror.</summary>
    public static IDriverUpdateChecker CreateFake(string spec, int slowDelayMs = 900) => new FakeDriverUpdateChecker(spec, slowDelayMs);
}

/// <summary>Real WUA driver search through late-bound COM. No install/download calls; failures become a clear message.</summary>
internal sealed class WindowsUpdateDriverChecker : IDriverUpdateChecker
{
    public Task<DriverUpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => Check(cancellationToken), cancellationToken);

    private static DriverUpdateCheckResult Check(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
            if (sessionType is null) return DriverUpdateService.Failed("Windows Update isn't available on this PC");
            dynamic session = Activator.CreateInstance(sessionType)!;
            dynamic searcher = session.CreateUpdateSearcher();
            searcher.ServerSelection = 2; // Windows Update (not Microsoft Update / WSUS)
            cancellationToken.ThrowIfCancellationRequested();
            dynamic result = searcher.Search(DriverUpdateService.SearchQuery);
            cancellationToken.ThrowIfCancellationRequested();
            dynamic updates = result.Updates;
            int count = (int)updates.Count;
            var items = new List<DriverUpdateItem>();
            for (var i = 0; i < count; i++)
            {
                try
                {
                    dynamic update = updates.Item(i);
                    var title = Safe(() => (string)update.Title, "Driver update");
                    var version = Safe(() => (string)update.DriverVersion, string.Empty);
                    if (string.IsNullOrWhiteSpace(version)) version = DriverUpdateService.ExtractVersion(title);
                    var dateTime = Safe(() => (DateTime)update.DriverVerDate, default);
                    var dateText = dateTime == default ? string.Empty : dateTime.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
                    var className = Safe(() => (string)update.DriverClass, string.Empty);
                    var provider = Safe(() => (string)update.DriverProvider, string.Empty);
                    items.Add(new DriverUpdateItem(title, version, dateText, className, provider));
                }
                catch { }
            }
            return items.Count == 0 ? DriverUpdateService.Empty() : DriverUpdateService.Available(items);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return DriverUpdateService.Failed(Describe(ex));
        }
    }

    private static T Safe<T>(Func<T> getter, T fallback)
    {
        try { return getter(); } catch { return fallback; }
    }

    private static string Describe(Exception ex)
    {
        var message = (ex.Message ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (message.Length == 0)
        {
            var code = ex is COMException ? "0x" + ex.HResult.ToString("X8", CultureInfo.InvariantCulture) : "unknown error";
            return "Windows Update returned an error (" + code + ")";
        }
        return message;
    }
}

/// <summary>Deterministic fake checker for unit tests and the quiet harness (never touches Windows Update).</summary>
internal sealed class FakeDriverUpdateChecker : IDriverUpdateChecker
{
    private readonly string _spec;
    private readonly int _delayMs;

    public FakeDriverUpdateChecker(string? spec, int slowDelayMs = 900)
    {
        _spec = (spec ?? string.Empty).Trim().ToLowerInvariant();
        _delayMs = _spec.StartsWith("slow", StringComparison.Ordinal) ? Math.Max(0, slowDelayMs) : 0;
    }

    public async Task<DriverUpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        if (_delayMs > 0) await Task.Delay(_delayMs, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (_spec is "error" or "slowerror") return DriverUpdateService.Failed("the Windows Update service is unavailable");
        if (_spec is "empty" or "slowempty") return DriverUpdateService.Empty();
        return DriverUpdateService.Available(DriverUpdateService.SampleFakeItems);
    }
}
