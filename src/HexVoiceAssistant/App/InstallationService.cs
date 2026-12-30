using System.Diagnostics;
using System.Globalization;
using System.Security;
using Microsoft.Win32;

namespace HexVoiceAssistant;

public static class InstallationService
{
    /// <summary>Description shown in Start Menu/Windows Search tooltips and indexed for search.</summary>
    public const string StartMenuDescription = "Hex Voice Assistant - voice commands, dictation, and hands-free wake phrase for Windows";

    public static bool IsRunningInstalled() => AppPaths.IsCurrentProcessInstalled;

    public static string? InstallSelf(string? installDirectory = null, Action<int, string>? progress = null)
    {
        if (StoreMode.IsPackaged)
            throw new InvalidOperationException("The Microsoft Store manages installation of Hex Voice Assistant.");
        var directory = string.IsNullOrWhiteSpace(installDirectory) ? AppPaths.DefaultInstallDirectory : Path.GetFullPath(installDirectory);
        var source = AppPaths.CurrentExecutablePath;
        var target = Path.Combine(directory, AppInfo.ExecutableName);
        var isDefaultFolder = AppPaths.PathEquals(directory, AppPaths.DefaultInstallDirectory);
        AppLog.Info("INSTALL_STARTED: target=" + target + "; custom=" + !isDefaultFolder);

        progress?.Invoke(8, "Preparing install folder...");
        Directory.CreateDirectory(directory);

        if (!AppPaths.PathEquals(source, target))
        {
            progress?.Invoke(18, "Copying " + AppInfo.ExecutableName + "...");
            CopyExecutable(source, target, TimeSpan.FromSeconds(15));
        }
        progress?.Invoke(52, isDefaultFolder ? "Cleaning install folder..." : "Finishing app files...");
        // Default folder is dedicated to the app; a user-chosen folder is kept as-is so unrelated files
        // (if any were added later) are not deleted during install/update. Uninstall removes the app folder.
        CleanInstallDirectoryExcept(target, removeStrayFiles: isDefaultFolder);

        var warnings = new List<string>();
        progress?.Invoke(62, "Creating Desktop shortcut...");
        try
        {
            ShortcutService.Create(AppPaths.DesktopShortcutPath, target, null, directory, AppInfo.Name);
        }
        catch (Exception ex)
        {
            warnings.Add("The app was installed, but the Desktop shortcut could not be created:" + Environment.NewLine + ex.Message);
            AppLog.Error("DESKTOP_SHORTCUT_FAILED: " + ex.Message);
        }

        progress?.Invoke(74, "Creating Start Menu shortcut...");
        try
        {
            // The Start Menu shortcut is what makes the app appear in Windows Search for "Hex" / "Voice Assistant".
            ShortcutService.Create(AppPaths.StartMenuShortcutPath, target, null, directory, StartMenuDescription);
            AppLog.Info("START_MENU_SHORTCUT_CREATED: " + AppPaths.StartMenuShortcutPath);
        }
        catch (Exception ex)
        {
            warnings.Add("The app was installed, but the Start Menu shortcut could not be created:" + Environment.NewLine + ex.Message);
            AppLog.Error("START_MENU_SHORTCUT_FAILED: " + ex.Message);
        }

        // Persist the chosen folder before registering/launching so every component resolves the same location.
        AppPaths.SetInstallLocation(directory);

        progress?.Invoke(86, "Registering with Windows...");
        var registrationError = RegisterInstalledApp();
        if (!string.IsNullOrEmpty(registrationError)) warnings.Add(registrationError);

        progress?.Invoke(96, "Finishing up...");
        AppLog.Info("INSTALL_COMPLETED: " + target);
        return warnings.Count == 0 ? null : string.Join(Environment.NewLine + Environment.NewLine, warnings);
    }

    /// <summary>
    /// Validates a user-chosen install folder. The app must live in its own folder (empty, new, or containing only
    /// our executable) so uninstall can remove that folder without touching unrelated files. Rejects drive roots,
    /// protected Windows/Program Files folders, and the app's data folder.
    /// </summary>
    public static bool ValidateInstallDirectory(string? candidate, out string normalized, out string error)
    {
        normalized = string.Empty;
        error = string.Empty;
        var text = (candidate ?? string.Empty).Trim().Trim('"');
        if (text.Length == 0)
        {
            error = "Enter an install folder, or choose the default folder.";
            return false;
        }
        if (!Path.IsPathFullyQualified(text))
        {
            error = "Enter a full folder path (for example D:\\Apps\\HexVoiceAssistant).";
            return false;
        }

        try
        {
            normalized = Path.GetFullPath(text);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException)
        {
            error = "That folder path is not valid.";
            return false;
        }

        var trimmed = normalized.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var root = Path.GetPathRoot(normalized)?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (trimmed.Length == 0 || string.Equals(trimmed, root, StringComparison.OrdinalIgnoreCase))
        {
            error = "Choose a folder for the app, not a drive root.";
            return false;
        }

        if (File.Exists(normalized))
        {
            error = "That path is a file. Choose a folder.";
            return false;
        }

        static bool IsSameOrUnder(string path, string parent)
        {
            var p = parent.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(path, p, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(p + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(p + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        // Protected subtrees: Windows, System, Program Files. These are not writable without elevation.
        foreach (var special in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            string rootPath;
            try { rootPath = Environment.GetFolderPath(special); }
            catch { continue; }
            if (string.IsNullOrWhiteSpace(rootPath)) continue;
            if (IsSameOrUnder(trimmed, rootPath))
            {
                error = "Choose a folder you can write to, such as a new folder under your user profile or another drive. Administrator rights are not used.";
                return false;
            }
        }

        // Special folders may be used for a dedicated subfolder (for example Documents\HexVoiceAssistant), but not the
        // special folder itself (LocalAppData, AppData, User profile, Desktop, Documents).
        foreach (var special in new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments })
        {
            string rootPath;
            try { rootPath = Environment.GetFolderPath(special); }
            catch { continue; }
            if (string.IsNullOrWhiteSpace(rootPath)) continue;
            var p = rootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(trimmed, p, StringComparison.OrdinalIgnoreCase))
            {
                error = "Choose a folder for the app, not a user profile, Desktop, Documents, or AppData root.";
                return false;
            }
        }

        var dataRoot = AppPaths.DataRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.Equals(trimmed, dataRoot, StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith(dataRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith(dataRoot + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            error = "Choose a folder separate from the app's data folder.";
            return false;
        }

        if (Directory.Exists(normalized))
        {
            try
            {
                foreach (var entry in Directory.EnumerateFileSystemEntries(normalized))
                {
                    var name = Path.GetFileName(entry);
                    if (string.Equals(name, AppInfo.ExecutableName, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(name, AppInfo.ExecutableName + ".new", StringComparison.OrdinalIgnoreCase)) continue;
                    error = "Choose an empty folder (or a folder that contains only " + AppInfo.ExecutableName + "). Hex Voice Assistant installs into its own folder so uninstalling can remove it safely.";
                    return false;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                error = "That folder cannot be read. Choose another folder.";
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Registers (or refreshes) the per-user Windows "Installed apps" entry under HKCU. This is what makes the app
    /// visible in Settings → Apps → Installed apps and gives Windows an Uninstall button that launches the app's own
    /// uninstall dialog. Returns an error message instead of throwing so install/update can continue.
    /// </summary>
    public static string? RegisterInstalledApp()
    {
        if (StoreMode.IsPackaged) return null; // never create an HKCU Uninstall entry in Store mode
        var exe = AppPaths.InstalledExePath;
        if (!File.Exists(exe)) return "The Windows Installed apps entry could not be updated because the installed executable was not found.";
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(AppPaths.UninstallRegistryKeyPath, writable: true)
                ?? throw new InvalidOperationException("Could not create the per-user Installed apps registry key.");
            var existingDate = key.GetValue("InstallDate") as string;
            var installDate = !string.IsNullOrWhiteSpace(existingDate) && existingDate.Length == 8
                ? existingDate
                : DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            key.SetValue("DisplayName", AppInfo.Name, RegistryValueKind.String);
            key.SetValue("DisplayVersion", AppInfo.VersionText, RegistryValueKind.String);
            key.SetValue("Publisher", "Revolx", RegistryValueKind.String);
            key.SetValue("DisplayIcon", exe + ",0", RegistryValueKind.String);
            key.SetValue("InstallLocation", AppPaths.InstallDirectory, RegistryValueKind.String);
            key.SetValue("UninstallString", "\"" + exe + "\" --uninstall", RegistryValueKind.String);
            key.SetValue("InstallDate", installDate, RegistryValueKind.String);
            key.SetValue("EstimatedSize", EstimateSizeKb(exe), RegistryValueKind.DWord);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            key.SetValue("URLInfoAbout", AppInfo.RepositoryUrl, RegistryValueKind.String);
            key.SetValue("Comments", SpeechEnginePolicy.UsesLegacyHex
                ? "Wake-phrase voice commands for Windows. Works with Hex."
                : "Wake-phrase voice commands for Windows with built-in on-device speech.", RegistryValueKind.String);
            AppLog.Info("INSTALLED_APPS_REGISTERED: version=" + AppInfo.VersionText);
            return null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException or InvalidOperationException or ArgumentException)
        {
            AppLog.Warn("INSTALLED_APPS_REGISTER_FAILED: " + ex.Message);
            return "The app was installed, but the Windows Installed apps entry could not be updated:" + Environment.NewLine + ex.Message;
        }
    }

    /// <summary>Repairs the Installed apps entry for installed launches/upgrades when it is missing or stale.</summary>
    public static void EnsureInstalledRegistration()
    {
        if (StoreMode.IsPackaged) return; // the MSIX manifest owns the Store app entry; never write HKCU Uninstall
        if (!AppPaths.IsCurrentProcessInstalled) return;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(AppPaths.UninstallRegistryKeyPath);
            var version = key?.GetValue("DisplayVersion") as string;
            var uninstall = key?.GetValue("UninstallString") as string;
            var expected = "\"" + AppPaths.InstalledExePath + "\" --uninstall";
            if (key is not null
                && string.Equals(version, AppInfo.VersionText, StringComparison.Ordinal)
                && string.Equals(uninstall, expected, StringComparison.OrdinalIgnoreCase))
                return;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException or InvalidOperationException or ArgumentException)
        {
            AppLog.Warn("INSTALLED_APPS_READ_FAILED: " + ex.Message);
        }
        RegisterInstalledApp();
    }

    private static int EstimateSizeKb(string exe)
    {
        try { return (int)Math.Clamp(new FileInfo(exe).Length / 1024L, 1L, int.MaxValue); }
        catch { return 1; }
    }

    private static void UnregisterInstalledApp()
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(AppPaths.UninstallRegistryKeyPath, throwOnMissingSubKey: false);
            AppLog.Info("INSTALLED_APPS_UNREGISTERED");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException or InvalidOperationException or ArgumentException)
        {
            AppLog.Warn("INSTALLED_APPS_UNREGISTER_FAILED: " + ex.Message);
        }
    }

    /// <summary>
    /// Creates the Start Menu shortcut if it is missing. Called for installed launches (repair) and by the
    /// update helper so installations upgraded from versions without a Start Menu entry become searchable.
    /// Never throws; shortcut trouble must not stop the app from running.
    /// </summary>
    public static void EnsureStartMenuShortcut(bool force = false)
    {
        if (StoreMode.IsPackaged) return; // the Store manifest owns Start Menu entries; never create shortcuts in packaged mode
        var target = AppPaths.InstalledExePath;
        if (!File.Exists(target)) return;
        var shortcut = AppPaths.StartMenuShortcutPath;
        if (!force && File.Exists(shortcut)) return;
        try
        {
            ShortcutService.Create(shortcut, target, null, AppPaths.InstallDirectory, StartMenuDescription);
            AppLog.Info("START_MENU_SHORTCUT_READY: " + shortcut);
        }
        catch (Exception ex)
        {
            AppLog.Warn("START_MENU_SHORTCUT_FAILED: " + ex.Message);
        }
    }

    public static void LaunchInstalled(string? arguments = null)
    {
        var target = AppPaths.InstalledExePath;
        if (!File.Exists(target)) throw new FileNotFoundException("The installed executable was not found.", target);
        Process.Start(new ProcessStartInfo
        {
            FileName = target,
            Arguments = arguments ?? string.Empty,
            WorkingDirectory = AppPaths.InstallDirectory,
            UseShellExecute = true,
        });
    }

    public static void SetStartWithWindows(bool enabled)
    {
        if (StoreMode.IsPackaged)
            throw new InvalidOperationException("The Microsoft Store build manages Start with Windows through the Windows startup task, not a startup shortcut.");
        if (!AppPaths.IsCurrentProcessInstalled)
            throw new InvalidOperationException("Start with Windows is available only for the installed app.");

        if (enabled)
        {
            ShortcutService.Create(
                AppPaths.StartupShortcutPath,
                AppPaths.InstalledExePath,
                "--minimized",
                AppPaths.InstallDirectory,
                AppInfo.Name);
        }
        else if (File.Exists(AppPaths.StartupShortcutPath))
        {
            File.Delete(AppPaths.StartupShortcutPath);
        }
    }

    public static void SyncStartWithWindows(bool enabled)
    {
        if (StoreMode.IsPackaged) return; // never write a Startup shortcut from a packaged launch
        if (!AppPaths.IsCurrentProcessInstalled) return;
        try { SetStartWithWindows(enabled); }
        catch (Exception ex) { AppLog.Warn("STARTUP_SHORTCUT_SYNC_FAILED: " + ex.Message); }
    }

    /// <summary>
    /// 0.58: once the Microsoft Store startup task is enabled, remove a leftover direct-build Startup-folder shortcut
    /// so Windows does not launch both copies at sign-in. Only called from the packaged Start with Windows path.
    /// </summary>
    public static bool RemoveLegacyStartupShortcutForStoreStartup()
    {
        try
        {
            var path = AppPaths.StartupShortcutPath;
            if (!File.Exists(path)) return false;
            File.Delete(path);
            AppLog.Info("STORE_STARTUP_LEGACY_SHORTCUT_REMOVED: " + path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("STORE_STARTUP_LEGACY_SHORTCUT_REMOVE_FAILED: " + ex.Message);
            return false;
        }
    }

    public static void CopyExecutable(string source, string destination, TimeSpan timeout)
    {
        if (!File.Exists(source)) throw new FileNotFoundException("The source executable was not found.", source);
        var destinationDirectory = Path.GetDirectoryName(destination);
        if (string.IsNullOrEmpty(destinationDirectory)) throw new InvalidOperationException("The destination path has no directory.");
        Directory.CreateDirectory(destinationDirectory);

        var temporary = destination + ".new";
        var deadline = DateTime.UtcNow + timeout;
        Exception? lastError = null;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                File.Copy(source, temporary, overwrite: true);
                File.Move(temporary, destination, overwrite: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                lastError = ex;
                Thread.Sleep(250);
            }
        }

        try
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        throw new IOException(
            $"Could not replace {destination}. Close any running copy of {AppInfo.Name} and try again. {lastError?.Message}",
            lastError);
    }

    public static void CleanInstallDirectoryExcept(string executablePath, bool removeStrayFiles = true)
    {
        var directory = Path.GetDirectoryName(executablePath);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return;

        if (!removeStrayFiles)
        {
            // User-chosen folder: only remove our own temporary copy; never delete unrelated files.
            try
            {
                var temp = executablePath + ".new";
                if (File.Exists(temp)) File.Delete(temp);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Warn("INSTALL_TEMP_CLEANUP_FAILED: " + ex.Message);
            }
            return;
        }

        foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
        {
            if (AppPaths.PathEquals(entry, executablePath)) continue;
            try
            {
                if (Directory.Exists(entry)) Directory.Delete(entry, recursive: true);
                else File.Delete(entry);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Warn("INSTALL_CLEANUP_FAILED: " + entry + ": " + ex.Message);
            }
        }
    }

    public static void LaunchUninstallWorker(bool removeData, string? installDirectory = null)
    {
        if (StoreMode.IsPackaged)
            throw new InvalidOperationException("The Microsoft Store manages removal of Hex Voice Assistant.");
        var source = AppPaths.CurrentExecutablePath;
        var workerDirectory = Path.Combine(Path.GetTempPath(), "HexVoiceAssistant-uninstall-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workerDirectory);
        var workerPath = Path.Combine(workerDirectory, AppInfo.ExecutableName);
        File.Copy(source, workerPath, overwrite: true);

        var startInfo = new ProcessStartInfo
        {
            FileName = workerPath,
            WorkingDirectory = workerDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add("--uninstall-worker");
        startInfo.ArgumentList.Add("--parent-pid");
        startInfo.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        if (removeData) startInfo.ArgumentList.Add("--remove-data");
        startInfo.ArgumentList.Add("--install-dir");
        startInfo.ArgumentList.Add(installDirectory ?? AppPaths.InstallDirectory);
        Process.Start(startInfo);
    }

    public static int RunUninstallWorker(int parentPid, bool removeData, string? installDirectory = null)
    {
        if (StoreMode.IsPackaged) return 0; // Store builds never run the custom uninstall worker
        try
        {
            WaitForProcessExit(parentPid, TimeSpan.FromSeconds(60));

            var directory = string.IsNullOrWhiteSpace(installDirectory) ? AppPaths.InstallDirectory : Path.GetFullPath(installDirectory);
            var currentDirectory = Path.GetDirectoryName(AppPaths.CurrentExecutablePath);
            if (currentDirectory is not null && AppPaths.PathEquals(currentDirectory, directory))
                throw new InvalidOperationException("The uninstall helper must run from a temporary location.");

            AppPaths.ClearInstallLocation();
            UnregisterInstalledApp();
            TryDeleteFile(AppPaths.DesktopShortcutPath);
            TryDeleteFile(AppPaths.StartMenuShortcutPath);
            TryDeleteFile(AppPaths.StartupShortcutPath);
            DeleteDirectoryWithRetry(directory, "installation");
            if (removeData) DeleteDirectoryWithRetry(AppPaths.DataRoot, "user data");
            return 0;
        }
        catch (Exception ex)
        {
            AppLog.Error("UNINSTALL_FAILED: " + ex);
            MessageBox.Show(
                "Uninstall could not complete:" + Environment.NewLine + Environment.NewLine + ex.Message,
                AppInfo.Name,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return 1;
        }
    }

    /// <summary>
    /// Waits for all running copies of the installed EXE (other than this process) to exit. Used by the
    /// interactive --uninstall mode (Windows Installed apps) after asking the main window to close.
    /// </summary>
    public static bool WaitForInstalledProcessesToExit(TimeSpan timeout, string? installDirectory = null)
    {
        var targetExe = Path.Combine(string.IsNullOrWhiteSpace(installDirectory) ? AppPaths.InstallDirectory : installDirectory, AppInfo.ExecutableName);
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (!AnyInstalledProcessRunning(targetExe)) return true;
            Thread.Sleep(150);
        }
        return !AnyInstalledProcessRunning(targetExe);
    }

    private static bool AnyInstalledProcessRunning(string targetExe)
    {
        Process[] processes;
        try { processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(AppInfo.ExecutableName)); }
        catch { return false; }
        try
        {
            foreach (var process in processes)
            {
                try
                {
                    if (process.Id != Environment.ProcessId && AppPaths.PathEquals(process.MainModule?.FileName, targetExe)) return true;
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
                {
                    // The process exited while being inspected; ignore it.
                }
            }
            return false;
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }

    public static void WaitForProcessExit(int processId, TimeSpan timeout)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            if (!process.WaitForExit((int)timeout.TotalMilliseconds))
                throw new TimeoutException($"The previous {AppInfo.Name} process did not exit in time.");
        }
        catch (ArgumentException)
        {
            // The process has already exited.
        }
    }

    private static void TryDeleteFile(string path)
    {
        // Explorer, Start Menu indexing, or security software can briefly hold a shortcut open right after creation.
        // Retry before giving up so uninstall does not leave a stale shortcut pointing at a removed EXE.
        for (var attempt = 0; attempt < 15; attempt++)
        {
            try
            {
                if (!File.Exists(path)) return;
                File.Delete(path);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 14)
                {
                    AppLog.Warn("UNINSTALL_FILE_DELETE_FAILED: " + path + ": " + ex.Message);
                    return;
                }
                Thread.Sleep(150);
            }
        }
    }

    private static void DeleteDirectoryWithRetry(string path, string description)
    {
        Exception? lastError = null;
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                if (!Directory.Exists(path)) return;
                Directory.Delete(path, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                lastError = ex;
                Thread.Sleep(250);
            }
        }
        throw new IOException($"Could not remove the {description} folder {path}: {lastError?.Message}", lastError);
    }
}
