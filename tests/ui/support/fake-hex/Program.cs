using System.Text;
using System.Text.Json;

// Fake Hex CLI used only by the isolated HexVoiceAssistant hands-free E2E harness.
// It never talks to a real Hex installation; it records every invocation and returns
// deterministic results for the commands the app uses during startup and PTT.
var logPath = Environment.GetEnvironmentVariable("HEX_E2E_CLI_LOG");
if (string.IsNullOrWhiteSpace(logPath))
    logPath = Path.Combine(AppContext.BaseDirectory, "cli-calls.jsonl");

var cliArgs = Environment.GetCommandLineArgs().Skip(1).ToArray();
var entry = new
{
    timeUtc = DateTimeOffset.UtcNow.ToString("O"),
    pid = Environment.ProcessId,
    args = cliArgs,
    cwd = Environment.CurrentDirectory,
};
try
{
    Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
    var line = JsonSerializer.Serialize(entry) + Environment.NewLine;
    for (var attempt = 0; attempt < 20; attempt++)
    {
        try
        {
            using var stream = new FileStream(logPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            var bytes = Encoding.UTF8.GetBytes(line);
            stream.Write(bytes, 0, bytes.Length);
            break;
        }
        catch (IOException) when (attempt < 19)
        {
            Thread.Sleep(25);
        }
    }
}
catch
{
    // Never let test logging break the fake CLI.
}

var command = cliArgs.Length > 0 ? cliArgs[0].ToLowerInvariant() : "";
var wantsJson = cliArgs.Any(a => a.Equals("--json", StringComparison.OrdinalIgnoreCase) || a.Equals("-j", StringComparison.OrdinalIgnoreCase));

switch (command)
{
    case "status":
        if (wantsJson) Console.WriteLine("{\"running\":true,\"ready\":true,\"state\":\"ready\"}");
        else Console.WriteLine("Hex is running and ready (fake E2E CLI).");
        return 0;
    case "start":
        Console.WriteLine("Hex started (fake E2E CLI).");
        return 0;
    case "dictation":
        var sub = cliArgs.Length > 1 ? cliArgs[1].ToLowerInvariant() : "";
        if (sub == "stop")
        {
            if (cliArgs.Any(a => a.Equals("--print", StringComparison.OrdinalIgnoreCase)))
                Console.WriteLine(Environment.GetEnvironmentVariable("HEX_E2E_DICTATION_TEXT") ?? "fake dictation transcript");
            else
                Console.WriteLine("dictation stopped");
            return 0;
        }
        if (sub == "start") { Console.WriteLine("dictation started (fake E2E CLI)."); return 0; }
        if (sub == "cancel") { Console.WriteLine("dictation cancelled (fake E2E CLI)."); return 0; }
        Console.WriteLine("dictation " + string.Join(" ", cliArgs.Skip(1)) + " (fake E2E CLI).");
        return 0;
    case "devices":
        {
            var devices = (Environment.GetEnvironmentVariable("HEX_E2E_DEVICES") ?? "Fake USB Microphone\nFake Headset Microphone")
                .Split(new[] { "\r\n", "\n", "\r", ";" }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var device in devices) Console.WriteLine(device);
            return 0;
        }
    case "settings":
        {
            var settingsSub = cliArgs.Length > 1 ? cliArgs[1].ToLowerInvariant() : "";
            var statePath = Environment.GetEnvironmentVariable("HEX_E2E_SETTINGS_STATE");
            if (string.IsNullOrWhiteSpace(statePath)) statePath = Path.Combine(AppContext.BaseDirectory, "fake-settings-state.json");
            var defaults = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            {
                ["microphone"] = null,
                ["dictation_hotkey"] = "left-option",
                ["raw_dictation_hotkey"] = null,
                ["second_dictation_hotkey"] = null,
                ["terminal_paste_hotkey"] = null,
                ["paste_last_hotkey"] = "control+option+v",
            };
            var state = new Dictionary<string, string?>(defaults, StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(statePath))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(statePath));
                    if (doc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var property in doc.RootElement.EnumerateObject())
                        {
                            if (!state.ContainsKey(property.Name)) continue;
                            state[property.Name] = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
                        }
                    }
                }
            }
            catch { }
            void Persist()
            {
                var directory = Path.GetDirectoryName(statePath);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(statePath, JsonSerializer.Serialize(new Dictionary<string, string?>(state, StringComparer.OrdinalIgnoreCase)));
            }
            if (settingsSub == "get")
            {
                if (string.Equals(Environment.GetEnvironmentVariable("HEX_E2E_FAIL_SETTINGS_GET"), "1", StringComparison.Ordinal))
                {
                    Console.Error.WriteLine("fake hex: settings get refused (simulated)");
                    return 1;
                }
                var key = cliArgs.Length > 2 ? cliArgs[2] : "";
                if (!state.ContainsKey(key))
                {
                    Console.Error.WriteLine("fake hex: unsupported setting " + key);
                    return 1;
                }
                var current = state[key];
                if (wantsJson)
                {
                    var valueJson = current is null ? "null" : JsonSerializer.Serialize(current);
                    Console.WriteLine("{\"version\":6,\"status\":\"settings\",\"settings\":[{\"key\":" + JsonSerializer.Serialize(key) + ",\"value\":" + valueJson + ",\"kind\":\"text\",\"writable\":true,\"available\":true}]}");
                }
                else
                {
                    Console.WriteLine(string.IsNullOrWhiteSpace(current) ? "none" : current);
                }
                return 0;
            }
            if (settingsSub == "apply")
            {
                if (string.Equals(Environment.GetEnvironmentVariable("HEX_E2E_FAIL_SETTINGS_APPLY"), "1", StringComparison.Ordinal))
                {
                    Console.Error.WriteLine("fake hex: settings apply refused (simulated)");
                    return 1;
                }
                var file = cliArgs.Length > 2 ? cliArgs[2] : "";
                if (string.IsNullOrWhiteSpace(file) || !File.Exists(file))
                {
                    Console.Error.WriteLine("fake hex: settings apply needs a JSON file");
                    return 2;
                }
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    if (doc.RootElement.ValueKind != JsonValueKind.Object) { Console.Error.WriteLine("fake hex: settings apply needs a JSON object"); return 1; }
                    foreach (var property in doc.RootElement.EnumerateObject())
                    {
                        if (!state.ContainsKey(property.Name)) continue;
                        state[property.Name] = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
                    }
                    Persist();
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("fake hex: settings apply failed: " + ex.Message);
                    return 1;
                }
                Console.WriteLine("{\"version\":6,\"status\":\"ok\"}");
                return 0;
            }
            if (settingsSub == "set")
            {
                var key = cliArgs.Length > 2 ? cliArgs[2] : "";
                var value = cliArgs.Length > 3 ? cliArgs[3] : "";
                if (!state.ContainsKey(key))
                {
                    Console.Error.WriteLine("fake hex: unsupported setting " + key);
                    return 1;
                }
                state[key] = string.Equals(value, "none", StringComparison.OrdinalIgnoreCase) || value.Length == 0 ? null : value;
                Persist();
                Console.WriteLine(wantsJson ? "{\"version\":6,\"status\":\"ok\"}" : "ok");
                return 0;
            }
            Console.Error.WriteLine("fake hex: unsupported settings subcommand");
            return 1;
        }
    case "version":
    case "--version":
        Console.WriteLine("hex 0.0.0-e2e");
        return 0;
    default:
        // Permissive for unexpected startup probes; the harness reports unexpected invocations.
        Console.WriteLine("fake hex: " + string.Join(" ", cliArgs));
        return 0;
}