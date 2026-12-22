using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HexVoiceAssistant;

public static class VersionUtil
{
    public static Version Normalize(Version version) =>
        new(Math.Max(version.Major, 0), Math.Max(version.Minor, 0), Math.Max(version.Build, 0), Math.Max(version.Revision, 0));

    public static bool TryParseTag(string? tag, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag)) return false;
        var text = tag.Trim();
        if (text.StartsWith("v", StringComparison.OrdinalIgnoreCase)) text = text[1..];
        var parts = text.Split('.');
        if (parts.Length is < 2 or > 4) return false;
        if (parts.Any(part => part.Length == 0 || part.Any(character => character is < '0' or > '9'))) return false;
        if (!Version.TryParse(text, out var parsed)) return false;
        version = Normalize(parsed);
        return true;
    }

    public static bool IsNewer(string? tag, Version current) => TryParseTag(tag, out var version) && version > Normalize(current);
}

public sealed record AvailableUpdate(
    Version Version,
    string TagName,
    string HtmlUrl,
    string ExecutableUrl,
    string? ChecksumsUrl,
    string? ExecutableDigest);

/// <summary>One step of the update download/verification pipeline with an overall 0..100 percentage.</summary>
public sealed record UpdateDownloadProgress(string Message, int Percent);

public static class UpdateService
{
    private const string ExecutableAssetName = "HexVoiceAssistant.exe";
    private const string ChecksumsAssetName = "SHA256SUMS.txt";

    private static readonly HttpClient ApiClient = CreateApiClient();

    private static string LatestReleaseFeedUrl
    {
        get
        {
            var overridden = Environment.GetEnvironmentVariable("HEXVOICE_UPDATE_FEED_URL");
            if (!string.IsNullOrWhiteSpace(overridden) &&
                Uri.TryCreate(overridden.Trim(), UriKind.Absolute, out var feedUri) &&
                feedUri.IsLoopback)
            {
                return feedUri.ToString();
            }
            return AppInfo.LatestReleaseApiUrl;
        }
    }

    public static async Task<AvailableUpdate?> GetLatestAvailableAsync(Version currentVersion, CancellationToken cancellationToken)
    {
        if (StoreMode.IsPackaged)
            throw new InvalidOperationException("Updates in the Microsoft Store build are handled by the Microsoft Store.");
        using var response = await ApiClient.GetAsync(LatestReleaseFeedUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        if (!response.IsSuccessStatusCode)
        {
            var code = (int)response.StatusCode;
            var message = code == 403
                ? "GitHub refused the update check (rate limit or access restriction). Try again later."
                : $"GitHub returned HTTP {code} while checking for updates.";
            throw new InvalidOperationException(message);
        }

        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var release = JsonSerializer.Deserialize<ReleaseInfo>(json)
            ?? throw new InvalidDataException("GitHub returned an empty release description.");
        if (release.Draft || release.Prerelease) return null;
        if (string.IsNullOrWhiteSpace(release.TagName)) throw new InvalidDataException("The latest release has no tag.");
        if (!VersionUtil.TryParseTag(release.TagName, out var version))
            throw new InvalidDataException($"Release tag '{release.TagName}' is not a version such as v0.6.1.");
        if (version <= VersionUtil.Normalize(currentVersion)) return null;

        var assets = release.Assets ?? new List<ReleaseAsset>();
        var executable = assets.FirstOrDefault(asset => string.Equals(asset.Name, ExecutableAssetName, StringComparison.OrdinalIgnoreCase));
        if (executable is null || string.IsNullOrWhiteSpace(executable.BrowserDownloadUrl))
            throw new InvalidDataException($"Release {release.TagName} does not contain {ExecutableAssetName}.");

        var checksums = assets.FirstOrDefault(asset => string.Equals(asset.Name, ChecksumsAssetName, StringComparison.OrdinalIgnoreCase));
        var digest = NormalizeDigest(executable.Digest);
        var checksumUrl = string.IsNullOrWhiteSpace(checksums?.BrowserDownloadUrl) ? null : checksums.BrowserDownloadUrl;
        if (checksumUrl is null && digest is null)
            throw new InvalidDataException($"Release {release.TagName} does not publish a SHA-256 checksum for {ExecutableAssetName}.");

        return new AvailableUpdate(
            version,
            release.TagName.Trim(),
            release.HtmlUrl ?? string.Empty,
            executable.BrowserDownloadUrl,
            checksumUrl,
            digest);
    }

    public static async Task<string> DownloadAndVerifyAsync(AvailableUpdate update, IProgress<UpdateDownloadProgress>? progress, CancellationToken cancellationToken)
    {
        if (StoreMode.IsPackaged)
            throw new InvalidOperationException("Updates in the Microsoft Store build are handled by the Microsoft Store.");
        var stagingDirectory = Path.Combine(Path.GetTempPath(), "HexVoiceAssistant-update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stagingDirectory);
        try
        {
            progress?.Report(new UpdateDownloadProgress("Reading the release checksum...", 2));
            string? expectedHash;
            if (update.ChecksumsUrl is not null)
            {
                var checksumsText = await ApiClient.GetStringAsync(update.ChecksumsUrl, cancellationToken).ConfigureAwait(false);
                expectedHash = FindExpectedSha256(checksumsText, ExecutableAssetName);
                if (expectedHash is null)
                    throw new InvalidDataException($"The release checksum file has no valid entry for {ExecutableAssetName}.");
            }
            else
            {
                expectedHash = update.ExecutableDigest;
                if (expectedHash is null || !IsSha256(expectedHash))
                    throw new InvalidDataException("The release does not contain a valid SHA-256 checksum.");
            }

            progress?.Report(new UpdateDownloadProgress("Downloading the update...", 5));
            var finalPath = Path.Combine(stagingDirectory, ExecutableAssetName);
            var partialPath = finalPath + ".download";
            using (var downloadClient = CreateDownloadClient())
            using (var response = await downloadClient.GetAsync(update.ExecutableUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                await using var output = new FileStream(partialPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                var totalBytes = response.Content.Headers.ContentLength ?? -1;
                var buffer = new byte[81920];
                long readBytes = 0;
                var lastPercent = 5;
                int read;
                while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    readBytes += read;
                    if (totalBytes > 0)
                    {
                        // Reserve 5..90 for the download itself; checksum/verify/version steps use 2..5 and 90..100.
                        var percent = 5 + (int)Math.Clamp(readBytes * 85L / totalBytes, 0L, 85L);
                        if (percent >= lastPercent + 1)
                        {
                            lastPercent = percent;
                            progress?.Report(new UpdateDownloadProgress("Downloading the update...", percent));
                        }
                    }
                }
                if (totalBytes <= 0) progress?.Report(new UpdateDownloadProgress("Downloading the update...", 90));
            }
            File.Move(partialPath, finalPath, overwrite: true);

            progress?.Report(new UpdateDownloadProgress("Verifying the update...", 92));
            string actualHash;
            await using (var hashStream = File.OpenRead(finalPath))
            {
                var actualBytes = await SHA256.HashDataAsync(hashStream, cancellationToken).ConfigureAwait(false);
                actualHash = Convert.ToHexString(actualBytes);
            }
            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The downloaded update did not match the published SHA-256 checksum.");
            if (update.ExecutableDigest is not null &&
                !string.Equals(actualHash, update.ExecutableDigest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The downloaded update did not match the release asset digest.");
            EnsureDownloadedVersionMatches(finalPath, update.Version);
            progress?.Report(new UpdateDownloadProgress("Update verified", 100));
            return finalPath;
        }
        catch
        {
            CleanupStaging(stagingDirectory);
            throw;
        }
    }

    public static void LaunchUpdater(string downloadedExecutablePath, bool launch = true)
    {
        if (StoreMode.IsPackaged)
            throw new InvalidOperationException("Updates in the Microsoft Store build are handled by the Microsoft Store.");
        if (!InstallationService.IsRunningInstalled())
            throw new InvalidOperationException("Updates are available only for the installed app.");
        if (!File.Exists(downloadedExecutablePath))
            throw new FileNotFoundException("The downloaded update executable was not found.", downloadedExecutablePath);

        var startInfo = new ProcessStartInfo
        {
            FileName = downloadedExecutablePath,
            WorkingDirectory = Path.GetDirectoryName(downloadedExecutablePath) ?? Path.GetTempPath(),
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add("--apply-update");
        startInfo.ArgumentList.Add("--parent-pid");
        startInfo.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        startInfo.ArgumentList.Add("--install-dir");
        startInfo.ArgumentList.Add(AppPaths.InstallDirectory);
        if (!launch) startInfo.ArgumentList.Add("--no-launch");
        Process.Start(startInfo);
    }

    public static int RunApplyUpdate(int parentPid, bool launch, string? installDirectory = null)
    {
        if (StoreMode.IsPackaged) return 0; // the Store updates the package itself; never apply a GitHub update
        try
        {
            InstallationService.WaitForProcessExit(parentPid, TimeSpan.FromSeconds(60));
            var directory = string.IsNullOrWhiteSpace(installDirectory) ? AppPaths.InstallDirectory : Path.GetFullPath(installDirectory);
            var source = AppPaths.CurrentExecutablePath;
            var target = Path.Combine(directory, AppInfo.ExecutableName);
            if (AppPaths.PathEquals(source, target))
                throw new InvalidOperationException("The update helper must run from its temporary download location.");
            if (!File.Exists(source)) throw new FileNotFoundException("The update helper executable was not found.", source);
            Version? previousVersion = null;
            if (File.Exists(target) && TryGetFileVersion(target, out var installedVersion)) previousVersion = installedVersion;

            InstallationService.CopyExecutable(source, target, TimeSpan.FromSeconds(60));
            InstallationService.CleanInstallDirectoryExcept(target, removeStrayFiles: AppPaths.PathEquals(directory, AppPaths.DefaultInstallDirectory));
            AppPaths.SetInstallLocation(directory);
            InstallationService.EnsureStartMenuShortcut(force: true);
            InstallationService.RegisterInstalledApp();
            try
            {
                WhatsNew.WritePendingUpdate(previousVersion);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Warn("WHATS_NEW_MARKER_FAILED: " + ex.Message);
            }
            AppLog.Info("UPDATE_APPLIED: " + target);
            if (launch) InstallationService.LaunchInstalled();
            return 0;
        }
        catch (Exception ex)
        {
            AppLog.Error("UPDATE_APPLY_FAILED: " + ex);
            MessageBox.Show(
                "The update could not be installed:" + Environment.NewLine + Environment.NewLine + ex.Message,
                AppInfo.Name,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            if (launch)
            {
                try
                {
                    if (File.Exists(AppPaths.InstalledExePath)) InstallationService.LaunchInstalled();
                }
                catch
                {
                    // If the old version cannot start either, the user still sees the update error above.
                }
            }
            return 1;
        }
    }

    public static void CleanupLeftovers()
    {
        try
        {
            var temp = Path.GetTempPath();
            var cutoff = DateTime.UtcNow.AddDays(-1);
            foreach (var pattern in new[] { "HexVoiceAssistant-update-*", "HexVoiceAssistant-uninstall-*" })
            {
                foreach (var directory in Directory.EnumerateDirectories(temp, pattern))
                {
                    try
                    {
                        if (Directory.GetLastWriteTimeUtc(directory) < cutoff) Directory.Delete(directory, recursive: true);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    public static string? FindExpectedSha256(string checksumsText, string assetName)
    {
        foreach (var rawLine in checksumsText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (line.Length == 0) continue;
            var parts = line.Split(new[] { ' ', '\t' }, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2) continue;
            var hash = parts[0].Trim();
            var fileName = parts[1].Trim().TrimStart('*').Trim();
            if (!string.Equals(fileName, assetName, StringComparison.OrdinalIgnoreCase)) continue;
            return IsSha256(hash) ? hash.ToUpperInvariant() : null;
        }
        return null;
    }

    public static bool IsSha256(string value) => value.Length == 64 && value.All(Uri.IsHexDigit);

    public static void EnsureDownloadedVersionMatches(string path, Version expectedVersion)
    {
        if (!TryGetFileVersion(path, out var actualVersion))
            throw new InvalidDataException("The downloaded update does not contain a readable version.");
        var expected = VersionUtil.Normalize(expectedVersion);
        if (VersionUtil.Normalize(actualVersion) != expected)
            throw new InvalidDataException($"The downloaded update reports version {actualVersion}, but the release is {expected}.");
    }

    public static bool TryGetFileVersion(string path, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            if (VersionUtil.TryParseTag(info.FileVersion, out version)) return true;
            if (VersionUtil.TryParseTag(info.ProductVersion, out version)) return true;
            version = new Version(0, 0, 0, 0);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    private static string? NormalizeDigest(string? digest)
    {
        if (string.IsNullOrWhiteSpace(digest)) return null;
        var trimmed = digest.Trim();
        const string prefix = "sha256:";
        if (!trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        var hash = trimmed[prefix.Length..];
        return IsSha256(hash) ? hash.ToUpperInvariant() : null;
    }

    private static HttpClient CreateApiClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.UserAgent);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    private static HttpClient CreateDownloadClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.UserAgent);
        return client;
    }

    private static void CleanupStaging(string stagingDirectory)
    {
        try
        {
            if (Directory.Exists(stagingDirectory)) Directory.Delete(stagingDirectory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private sealed class ReleaseInfo
    {
        [JsonPropertyName("tag_name")] public string? TagName { get; set; }
        [JsonPropertyName("html_url")] public string? HtmlUrl { get; set; }
        [JsonPropertyName("draft")] public bool Draft { get; set; }
        [JsonPropertyName("prerelease")] public bool Prerelease { get; set; }
        [JsonPropertyName("assets")] public List<ReleaseAsset>? Assets { get; set; }
    }

    private sealed class ReleaseAsset
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("browser_download_url")] public string? BrowserDownloadUrl { get; set; }
        [JsonPropertyName("digest")] public string? Digest { get; set; }
    }
}
