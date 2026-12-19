namespace HexVoiceAssistant;

public static class AppPaths
{
    public static string DataRoot =>
        Override("HEXVOICE_DATA_ROOT") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HexVoiceAssistant");

    public static string InstallDirectory =>
        Override("HEXVOICE_INSTALL_ROOT") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "HexVoiceAssistant");

    public static string InstalledExePath => Path.Combine(InstallDirectory, AppInfo.ExecutableName);

    public static string ConfigPath => Path.Combine(DataRoot, "applications.json");
    public static string SettingsPath => Path.Combine(DataRoot, "app-settings.json");
    public static string LogDirectory => Path.Combine(DataRoot, "logs");
    public static string ActivityLogPath => Path.Combine(LogDirectory, "activity.log");

    public static string DesktopShortcutPath =>
        Path.Combine(Override("HEXVOICE_DESKTOP_DIR") ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppInfo.Name + ".lnk");

    public static string StartupShortcutPath =>
        Path.Combine(Override("HEXVOICE_STARTUP_DIR") ?? Environment.GetFolderPath(Environment.SpecialFolder.Startup), AppInfo.Name + ".lnk");

    /// <summary>Start Menu shortcut indexed by Windows Search ("Hex", "Voice Assistant").</summary>
    public static string StartMenuShortcutPath =>
        Path.Combine(Override("HEXVOICE_START_MENU_DIR") ?? Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppInfo.Name + ".lnk");

    /// <summary>Per-user Add/Remove Programs key so Windows "Installed apps" lists the app and can uninstall it.</summary>
    public static string UninstallRegistryKeyPath =>
        RawOverride("HEXVOICE_UNINSTALL_REGISTRY_KEY") ?? @"Software\Microsoft\Windows\CurrentVersion\Uninstall\HexVoiceAssistant";

    public static string CurrentExecutablePath =>
        Environment.ProcessPath ?? throw new InvalidOperationException("Unable to determine the current executable path.");

    public static bool IsCurrentProcessInstalled => PathEquals(CurrentExecutablePath, InstalledExePath);

    public static void EnsureDataDirectories()
    {
        Directory.CreateDirectory(DataRoot);
        Directory.CreateDirectory(LogDirectory);
    }

    public static bool PathEquals(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
        try
        {
            var a = Path.GetFullPath(left);
            var b = Path.GetFullPath(right);
            if (a.Length > 3) a = a.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (b.Length > 3) b = b.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static string? Override(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? null : Path.GetFullPath(value);
    }

    private static string? RawOverride(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
