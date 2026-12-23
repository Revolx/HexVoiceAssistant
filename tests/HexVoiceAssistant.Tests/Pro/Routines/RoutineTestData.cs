using HexVoiceAssistant;

namespace HexVoiceAssistant.Tests;

/// <summary>Points AppPaths.DataRoot at a private temp folder for one test and cleans it up afterwards.</summary>
internal sealed class RoutineTempData : IDisposable
{
    private readonly string? _previousDataRoot;

    public RoutineTempData()
    {
        _previousDataRoot = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        Root = Path.Combine(Path.GetTempPath(), "hexvoice-routines-test-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", Root);
    }

    public string Root { get; }

    public string FilePath => Path.Combine(Root, "routines.json");

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", _previousDataRoot);
        try
        {
            if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
        }
        catch
        {
            // Temp cleanup is best effort; the test result is already decided.
        }
    }
}

internal static class RoutineFixtures
{
    public static VoiceRoutine Focus() => new(
        "Focus mode",
        new[] { "focus mode", "deep work" },
        new[] { "set volume to 30", "open notepad", "lock" });

    public static VoiceRoutine WindDown() => new(
        "Wind down",
        new[] { "wind down", "bedtime" },
        new[] { "set volume to 10", "lock" });

    public static VoiceRoutine[] Sample() => new[] { Focus(), WindDown() };

    public static VoiceRoutine Valid(string name = "Focus mode", string[]? phrases = null, string[]? steps = null) =>
        new(name, phrases ?? new[] { "focus mode" }, steps ?? new[] { "lock" });

    public static string[] Phrases(int count) => Enumerable.Range(1, count).Select(i => "trigger " + i).ToArray();

    public static string[] Steps(int count) => Enumerable.Repeat("lock", count).ToArray();
}
