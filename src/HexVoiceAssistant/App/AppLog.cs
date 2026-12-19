namespace HexVoiceAssistant;

public static class AppLog
{
    private const long MaxLogBytes = 2_000_000;
    private static readonly object Gate = new();

    public static void Initialize()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LogDirectory);
            lock (Gate)
            {
                var path = AppPaths.ActivityLogPath;
                if (File.Exists(path) && new FileInfo(path).Length > MaxLogBytes)
                {
                    var previous = path + ".1";
                    File.Move(path, previous, overwrite: true);
                }
            }
        }
        catch
        {
            // Logging must never prevent the app from running.
        }
    }

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message) => Write("ERROR", message);

    private static void Write(string level, string message)
    {
        try
        {
            var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}";
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.LogDirectory);
                File.AppendAllText(AppPaths.ActivityLogPath, line + Environment.NewLine);
            }
        }
        catch
        {
            // Never let a logging failure crash the voice loop.
        }
    }
}
