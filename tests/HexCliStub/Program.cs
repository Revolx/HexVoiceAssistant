using System.Text;
using System.Text.Json;

// Minimal stand-in for the hex CLI used by unit tests for the shortcut guard, Hex's separate dictation
// shortcut and the hands-free dictation handoff. It implements settings get/apply plus dictation
// start/stop/cancel and status --json against a JSON state file named by HEXVOICE_TEST_CLI_STATE.
// Set HEXVOICE_TEST_CLI_FAIL_APPLY=1 to make settings apply fail, or HEXVOICE_TEST_CLI_FAIL_GET=1 to make
// settings get fail (Hex unavailable). Every call is appended to HEXVOICE_TEST_CLI_LOG when set. It never
// talks to a real Hex installation.

var cliArgs = Environment.GetCommandLineArgs().Skip(1).ToArray();
var statePath = Environment.GetEnvironmentVariable("HEXVOICE_TEST_CLI_STATE");
if (string.IsNullOrWhiteSpace(statePath))
{
    Console.Error.WriteLine("HexCliStub: HEXVOICE_TEST_CLI_STATE is not set");
    return 2;
}

var logPath = Environment.GetEnvironmentVariable("HEXVOICE_TEST_CLI_LOG");
if (!string.IsNullOrWhiteSpace(logPath))
{
    try
    {
        File.AppendAllText(logPath, string.Join(" ", cliArgs) + Environment.NewLine);
    }
    catch
    {
    }
}

if (cliArgs.Length == 0) { Console.Error.WriteLine("HexCliStub: no command"); return 2; }

var state = new Dictionary<string, string?>(StringComparer.Ordinal);
try
{
    if (File.Exists(statePath))
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(statePath));
        if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in doc.RootElement.EnumerateObject())
                state[property.Name] = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
        }
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine("HexCliStub: unreadable state: " + ex.Message);
    return 2;
}

void Save()
{
    var directory = Path.GetDirectoryName(statePath);
    if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
    File.WriteAllText(statePath, JsonSerializer.Serialize(state));
}

var command = cliArgs[0].ToLowerInvariant();
if (command == "status")
{
    // Simulate Hex finishing transcription a couple of status polls after dictation stop.
    if (state.TryGetValue("idle_after_polls", out var remainingRaw) && int.TryParse(remainingRaw, out var remaining))
    {
        remaining--;
        if (remaining <= 0)
        {
            state["capture_state"] = "idle";
            state["pending_jobs"] = "0";
            state.Remove("idle_after_polls");
        }
        else
        {
            state["idle_after_polls"] = remaining.ToString();
        }
        Save();
    }
    var captureState = state.TryGetValue("capture_state", out var cs) && !string.IsNullOrWhiteSpace(cs) ? cs : "idle";
    var pending = state.TryGetValue("pending_jobs", out var pj) && int.TryParse(pj, out var pn) ? pn : 0;
    Console.WriteLine("{\"version\":6,\"status\":\"status\",\"capture\":{\"state\":" + JsonSerializer.Serialize(captureState) + ",\"recording\":null,\"pending_jobs\":" + pending + "}}");
    return 0;
}
if (command == "dictation")
{
    var action = cliArgs.Length > 1 ? cliArgs[1].ToLowerInvariant() : "";
    if (action == "start")
    {
        state["capture_state"] = "recording";
        state["pending_jobs"] = "0";
        state.Remove("idle_after_polls");
        Save();
        Console.WriteLine("{\"version\":6,\"status\":\"done\"}");
        return 0;
    }
    if (action == "stop")
    {
        state["capture_state"] = "transcribing";
        state["pending_jobs"] = "1";
        state["idle_after_polls"] = "2";
        Save();
        Console.WriteLine("{\"version\":6,\"status\":\"done\"}");
        return 0;
    }
    if (action == "cancel")
    {
        state["capture_state"] = "idle";
        state["pending_jobs"] = "0";
        state.Remove("idle_after_polls");
        Save();
        Console.WriteLine("{\"version\":6,\"status\":\"done\"}");
        return 0;
    }
    Console.Error.WriteLine("HexCliStub: unsupported dictation action " + action);
    return 2;
}
if (command != "settings")
{
    Console.Error.WriteLine("HexCliStub: unsupported command " + command);
    return 2;
}
var sub = cliArgs.Length > 1 ? cliArgs[1].ToLowerInvariant() : "";
if (sub == "get")
{
    if (string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_TEST_CLI_FAIL_GET"), "1", StringComparison.Ordinal))
    {
        Console.Error.WriteLine("HexCliStub: settings get failed (simulated)");
        return 1;
    }
    var key = cliArgs.Length > 2 ? cliArgs[2] : "";
    if (!state.TryGetValue(key, out var value))
    {
        if (key == "dictation_hotkey")
        {
            Console.Error.WriteLine("HexCliStub: dictation_hotkey missing from state");
            return 1;
        }
        value = null;
    }
    var valueJson = value is null ? "null" : JsonSerializer.Serialize(value);
    Console.WriteLine("{\"version\":6,\"status\":\"settings\",\"settings\":[{\"key\":" + JsonSerializer.Serialize(key) + ",\"value\":" + valueJson + ",\"kind\":\"shortcut\",\"writable\":true,\"available\":true}]}");
    return 0;
}
if (sub == "apply")
{
    if (string.Equals(Environment.GetEnvironmentVariable("HEXVOICE_TEST_CLI_FAIL_APPLY"), "1", StringComparison.Ordinal))
    {
        Console.Error.WriteLine("HexCliStub: shortcut refused (simulated)");
        return 1;
    }
    var file = cliArgs.Length > 2 ? cliArgs[2] : "";
    if (string.IsNullOrWhiteSpace(file) || !File.Exists(file))
    {
        Console.Error.WriteLine("HexCliStub: settings apply needs a JSON file");
        return 2;
    }
    try
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
        {
            Console.Error.WriteLine("HexCliStub: settings apply needs a JSON object");
            return 1;
        }
        foreach (var property in doc.RootElement.EnumerateObject())
        {
            if (!state.ContainsKey(property.Name)) continue;
            state[property.Name] = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
        }
        Save();
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("HexCliStub: settings apply failed: " + ex.Message);
        return 1;
    }
    Console.WriteLine("{\"version\":6,\"status\":\"ok\"}");
    return 0;
}
Console.Error.WriteLine("HexCliStub: unsupported settings subcommand " + sub);
return 2;
