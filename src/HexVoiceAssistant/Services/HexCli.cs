using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace HexVoiceAssistant;

public sealed class HexCliException : Exception
{
    public HexCliException(string message) : base(message) { }
    public HexCliException(string message, Exception innerException) : base(message, innerException) { }
}

public sealed record HexRunResult(int ExitCode, string StandardOutput, string StandardError, bool TimedOut)
{
    public string CombinedOutput
    {
        get
        {
            if (StandardOutput.Length > 0 && StandardError.Length > 0) return StandardOutput + Environment.NewLine + StandardError;
            return StandardOutput.Length > 0 ? StandardOutput : StandardError;
        }
    }
}

public sealed class HexCli
{
    public string ExecutablePath { get; }

    internal HexCli(string executablePath)
    {
        ExecutablePath = executablePath;
    }

    public static HexCli? Locate()
    {
        var overridden = Environment.GetEnvironmentVariable("HEXVOICE_HEX_PATH");
        if (!string.IsNullOrWhiteSpace(overridden) && File.Exists(overridden)) return new HexCli(overridden);

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrEmpty(appData))
        {
            var candidate = Path.Combine(appData, "hex", "bin", "hex.com");
            if (File.Exists(candidate)) return new HexCli(candidate);
        }

        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var entry in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var directory = entry.Trim('"');
            if (directory.Length == 0) continue;
            foreach (var name in new[] { "hex.com", "hex.exe" })
            {
                string candidate;
                try
                {
                    candidate = Path.Combine(directory, name);
                }
                catch (ArgumentException)
                {
                    continue;
                }
                if (File.Exists(candidate)) return new HexCli(candidate);
            }
        }
        return null;
    }

    public async Task<HexRunResult> RunAsync(IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var startInfo = new ProcessStartInfo
        {
            FileName = ExecutablePath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(ExecutablePath) ?? Environment.CurrentDirectory,
        };
        foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start()) throw new HexCliException("Hex did not start.");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            throw new HexCliException($"Could not start Hex at {ExecutablePath}: {ex.Message}", ex);
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();

        var timedOut = false;
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            timedOut = true;
            Kill(process);
            try { await process.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
            catch (Exception ex) when (ex is TimeoutException or InvalidOperationException or Win32Exception) { }
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            throw;
        }

        var stdout = await ReadRemainingAsync(stdoutTask).ConfigureAwait(false);
        var stderr = await ReadRemainingAsync(stderrTask).ConfigureAwait(false);
        var exitCode = -1;
        if (!timedOut)
        {
            try { exitCode = process.ExitCode; }
            catch (InvalidOperationException) { }
        }
        return new HexRunResult(exitCode, stdout.Trim(), stderr.Trim(), timedOut);
    }

    private static async Task<string> ReadRemainingAsync(Task<string> task)
    {
        try
        {
            return await task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or InvalidOperationException or ObjectDisposedException)
        {
            return string.Empty;
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // The process may already have exited.
        }
    }
}
