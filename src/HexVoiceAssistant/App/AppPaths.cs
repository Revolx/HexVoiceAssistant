using System.Text;
using Microsoft.Win32;

namespace HexVoiceAssistant;

public static class AppPaths
{
    public static string DataRoot =>
        Override("HEXVOICE_DATA_ROOT") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HexVoiceAssistant");

    /// <summary>The recommended/default install folder. Used as the default choice on first install.</summary>
    public static string DefaultInstallDirectory =>
        Override("HEXVOICE_INSTALL_ROOT") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "HexVoiceAssistant");

    /// <summary>
    /// The active install folder: a test/override folder, the folder chosen at install time, the
    /// Installed apps registration, or the default folder. The chosen location is persisted so the
    /// installed app, updates, shortcuts, Installed apps entry, and uninstall all agree.
    /// </summary>
    public static string InstallDirectory
    {
        get
        {
            var overridden = Override("HEXVOICE_INSTALL_ROOT");
            if (overridden is not null) return overridden;
            return TryReadStoredInstallLocation() ?? TryReadRegisteredInstallLocation() ?? DefaultInstallDirectory;
        }
    }

    /// <summary>Records the chosen install folder for subsequent launches, updates, and uninstall.</summary>
    public static string InstallLocationFilePath => Path.Combine(DataRoot, "install-location.txt");

    public static void SetInstallLocation(string directory)
    {
        if (StoreMode.IsPackaged)
            throw new InvalidOperationException("The Microsoft Store manages the install location; install-location.txt is not written in packaged mode.");
        var full = Path.GetFullPath(directory);
        Directory.CreateDirectory(DataRoot);
        File.WriteAllText(InstallLocationFilePath, full, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    /// <summary>Removes the install-location pointer. Settings, mappings, and logs are handled separately.</summary>
    public static void ClearInstallLocation()
    {
        try
        {
            if (File.Exists(InstallLocationFilePath)) File.Delete(InstallLocationFilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort; the uninstall worker logs failures at a higher level.
        }
    }

    private static string? TryReadStoredInstallLocation()
    {
        try
        {
            if (!File.Exists(InstallLocationFilePath)) return null;
            var text = File.ReadAllText(InstallLocationFilePath, Encoding.UTF8).Trim();
            if (text.Length == 0 || !Path.IsPathFullyQualified(text)) return null;
            return Path.GetFullPath(text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private static string? TryReadRegisteredInstallLocation()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(UninstallRegistryKeyPath);
            var text = (key?.GetValue("InstallLocation") as string)?.Trim();
            if (string.IsNullOrEmpty(text) || !Path.IsPathFullyQualified(text)) return null;
            return Path.GetFullPath(text);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    public static string InstalledExePath => Path.Combine(InstallDirectory, AppInfo.ExecutableName);

    public static string ConfigPath => Path.Combine(DataRoot, "applications.json");
    public static string SettingsPath => Path.Combine(DataRoot, "app-settings.json");

    /// <summary>
    /// Legacy location of extracted bundled Whisper models (0.41-0.56). 0.57 streams the embedded models straight to
    /// Whisper.net, so this folder is only checked to clean up old copies (<see cref="SpeechModels.CleanupLegacyExtractions"/>).
    /// </summary>
    public static string SpeechModelsDirectory => Path.Combine(DataRoot, "speech-models");

    /// <summary>
    /// The four embedded win-x64 Whisper native libraries are extracted here on first use (0.57): about 2.1 MiB,
    /// instead of the single-file host extracting the whole runtime (or all three Windows architectures) to %TEMP%.
    /// </summary>
    public static string SpeechNativeDirectory => Path.Combine(DataRoot, "speech-native");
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
