using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace HexVoiceAssistant;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

internal sealed class AppSettings
{
    public string Theme { get; set; } = "System";
    public bool MinimizeToTray { get; set; } = true;
    public bool StartAssistantOnLaunch { get; set; } = false;
}

internal sealed class GitHubRelease
{
    [JsonPropertyName("tag_name")] public string? TagName { get; set; }
    [JsonPropertyName("html_url")] public string? HtmlUrl { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("target_commitish")] public string? TargetCommitish { get; set; }
}

internal sealed class MainForm : Form
{
    private const string AppVersion = "0.5.0";
    private readonly string _settingsPath;
    private readonly string _dataRoot;
    private readonly string _configPath;
    private readonly string _logPath;
    private readonly string _engineLogPath;
    private readonly Button _startButton = new() { Text = "Start assistant", Width = 150, Height = 42 };
    private readonly Button _stopButton = new() { Text = "Stop assistant", Width = 150, Height = 42, Enabled = false };
    private readonly Button _updateButton = new() { Text = "Update now", Width = 150, Height = 36 };
    private readonly Button _logsButton = new() { Text = "Open logs", Width = 110, Height = 36 };
    private readonly Button _configButton = new() { Text = "Edit commands", Width = 130, Height = 36 };
    private readonly Label _status = new() { AutoSize = true, Text = "Assistant stopped", Font = new Font("Segoe UI", 11, FontStyle.Bold) };
    private readonly Label _detail = new() { AutoSize = true, Text = "Start the assistant to begin using voice commands.", ForeColor = Color.DimGray };
    private readonly Label _updateStatus = new() { AutoSize = true, Text = "Update checker is ready." };
    private readonly ComboBox _themeBox = new() { Width = 140, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox _trayCheck = new() { Text = "Minimise to system tray when closed", AutoSize = true, Checked = true };
    private readonly CheckBox _startCheck = new() { Text = "Start assistant when this app opens", AutoSize = true };
    private readonly NotifyIcon _tray;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private Process? _engine;
    private AppSettings _settings = new();
    private bool _reallyExit;

    public MainForm()
    {
        Text = "Hex Voice Assistant";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(650, 500);
        Size = new Size(760, 540);
        Font = new Font("Segoe UI", 9F);
        BackColor = Color.FromArgb(246, 247, 250);

        _dataRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HexVoiceAssistant");
        Directory.CreateDirectory(_dataRoot);
        _settingsPath = Path.Combine(_dataRoot, "app-settings.json");
        _configPath = Path.Combine(_dataRoot, "applications.json");
        if (!File.Exists(_configPath))
        {
            var bundledConfig = Path.Combine(AppContext.BaseDirectory, "config", "applications.json");
            if (File.Exists(bundledConfig)) File.Copy(bundledConfig, _configPath);
        }
        _logPath = Path.Combine(_dataRoot, "logs");
        _engineLogPath = Path.Combine(_logPath, "desktop-engine.log");
        Directory.CreateDirectory(_logPath);
        LoadSettings();

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open Hex Voice Assistant", null, (_, _) => RestoreFromTray());
        menu.Items.Add("Start assistant", null, (_, _) => StartEngine());
        menu.Items.Add("Stop assistant", null, (_, _) => StopEngine());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApplication());
        _tray = new NotifyIcon
        {
            Text = "Hex Voice Assistant",
            Icon = SystemIcons.Application,
            ContextMenuStrip = menu,
            Visible = true
        };
        _tray.DoubleClick += (_, _) => RestoreFromTray();

        BuildLayout();
        ApplyTheme();
        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
        _timer.Tick += (_, _) => RefreshEngineState();
        _timer.Start();
        FormClosing += OnFormClosing;

        if (_settings.StartAssistantOnLaunch)
            Shown += (_, _) => StartEngine();
    }

    private void BuildLayout()
    {
        var outer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(26), ColumnCount = 1,
            RowCount = 6, BackColor = BackColor
        };
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 100));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
        outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 105));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        Controls.Add(outer);

        var heading = new Panel { Dock = DockStyle.Fill };
        var title = new Label { Text = "Hex Voice Assistant", Font = new Font("Segoe UI", 20, FontStyle.Bold), AutoSize = true, Location = new Point(0, 0) };
        var version = new Label { Text = "Windows desktop · v" + AppVersion, AutoSize = true, ForeColor = Color.Gray, Location = new Point(2, 39) };
        heading.Controls.Add(title); heading.Controls.Add(version);
        outer.Controls.Add(heading, 0, 0);

        var statusCard = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(18), BorderStyle = BorderStyle.FixedSingle };
        _status.Location = new Point(18, 16);
        _detail.Location = new Point(18, 49);
        statusCard.Controls.Add(_status); statusCard.Controls.Add(_detail);
        outer.Controls.Add(statusCard, 0, 1);

        var controls = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, 13, 0, 0) };
        StylePrimary(_startButton); StyleSecondary(_stopButton);
        _startButton.Click += (_, _) => StartEngine();
        _stopButton.Click += (_, _) => StopEngine();
        controls.Controls.Add(_startButton); controls.Controls.Add(_stopButton);
        outer.Controls.Add(controls, 0, 2);

        var help = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(18), BorderStyle = BorderStyle.FixedSingle };
        var helpTitle = new Label { Text = "Voice controls", Font = new Font("Segoe UI", 11, FontStyle.Bold), AutoSize = true, Location = new Point(18, 14) };
        var helpText = new Label
        {
            Text = "Hold Ctrl + Left Alt while speaking, then release either key to send your command.\r\nExamples: “Open Discord”, “OP Auto Clicker”, “Minimise this window”, “Restore all windows”.",
            AutoSize = true, MaximumSize = new Size(650, 0), Location = new Point(18, 44), ForeColor = Color.DimGray
        };
        help.Controls.Add(helpTitle); help.Controls.Add(helpText);
        outer.Controls.Add(help, 0, 3);

        var settingsPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(14), BorderStyle = BorderStyle.FixedSingle, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoScroll = true };
        var updateTitle = new Label { Text = "Updates & preferences", Font = new Font("Segoe UI", 10, FontStyle.Bold), AutoSize = true, Location = new Point(14, 10) };
        _themeBox.Items.AddRange(new object[] { "System", "Light", "Dark" });
        _themeBox.SelectedItem = _settings.Theme;
        _themeBox.Location = new Point(14, 40);
        _updateButton.Location = new Point(170, 38);
        _updateButton.Click += async (_, _) => await UpdateNow();
        _updateStatus.Location = new Point(14, 79);
        _trayCheck.Location = new Point(14, 72);
        _trayCheck.Checked = _settings.MinimizeToTray;
        _startCheck.Location = new Point(14, 96);
        _startCheck.Checked = _settings.StartAssistantOnLaunch;
        _themeBox.SelectedIndexChanged += (_, _) => { SaveSettingsFromUi(); ApplyTheme(); };
        _trayCheck.CheckedChanged += (_, _) => SaveSettingsFromUi();
        _startCheck.CheckedChanged += (_, _) => SaveSettingsFromUi();
        settingsPanel.Controls.Add(updateTitle); settingsPanel.Controls.Add(_themeBox);
        settingsPanel.Controls.Add(_updateButton); settingsPanel.Controls.Add(_updateStatus);
        settingsPanel.Controls.Add(_trayCheck); settingsPanel.Controls.Add(_startCheck);
        outer.Controls.Add(settingsPanel, 0, 4);

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(0, 2, 0, 0) };
        _logsButton.Click += (_, _) => OpenPath(_logPath);
        _configButton.Click += (_, _) => OpenPath(_configPath);
        bottom.Controls.Add(_logsButton); bottom.Controls.Add(_configButton);
        outer.Controls.Add(bottom, 0, 5);
    }

    private static void StylePrimary(Button b)
    {
        b.BackColor = Color.FromArgb(45, 93, 180); b.ForeColor = Color.White;
        b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderSize = 0;
        b.Font = new Font("Segoe UI", 10, FontStyle.Bold);
    }
    private static void StyleSecondary(Button b)
    {
        b.BackColor = Color.FromArgb(232, 235, 241); b.ForeColor = Color.FromArgb(40, 45, 55);
        b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderSize = 0;
        b.Font = new Font("Segoe UI", 10, FontStyle.Bold);
    }

    private void LoadSettings()
    {
        try
        {
            if (File.Exists(_settingsPath))
                _settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_settingsPath)) ?? new();
        }
        catch { _settings = new(); }
    }

    private void SaveSettingsFromUi()
    {
        _settings.Theme = _themeBox.SelectedItem?.ToString() ?? "System";
        _settings.MinimizeToTray = _trayCheck.Checked;
        _settings.StartAssistantOnLaunch = _startCheck.Checked;
        try { File.WriteAllText(_settingsPath, JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) { _updateStatus.Text = "Couldn't save settings: " + ex.Message; }
    }

    private void ApplyTheme()
    {
        var dark = _settings.Theme == "Dark" || (_settings.Theme == "System" &&
            string.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1)?.ToString(), "0", StringComparison.Ordinal));
        BackColor = dark ? Color.FromArgb(32, 33, 36) : Color.FromArgb(246, 247, 250);
        ForeColor = dark ? Color.Gainsboro : Color.FromArgb(35, 38, 44);
        foreach (Control control in Controls) ApplyThemeToControl(control, dark);
    }

    private void OnSystemPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General && IsHandleCreated)
            BeginInvoke(ApplyTheme);
    }

    private static void ApplyThemeToControl(Control control, bool dark)
    {
        if (control is Panel or TableLayoutPanel or FlowLayoutPanel)
        {
            var card = control is Panel panel && panel.BorderStyle == BorderStyle.FixedSingle;
            control.BackColor = dark
                ? (card ? Color.FromArgb(45, 47, 52) : Color.FromArgb(32, 33, 36))
                : (card ? Color.White : Color.FromArgb(246, 247, 250));
        }
        if (control is Label or CheckBox)
            control.ForeColor = dark ? Color.Gainsboro : Color.FromArgb(35, 38, 44);
        if (control is TextBox or ComboBox)
        {
            control.BackColor = dark ? Color.FromArgb(52, 54, 58) : Color.White;
            control.ForeColor = dark ? Color.Gainsboro : Color.FromArgb(35, 38, 44);
        }
        foreach (Control child in control.Controls) ApplyThemeToControl(child, dark);
    }

    private void StartEngine()
    {
        if (_engine is { HasExited: false }) return;
        var script = Path.Combine(AppContext.BaseDirectory, "engine", "Start-VoiceAssistant.ps1");
        if (!File.Exists(script))
        {
            MessageBox.Show("Assistant engine not found:\r\n" + script, "Missing files", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        try
        {
            Directory.CreateDirectory(_logPath);
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + script + "\"",
                WorkingDirectory = Path.GetDirectoryName(script)!,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            psi.Environment["HEX_VOICE_CONFIG"] = _configPath;
            psi.Environment["HEX_VOICE_DATA"] = _dataRoot;
            _engine = new Process { StartInfo = psi, EnableRaisingEvents = true };
            _engine.OutputDataReceived += (_, e) => AppendEngineLog(e.Data);
            _engine.ErrorDataReceived += (_, e) => AppendEngineLog(e.Data);
            _engine.Exited += (_, _) => BeginInvoke(() => RefreshEngineState());
            _engine.Start();
            _engine.BeginOutputReadLine();
            _engine.BeginErrorReadLine();
            _status.Text = "Assistant starting…";
            _detail.Text = "Hex CLI is being checked. The engine runs in the background.";
            _startButton.Enabled = false;
            _stopButton.Enabled = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show("Couldn't start the assistant:\r\n" + ex.Message, "Start error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void AppendEngineLog(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        try { File.AppendAllText(_engineLogPath, $"[{DateTime.Now:HH:mm:ss}] {line}{Environment.NewLine}"); } catch { }
    }

    private void StopEngine()
    {
        try
        {
            if (_engine is { HasExited: false })
                _engine.Kill(entireProcessTree: true);
        }
        catch (Exception ex) { _detail.Text = "Stop error: " + ex.Message; }
        RefreshEngineState();
    }

    private void RefreshEngineState()
    {
        var running = _engine is { HasExited: false };
        _startButton.Enabled = !running;
        _stopButton.Enabled = running;
        _status.Text = running ? "Assistant running" : "Assistant stopped";
        _status.ForeColor = running ? Color.FromArgb(32, 135, 83) : Color.FromArgb(65, 70, 80);
        if (!running)
        {
            _detail.Text = "Start the assistant to begin using voice commands.";
            return;
        }

        try
        {
            if (File.Exists(_engineLogPath))
            {
                var lines = File.ReadLines(_engineLogPath).TakeLast(8).ToArray();
                var recent = string.Join("  ·  ", lines);
                _detail.Text = recent.Length > 160 ? recent[^160..] : recent;
            }
            else _detail.Text = "Listening for Ctrl + Left Alt.";
        }
        catch { _detail.Text = "Running in the background."; }
    }

    private async Task UpdateNow()
    {
        SaveSettingsFromUi();
        const string repo = "Revolx/HexVoiceAssistant";

        _updateButton.Enabled = false;
        _updateStatus.Text = "Checking for updates…";
        try
        {
            using var client = new HttpClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("HexVoiceAssistant-Updater/" + AppVersion);
            client.Timeout = TimeSpan.FromSeconds(12);
            var url = "https://api.github.com/repos/" + repo + "/releases/latest";
            using var response = await client.GetAsync(url);
            if (!response.IsSuccessStatusCode)
            {
                _updateStatus.Text = response.StatusCode == System.Net.HttpStatusCode.NotFound
                    ? "Repository or published release not found. Check owner/name."
                    : "GitHub returned " + (int)response.StatusCode + ". Try again later.";
                return;
            }
            var json = await response.Content.ReadAsStringAsync();
            var release = JsonSerializer.Deserialize<GitHubRelease>(json);
            var latestText = (release?.TagName ?? "").TrimStart('v', 'V');
            if (Version.TryParse(latestText, out var latest) && Version.TryParse(AppVersion, out var current))
            {
                if (latest > current)
                {
                    await DownloadAndApplyUpdate(repo, release!, latest);
                }
                else _updateStatus.Text = $"You're up to date (latest release {release!.TagName}).";
            }
            else _updateStatus.Text = "Found a release, but its tag must look like v0.5.1.";
        }
        catch (Exception ex) { _updateStatus.Text = "Update check failed: " + ex.Message; }
        finally { _updateButton.Enabled = true; }
    }

    private async Task DownloadAndApplyUpdate(string repo, GitHubRelease release, Version version)
    {
        if (_engine is { HasExited: false })
        {
            _updateStatus.Text = "Stop the assistant before updating.";
            return;
        }

        var tag = Uri.EscapeDataString(release.TagName ?? "");
        var staging = Path.Combine(Path.GetTempPath(), "HexVoiceAssistant-update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        var root = Path.Combine(staging, "files");
        Directory.CreateDirectory(root);
        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("HexVoiceAssistant-Updater/" + AppVersion);
        var commitUrl = $"https://api.github.com/repos/{repo}/commits/{tag}";
        using var commitResponse = await client.GetAsync(commitUrl);
        commitResponse.EnsureSuccessStatusCode();
        using var commitJson = JsonDocument.Parse(await commitResponse.Content.ReadAsStringAsync());
        var commitSha = commitJson.RootElement.GetProperty("sha").GetString() ?? throw new InvalidDataException("GitHub release tag has no commit SHA.");

        var statePath = Path.Combine(_dataRoot, "update-state.json");
        string? installedSha = null;
        if (File.Exists(statePath))
        {
            using var state = JsonDocument.Parse(await File.ReadAllTextAsync(statePath));
            if (state.RootElement.TryGetProperty("commit", out var oldSha)) installedSha = oldSha.GetString();
        }
        if (string.IsNullOrEmpty(installedSha))
        {
            var latestFilesUrl = $"https://api.github.com/repos/{repo}/git/trees/{commitSha}?recursive=1";
            using var treeResponse = await client.GetAsync(latestFilesUrl);
            treeResponse.EnsureSuccessStatusCode();
            using var treeJson = JsonDocument.Parse(await treeResponse.Content.ReadAsStringAsync());
            var initialFiles = treeJson.RootElement.GetProperty("tree").EnumerateArray()
                .Where(f => f.GetProperty("type").GetString() == "blob")
                .Select(f => new { Path = f.GetProperty("path").GetString()!, Sha = f.GetProperty("sha").GetString()! })
                .Where(f => IsUpdateablePath(f.Path)).ToList();
            foreach (var file in initialFiles)
                await FetchBlobToStage(client, repo, file.Path, file.Sha, root);
            await File.WriteAllTextAsync(Path.Combine(staging, "update-state.json"), JsonSerializer.Serialize(new { commit = commitSha, version = version.ToString() }));
            await LaunchApplyUpdate(staging);
            return;
        }

        _updateStatus.Text = "Finding changed files…";
        var compareUrl = $"https://api.github.com/repos/{repo}/compare/{installedSha}...{commitSha}";
        using var compareResponse = await client.GetAsync(compareUrl);
        compareResponse.EnsureSuccessStatusCode();
        using var compare = JsonDocument.Parse(await compareResponse.Content.ReadAsStringAsync());
        var files = compare.RootElement.GetProperty("files").EnumerateArray()
            .Where(f => f.GetProperty("status").GetString() is "added" or "modified" or "renamed")
            .Select(f => new { Path = f.GetProperty("filename").GetString()!, Sha = f.GetProperty("sha").GetString()! })
            .Where(f => IsUpdateablePath(f.Path)).ToList();
        if (files.Count == 0)
        {
            _updateStatus.Text = $"Release {release.TagName} has no updateable app files.";
            return;
        }

        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];
            _updateStatus.Text = $"Fetching changed files ({i + 1}/{files.Count})…";
            await FetchBlobToStage(client, repo, file.Path, file.Sha, root);
        }

        await File.WriteAllTextAsync(Path.Combine(staging, "update-state.json"), JsonSerializer.Serialize(new { commit = commitSha, version = version.ToString() }));

        await LaunchApplyUpdate(staging);
    }

    private async Task FetchBlobToStage(HttpClient client, string repo, string path, string sha, string root)
    {
        var blobUrl = $"https://api.github.com/repos/{repo}/git/blobs/{sha}";
        using var blobResponse = await client.GetAsync(blobUrl);
        blobResponse.EnsureSuccessStatusCode();
        using var blob = JsonDocument.Parse(await blobResponse.Content.ReadAsStringAsync());
        if (blob.RootElement.GetProperty("encoding").GetString() != "base64") return;
        var bytes = Convert.FromBase64String(blob.RootElement.GetProperty("content").GetString()!.Replace("\n", ""));
        var destination = SafeCombine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        await File.WriteAllBytesAsync(destination, bytes);
    }

    private async Task LaunchApplyUpdate(string staging)
    {
        var updater = Path.Combine(AppContext.BaseDirectory, "Apply-Update.ps1");
        if (!File.Exists(updater))
            throw new FileNotFoundException("The update helper is missing from this installation.", updater);

        var psi = new ProcessStartInfo("powershell.exe")
        {
            Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + updater + "\" -StagingPath \"" + staging + "\" -InstallPath \"" + AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar) + "\" -DataPath \"" + _dataRoot + "\" -ProcessId " + Environment.ProcessId,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        Process.Start(psi);
        _reallyExit = true;
        Close();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        var dataPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var installPath = Path.Combine(dataPath, "Programs", "HexVoiceAssistant");
        if (Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar).Equals(installPath, StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            var setupScript = Path.Combine(AppContext.BaseDirectory, "Install-PerUser.ps1");
            if (!File.Exists(setupScript)) throw new FileNotFoundException("The per-user installer is missing.", setupScript);
            var setup = new ProcessStartInfo("powershell.exe")
            {
                Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + setupScript + "\" -SourcePath \"" + AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar) + "\" -InstallPath \"" + installPath + "\" -ProcessId " + Environment.ProcessId,
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
            };
            Process.Start(setup);
            _reallyExit = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show("Couldn't install Hex Voice Assistant for this Windows user:\r\n" + ex.Message, "Setup error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static bool IsUpdateablePath(string path) =>
        !path.StartsWith('/') && !path.Contains('\\') &&
        !path.Split('/').Any(part => part is ".." or ".") &&
        !path.StartsWith(".git/", StringComparison.OrdinalIgnoreCase) &&
        !path.StartsWith("DesktopApp/bin/", StringComparison.OrdinalIgnoreCase) &&
        !path.StartsWith("DesktopApp/obj/", StringComparison.OrdinalIgnoreCase) &&
        !path.StartsWith("DesktopApp/publish/", StringComparison.OrdinalIgnoreCase) &&
        (path.StartsWith("DesktopApp/", StringComparison.OrdinalIgnoreCase) ||
         path.StartsWith("config/", StringComparison.OrdinalIgnoreCase) ||
         Path.GetFileName(path).EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) ||
         Path.GetFileName(path).EndsWith(".bat", StringComparison.OrdinalIgnoreCase) ||
         Path.GetFileName(path).Equals("README.md", StringComparison.OrdinalIgnoreCase));

    private static string SafeCombine(string root, string relativePath)
    {
        var fullRoot = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("GitHub returned an unsafe update path.");
        return fullPath;
    }

    private void OpenPath(string path)
    {
        try
        {
            if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                Process.Start(new ProcessStartInfo("notepad.exe", "\"" + path + "\"") { UseShellExecute = false, CreateNoWindow = true });
            else
            {
                Directory.CreateDirectory(path);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
            }
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Open error"); }
    }

    private void RestoreFromTray()
    {
        Show(); WindowState = FormWindowState.Normal; Activate();
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_reallyExit && _settings.MinimizeToTray && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true; Hide();
            _tray.ShowBalloonTip(1800, "Hex Voice Assistant", "Still running in the system tray.", ToolTipIcon.Info);
        }
        else
        {
            _timer.Stop();
            StopEngine();
            _tray.Visible = false;
            _tray.Dispose();
        }
    }

    private void ExitApplication()
    {
        _reallyExit = true;
        Close();
    }
}
