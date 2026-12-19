using System.Text;
using System.Text.Json;

// Harmless mapped application target for the hands-free E2E harness.
// It only appends a marker record; it never launches, focuses, or closes user apps.
var markerPath = Environment.GetEnvironmentVariable("HEX_E2E_MARKER");
if (string.IsNullOrWhiteSpace(markerPath))
    markerPath = Path.Combine(AppContext.BaseDirectory, "marker.jsonl");
var entry = new
{
    timeUtc = DateTimeOffset.UtcNow.ToString("O"),
    pid = Environment.ProcessId,
    args = Environment.GetCommandLineArgs().Skip(1).ToArray(),
    commandLine = Environment.CommandLine,
};
Directory.CreateDirectory(Path.GetDirectoryName(markerPath)!);
for (var attempt = 0; attempt < 20; attempt++)
{
    try
    {
        using var stream = new FileStream(markerPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(entry) + Environment.NewLine);
        stream.Write(bytes, 0, bytes.Length);
        break;
    }
    catch (IOException) when (attempt < 19)
    {
        Thread.Sleep(25);
    }
}
return 0;
