using System.Globalization;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal enum AppMode
{
    Normal,
    Portable,
    ApplyUpdate,
    Uninstall,
    UninstallWorker,
    /// <summary>0.38: in Microsoft Store mode the custom apply-update/uninstall commands are ignored (Store owns them).</summary>
    StoreNoOp,
}

internal sealed record CommandLineOptions(AppMode Mode, bool StartMinimized, int ParentPid, bool RemoveData, bool NoLaunch, string? InstallDirectory = null)
{
    public static CommandLineOptions Parse(string[] args)
    {
        var mode = AppMode.Normal;
        var startMinimized = false;
        var parentPid = 0;
        var removeData = false;
        var noLaunch = false;
        string? installDirectory = null;

        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--portable":
                    if (mode == AppMode.Normal) mode = AppMode.Portable;
                    break;
                case "--minimized":
                    startMinimized = true;
                    break;
                case "--apply-update":
                    mode = AppMode.ApplyUpdate;
                    break;
                case "--uninstall":
                    mode = AppMode.Uninstall;
                    break;
                case "--uninstall-worker":
                    mode = AppMode.UninstallWorker;
                    break;
                case "--parent-pid":
                    if (index + 1 < args.Length &&
                        int.TryParse(args[index + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedPid))
                    {
                        parentPid = parsedPid;
                        index++;
                    }
                    break;
                case "--install-dir":
                    if (index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
                    {
                        installDirectory = args[index + 1];
                        index++;
                    }
                    break;
                case "--remove-data":
                    removeData = true;
                    break;
                case "--no-launch":
                    noLaunch = true;
                    break;
            }
        }

        return new CommandLineOptions(mode, startMinimized, parentPid, removeData, noLaunch, installDirectory);
    }

    /// <summary>
    /// 0.38 Store mode: --portable is ignored (treated as a normal packaged launch), and the custom updater /
    /// uninstaller command modes become a quick no-op because the Microsoft Store owns updates and removal.
    /// </summary>
    public CommandLineOptions NormalizeForStoreMode(bool packaged)
    {
        if (!packaged) return this;
        return Mode switch
        {
            AppMode.Portable => this with { Mode = AppMode.Normal },
            AppMode.ApplyUpdate or AppMode.Uninstall or AppMode.UninstallWorker => this with { Mode = AppMode.StoreNoOp },
            _ => this,
        };
    }
}

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        AppLog.Initialize();
        AppLog.Info("Application process started. Version " + AppInfo.VersionText);

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, eventArgs) =>
        {
            AppLog.Error("UI_THREAD_EXCEPTION: " + eventArgs.Exception);
            try
            {
                MessageBox.Show(
                    "Hex Voice Assistant hit an unexpected error. The details were written to the activity log." +
                    Environment.NewLine + Environment.NewLine + eventArgs.Exception.Message,
                    AppInfo.Name,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            catch
            {
            }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            AppLog.Error("UNHANDLED_EXCEPTION: " + eventArgs.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
        {
            AppLog.Error("UNOBSERVED_TASK_EXCEPTION: " + eventArgs.Exception);
            eventArgs.SetObserved();
        };

        var options = CommandLineOptions.Parse(args);
        var packaged = StoreMode.IsPackaged;
        if (packaged)
        {
            // One-time marker for tests/support. Packaged launches skip the custom installer, Start Menu/uninstall
            // registration and repair, and custom update/uninstall commands; the Store owns all of those.
            AppLog.Info("STORE_MODE_ACTIVE packaged=true");
            var requestedMode = options.Mode;
            options = options.NormalizeForStoreMode(packaged: true);
            if (options.Mode == AppMode.StoreNoOp)
            {
                AppLog.Info("STORE_MODE_COMMAND_SKIPPED mode=" + requestedMode + " handledByStore=true");
                return 0;
            }
            // 0.58: Windows StartupTask cannot pass --minimized, so detect its StartupTask activation kind here and
            // use the same minimized-to-tray path as the direct build's Startup-folder shortcut.
            if (StartupTaskService.IsStartedByStartupTask())
            {
                options = options with { StartMinimized = true };
                AppLog.Info("STORE_STARTUP_ACTIVATION startupTask=true; startMinimized=true");
            }
        }

        if (options.Mode == AppMode.ApplyUpdate)
        {
            if (options.ParentPid <= 0) return 1;
            return UpdateService.RunApplyUpdate(options.ParentPid, launch: !options.NoLaunch, options.InstallDirectory);
        }

        if (options.Mode == AppMode.UninstallWorker)
        {
            if (options.ParentPid <= 0) return 1;
            return InstallationService.RunUninstallWorker(options.ParentPid, options.RemoveData, options.InstallDirectory);
        }

        if (options.Mode == AppMode.Uninstall)
        {
            return RunInteractiveUninstall();
        }

        if (Path.GetFileNameWithoutExtension(AppPaths.CurrentExecutablePath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(
                "Run HexVoiceAssistant.exe rather than loading the DLL through dotnet.",
                AppInfo.Name,
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return 1;
        }

        using var instance = SingleInstance.TryAcquire();
        if (instance is null)
        {
            SingleInstance.SignalShow();
            return 0;
        }

        if (!EnsureLicenseAccepted()) return 0;

        if (!packaged && options.Mode != AppMode.Portable && !InstallationService.IsRunningInstalled())
        {
            try
            {
                var installSettings = SettingsStore.Load();
                var installPalette = ThemeCatalog.ResolveForTier(installSettings, ProEntitlement.IsPro);
    using var optionsDialog = new InstallOptionsDialog(installPalette, AppPaths.DefaultInstallDirectory);
                if (optionsDialog.ShowDialog() != DialogResult.OK)
                {
                    AppLog.Info("INSTALL_CANCELLED: location dialog closed");
                    instance.Dispose();
                    return 0;
                }
                var installDirectory = optionsDialog.InstallDirectory;
                using var installDialog = new InstallProgressDialog(installPalette, installDirectory);
                var warning = installDialog.Run(progress => InstallationService.InstallSelf(installDirectory, progress));
                if (!installDialog.Succeeded)
                {
                    var message = installDialog.ErrorMessage ?? "The installation did not complete.";
                    AppLog.Error("INSTALL_FAILED: " + message);
                    MessageBox.Show(
                        "Hex Voice Assistant could not be installed:" + Environment.NewLine + Environment.NewLine + message,
                        AppInfo.Name,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return 1;
                }
                if (!string.IsNullOrEmpty(warning))
                    MessageBox.Show(warning, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                instance.Dispose();
                InstallationService.LaunchInstalled(options.StartMinimized ? "--minimized" : null);
                return 0;
            }
            catch (Exception ex)
            {
                AppLog.Error("INSTALL_FAILED: " + ex);
                MessageBox.Show(
                    "Hex Voice Assistant could not be installed:" + Environment.NewLine + Environment.NewLine + ex.Message,
                    AppInfo.Name,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return 1;
            }
        }

        if (!packaged && options.Mode != AppMode.Portable && InstallationService.IsRunningInstalled())
        {
            // Repair entries for installs that predate Start Menu/Installed apps registration (or if they were removed).
            // Never in Microsoft Store mode: the package manifest owns shortcuts and the installed-apps entry.
            InstallationService.EnsureStartMenuShortcut();
            InstallationService.EnsureInstalledRegistration();
        }

        using var service = new VoiceAssistantService();
        using var form = new MainForm(service, options);
        instance.SetShowHandler(form.ShowFromTray);
        instance.SetExitForUninstallHandler(form.RequestExitForUninstall);
        _ = Task.Run(() =>
        {
            UpdateService.CleanupLeftovers();
            ExtractionCache.CleanupCurrentUserCaches();
            // 0.57: models load from the embedded resources, so remove the ~88.6 MiB of copies older versions
            // extracted to speech-models. Missing folders are a no-op; only counts are logged.
            SpeechModels.CleanupLegacyExtractions();
        });
        Application.Run(form);
        return 0;
    }

    /// <summary>Windows Settings → Installed apps launches the installed EXE with --uninstall.</summary>
    private static int RunInteractiveUninstall()
    {
        // The installed EXE knows its own folder; use that for the dialog and worker so custom installs work
        // even if the recorded location file is missing.
        var installDirectory = Path.GetDirectoryName(AppPaths.CurrentExecutablePath) ?? AppPaths.InstallDirectory;
        if (!AppPaths.IsCurrentProcessInstalled || !File.Exists(Path.Combine(installDirectory, AppInfo.ExecutableName)))
        {
            MessageBox.Show(
                "Hex Voice Assistant is not installed for this Windows account.",
                AppInfo.Name,
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return 1;
        }

        var settings = SettingsStore.Load();
        var palette = ThemeCatalog.ResolveForTier(settings, ProEntitlement.IsPro);
    using var dialog = new UninstallDialog(palette, installDirectory);
        if (dialog.ShowDialog() != DialogResult.OK) return 0;

        var removeData = dialog.RemoveEverything;
        AppLog.Info("UNINSTALL_REQUESTED removeData=" + removeData + " source=installed-apps; dir=" + installDirectory);
        SingleInstance.SignalExitForUninstall();
        if (!InstallationService.WaitForInstalledProcessesToExit(TimeSpan.FromSeconds(15), installDirectory))
        {
            MessageBox.Show(
                "Hex Voice Assistant is still running or finishing a task. Exit it from the tray, then try uninstalling again.",
                AppInfo.Name,
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return 1;
        }

        try
        {
            InstallationService.LaunchUninstallWorker(removeData, installDirectory);
            return 0;
        }
        catch (Exception ex)
        {
            AppLog.Error("UNINSTALL_START_FAILED: " + ex);
            MessageBox.Show(
                "Uninstall could not start:" + Environment.NewLine + Environment.NewLine + ex.Message,
                AppInfo.Name,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return 1;
        }
    }

    private static bool EnsureLicenseAccepted()
    {
        var settings = SettingsStore.Load();
        if (LicenseText.IsAccepted(settings.AcceptedLicenseFingerprint)) return true;

        var palette = ThemeCatalog.ResolveForTier(settings, ProEntitlement.IsPro);
        using var dialog = new LicenseConsentDialog(palette);
        if (dialog.ShowDialog() != DialogResult.OK)
        {
            AppLog.Info("LICENSE_DECLINED version=" + LicenseText.Version);
            return false;
        }

        settings.AcceptedLicenseVersion = LicenseText.Version;
        settings.AcceptedLicenseFingerprint = LicenseText.Fingerprint;
        settings.LicenseAcceptedAtUtc = DateTimeOffset.UtcNow;
        try
        {
            SettingsStore.Save(settings);
        }
        catch (Exception ex)
        {
            AppLog.Error("LICENSE_ACCEPTANCE_SAVE_FAILED: " + ex);
            MessageBox.Show(
                "The license acceptance could not be saved:" + Environment.NewLine + Environment.NewLine + ex.Message,
                AppInfo.Name,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return false;
        }

        AppLog.Info("LICENSE_ACCEPTED version=" + LicenseText.Version);
        return true;
    }
}
