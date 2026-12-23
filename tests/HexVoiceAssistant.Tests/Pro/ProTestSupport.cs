using System.Runtime.ExceptionServices;
using System.Text;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Isolated HEXVOICE_DATA_ROOT for a single test. Restores the previous value and removes the temp folder
/// on dispose. Tests using it join SettingsStoreCollection so the process-wide override never overlaps.
/// </summary>
internal sealed class TempDataRoot : IDisposable
{
    private readonly string? _previousDataRoot;

    public string Root { get; }

    public TempDataRoot()
    {
        Root = Path.Combine(Path.GetTempPath(), "hexvoice-profiles-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        _previousDataRoot = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", Root);
    }

    public string PathFor(string fileName) => Path.Combine(Root, fileName);

    public void Write(string fileName, string content) => File.WriteAllText(PathFor(fileName), content, new UTF8Encoding(false));

    public string Read(string fileName) => File.ReadAllText(PathFor(fileName));

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", _previousDataRoot);
        try { Directory.Delete(Root, recursive: true); } catch { }
    }
}

/// <summary>Sets an environment variable for the lifetime of the scope and restores it afterwards.</summary>
internal sealed class EnvVarScope : IDisposable
{
    private readonly string _name;
    private readonly string? _previous;

    public EnvVarScope(string name, string? value)
    {
        _name = name;
        _previous = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }

    public void Dispose() => Environment.SetEnvironmentVariable(_name, _previous);
}

/// <summary>Runs a WinForms test body on a dedicated STA thread and rethrows any failure on the test thread.</summary>
internal static class StaThreadRunner
{
    public static void Run(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}

internal static class ProTestData
{
    public const string SampleApplicationsJson = """
        {
          "applications": {
            "Chrome": "chrome",
            "Discord": "discord",
            "Notepad": "notepad"
          },
          "aliases": {
            "Chrome": ["google chrome", "browser"],
            "Discord": ["discord app"]
          },
          "processes": {
            "Chrome": ["chrome"],
            "Discord": ["discord"]
          }
        }
        """;

    public const string OtherApplicationsJson = """
        {
          "applications": {
            "Steam": "steam",
            "Calculator": "calc"
          },
          "aliases": {
            "Steam": ["gaming"]
          },
          "processes": {
            "Steam": ["steam"]
          }
        }
        """;

    public const string MinimalApplicationsJson = """
        {"applications":{"Notepad":"notepad"},"aliases":{},"processes":{}}
        """;

    public const string DefaultSavedAtUtc = "2026-12-20T01:02:03+00:00";

    /// <summary>A command-profiles.json document containing one profile with the supplied snapshot pieces.</summary>
    public static string ProfilesJsonWithOneProfile(string name, string applicationsJson, string savedAtUtc = DefaultSavedAtUtc)
    {
        var applications = string.IsNullOrEmpty(applicationsJson) ? "{}" : applicationsJson;
        return "{\"schemaVersion\":1,\"profiles\":[{\"name\":" + JsonEscape(name) + ",\"savedAtUtc\":\"" + savedAtUtc +
            "\",\"applications\":" + applications + ",\"aliases\":{},\"processes\":{}}]}";
    }

    public static string ProfilesJsonWithCount(int count)
    {
        var items = new List<string>();
        for (var i = 1; i <= count; i++)
            items.Add("{\"name\":\"P" + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + "\",\"savedAtUtc\":\"" + DefaultSavedAtUtc + "\",\"applications\":{\"Notepad\":\"notepad\"},\"aliases\":{},\"processes\":{}}");
        return "{\"schemaVersion\":1,\"profiles\":[" + string.Join(",", items) + "]}";
    }

    /// <summary>Builds a schema-v1 backup envelope around raw JSON fragments.</summary>
    public static string Envelope(
        string? applications = null,
        string? profiles = null,
        string? routines = null,
        string? alerts = null)
    {
        var apps = applications ?? MinimalApplicationsJson;
        var profilesValue = profiles is null ? "null" : (profiles.Length == 0 ? "{}" : profiles);
        var routinesValue = routines is null ? "null" : (routines.Length == 0 ? "{}" : routines);
        var alertsValue = alerts is null ? "null" : (alerts.Length == 0 ? "{}" : alerts);
        return "{\"format\":\"hexvoice-backup\",\"version\":1,\"exportedAtUtc\":\"" + DefaultSavedAtUtc +
            "\",\"appVersion\":\"9.9.9-test\",\"files\":{\"applications\":" + apps +
            ",\"profiles\":" + profilesValue + ",\"routines\":" + routinesValue + ",\"alerts\":" + alertsValue + "}}";
    }

    private static string JsonEscape(string value) => System.Text.Json.JsonSerializer.Serialize(value);
}
