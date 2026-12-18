using System.Globalization;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal enum AppMode
{
    Normal,
    Portable,
    ApplyUpdate,
    UninstallWorker,
}

internal sealed record CommandLineOptions(AppMode Mode, bool StartMinimized, int ParentPid, bool RemoveData, bool NoLaunch)
{
    public static CommandLineOptions Parse(string[] args)
    {
        var mode = AppMode.Normal;
        var startMinimized = false;
        var parentPid = 0;
        var removeData = false;
        var noLaunch = false;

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
                case "--remove-data":
                    removeData = true;
                    break;
                case "--no-launch":
                    noLaunch = true;
                    break;
            }
        }

        return new CommandLineOptions(mode, startMinimized, parentPid, removeData, noLaunch);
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

        if (options.Mode == AppMode.ApplyUpdate)
        {
            if (options.ParentPid <= 0) return 1;
            return UpdateService.RunApplyUpdate(options.ParentPid, launch: !options.NoLaunch);
        }

        if (options.Mode == AppMode.UninstallWorker)
        {
            if (options.ParentPid <= 0) return 1;
            return InstallationService.RunUninstallWorker(options.ParentPid, options.RemoveData);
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

        if (options.Mode != AppMode.Portable && !InstallationService.IsRunningInstalled())
        {
            try
            {
                var warning = InstallationService.InstallSelf();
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

        if (options.Mode != AppMode.Portable && InstallationService.IsRunningInstalled())
        {
            // Repair the Start Menu entry for installs that predate it (or if it was removed).
            InstallationService.EnsureStartMenuShortcut();
        }

        using var service = new VoiceAssistantService();
        using var form = new MainForm(service, options);
        instance.SetShowHandler(form.ShowFromTray);
        _ = Task.Run(() =>
        {
            UpdateService.CleanupLeftovers();
            ExtractionCache.CleanupCurrentUserCaches();
        });
        Application.Run(form);
        return 0;
    }

    private static bool EnsureLicenseAccepted()
    {
        var settings = SettingsStore.Load();
        if (LicenseText.IsAccepted(settings.AcceptedLicenseFingerprint)) return true;

        var palette = ThemeCatalog.Resolve(settings.Theme, ThemeCatalog.SystemPrefersDark());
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
