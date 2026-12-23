using System.Text.Json;
using System.Windows.Forms;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Off-screen (never shown) ProProfilesDialog tests on a dedicated STA thread. The file-picker seams are
/// environment driven so no SaveFileDialog/OpenFileDialog is ever opened; confirmation dialogs are covered
/// by the service tests and the E2E harness (no modal dialogs here).
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public sealed class ProProfilesDialogTests
{
    private static readonly string[] RequiredButtonTexts =
    {
        "Save current commands as profile",
        "Apply profile",
        "Delete profile",
        "Export backup...",
        "Import backup...",
        "Close",
    };

    [Fact]
    public void Dialog_HasTheExpectedWindowSettingsAndAccessibleControls()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        using var quiet = new EnvVarScope("HEXVOICE_E2E_QUIET", null);

        StaThreadRunner.Run(() =>
        {
            using var owner = new Form();
            using var dialog = new ProProfilesDialog(owner, ThemeCatalog.Resolve("Dark", true));

            Assert.Equal("Command profiles & backup - " + AppInfo.Name, dialog.Text);
            Assert.Equal("Command profiles and backup", dialog.AccessibleName);
            Assert.Equal(FormStartPosition.CenterParent, dialog.StartPosition);
            Assert.False(dialog.ShowInTaskbar);
            Assert.False(dialog.MinimizeBox);
            Assert.False(dialog.MaximizeBox);
            Assert.Equal(FormBorderStyle.FixedDialog, dialog.FormBorderStyle);
            Assert.False(dialog.CommandsChanged);

            var buttons = Descendants(dialog).OfType<ModernButton>().ToArray();
            foreach (var text in RequiredButtonTexts)
            {
                var button = Assert.Single(buttons, candidate => candidate.Text == text);
                Assert.Equal(text, button.AccessibleName);
            }
            Assert.Same(dialog.CancelButton, buttons.Single(button => button.Text == "Close"));

            var list = Assert.Single(Descendants(dialog).OfType<ModernListBox>());
            Assert.Equal("Saved command profiles", list.AccessibleName);
            Assert.Equal("SavedProfilesList", list.Name);
            Assert.Empty(list.Items.Cast<object>());

            var nameBox = Assert.Single(Descendants(dialog).OfType<ModernTextBox>());
            Assert.Equal("Profile name", nameBox.AccessibleName);
            Assert.Equal("Profile name", nameBox.Editor.AccessibleName);
            Assert.Equal("ProfileNameBox", nameBox.Name);
            Assert.Equal(CommandProfileStore.MaxNameLength, nameBox.MaxLength);

            var labels = Descendants(dialog).OfType<Label>().Select(label => label.Text).ToArray();
            Assert.Contains(labels, text => text.Contains("Current commands: 3 commands", StringComparison.Ordinal));
            Assert.Contains(labels, text => text.StartsWith("No saved profiles yet", StringComparison.Ordinal));

            Assert.False(buttons.Single(button => button.Text == "Apply profile").Enabled);
            Assert.False(buttons.Single(button => button.Text == "Delete profile").Enabled);
            Assert.True(buttons.Single(button => button.Text == "Save current commands as profile").Enabled);
            Assert.True(buttons.Single(button => button.Text == "Export backup...").Enabled);
            Assert.True(buttons.Single(button => button.Text == "Import backup...").Enabled);
            Assert.True(buttons.Single(button => button.Text == "Close").Enabled);
        });
    }

    [Fact]
    public void Dialog_EnvSeamsReturnTheConfiguredPaths_WithoutOpeningFileDialogs()
    {
        using var root = new TempDataRoot();
        var exportPath = root.PathFor("seam-export.json");
        var importPath = root.PathFor("seam-import.json");
        using var exportScope = new EnvVarScope(ProProfilesDialog.BackupExportPathVariable, "  " + exportPath + "  ");
        using var importScope = new EnvVarScope(ProProfilesDialog.BackupImportPathVariable, importPath);

        StaThreadRunner.Run(() =>
        {
            using var owner = new Form();
            using var dialog = new ProProfilesDialog(owner, ThemeCatalog.Resolve("Dark", true));

            Assert.Equal(exportPath, dialog.ResolveExportPath());
            Assert.Equal(importPath, dialog.ResolveImportPath());
        });
    }

    [Fact]
    public void Dialog_ExportBackup_UsesTheEnvPath_WritesTheBackup_AndLogsWithoutContents()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        var exportPath = root.PathFor("seam-export.json");
        using var exportScope = new EnvVarScope(ProProfilesDialog.BackupExportPathVariable, exportPath);

        StaThreadRunner.Run(() =>
        {
            using var owner = new Form();
            using var dialog = new ProProfilesDialog(owner, ThemeCatalog.Resolve("Dark", true));

            dialog.ExportBackup();

            Assert.False(dialog.CommandsChanged);
            var labels = Descendants(dialog).OfType<Label>().Select(label => label.Text).ToArray();
            Assert.Contains(labels, text => text.StartsWith("Backup exported to " + exportPath, StringComparison.Ordinal));
            Assert.Contains(labels, text => text.Contains("3 commands", StringComparison.Ordinal));
        });

        Assert.True(File.Exists(exportPath));
        using var backup = JsonDocument.Parse(File.ReadAllText(exportPath));
        Assert.Equal("hexvoice-backup", backup.RootElement.GetProperty("format").GetString());
        Assert.Equal(3, backup.RootElement.GetProperty("files").GetProperty("applications").GetProperty("applications").EnumerateObject().Count());
        Assert.Equal(JsonValueKind.Null, backup.RootElement.GetProperty("files").GetProperty("profiles").ValueKind);

        var log = File.ReadAllText(AppPaths.ActivityLogPath);
        Assert.Contains("PRO_BACKUP_EXPORTED path=" + exportPath, log, StringComparison.Ordinal);
        Assert.Contains("files=applications", log, StringComparison.Ordinal);
        Assert.DoesNotContain("google chrome", log, StringComparison.Ordinal);
        Assert.DoesNotContain("\"applications\"", log, StringComparison.Ordinal);
    }

    [Fact]
    public void Dialog_SaveProfile_ValidatesTheName_AddsSelectsAndRefreshesTheProfile()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);

        StaThreadRunner.Run(() =>
        {
            using var owner = new Form();
            using var dialog = new ProProfilesDialog(owner, ThemeCatalog.Resolve("Dark", true));
            var nameBox = Descendants(dialog).OfType<ModernTextBox>().Single();
            var list = Descendants(dialog).OfType<ModernListBox>().Single();
            var apply = Descendants(dialog).OfType<ModernButton>().Single(button => button.Text == "Apply profile");
            var delete = Descendants(dialog).OfType<ModernButton>().Single(button => button.Text == "Delete profile");

            // A blank name is rejected inline and nothing is saved.
            nameBox.Text = "   ";
            dialog.SaveProfile();
            Assert.Empty(CommandProfileStore.List());
            Assert.Contains(Descendants(dialog).OfType<Label>(), label => label.Text.Contains("Enter a profile name", StringComparison.Ordinal));

            nameBox.Text = "  Work  ";
            dialog.SaveProfile();

            var saved = Assert.Single(CommandProfileStore.List());
            Assert.Equal("Work", saved.Name);
            Assert.Equal(3, saved.CommandCount);
            Assert.Equal(string.Empty, nameBox.Text);
            Assert.Equal("Work", Assert.Single(list.Items.Cast<object>()));
            Assert.Equal(0, list.SelectedIndex);
            Assert.True(apply.Enabled);
            Assert.True(delete.Enabled);
            Assert.False(dialog.CommandsChanged);
            var labels = Descendants(dialog).OfType<Label>().Select(label => label.Text).ToArray();
            Assert.Contains(labels, text => text.StartsWith("Saved 'Work'", StringComparison.Ordinal));
            Assert.Contains(labels, text => text.Contains("Selected: 3 commands", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void Dialog_ImportBackupFrom_ReplacesCommands_SetsCommandsChanged_RefreshesAndLogs()
    {
        string backupJson;
        using (var source = new TempDataRoot())
        {
            source.Write("applications.json", ProTestData.SampleApplicationsJson);
            source.Write("command-profiles.json", ProTestData.ProfilesJsonWithOneProfile("Work", "{\"Notepad\":\"notepad\"}"));
            var backupPath = source.PathFor("backup.json");
            BackupService.ExportToFile(backupPath);
            backupJson = File.ReadAllText(backupPath);
        }

        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.OtherApplicationsJson);
        var importPath = root.PathFor("in.json");
        File.WriteAllText(importPath, backupJson);

        StaThreadRunner.Run(() =>
        {
            using var owner = new Form();
            using var dialog = new ProProfilesDialog(owner, ThemeCatalog.Resolve("Dark", true));
            Assert.False(dialog.CommandsChanged);

            dialog.ImportBackupFrom(importPath);

            Assert.True(dialog.CommandsChanged);
            Assert.Equal(3, ConfigStore.LoadConfig().Applications.Count);
            Assert.Contains("Chrome", ConfigStore.LoadConfig().Applications.Keys);
            var list = Descendants(dialog).OfType<ModernListBox>().Single();
            Assert.Equal("Work", Assert.Single(list.Items.Cast<object>().Select(item => item.ToString())));
            Assert.Equal(0, list.SelectedIndex);
            var labels = Descendants(dialog).OfType<Label>().Select(label => label.Text).ToArray();
            Assert.Contains(labels, text => text.StartsWith("Backup imported: 3 commands, 1 profile.", StringComparison.Ordinal));
            Assert.Contains(labels, text => text.Contains("Current commands: 3 commands", StringComparison.Ordinal));
            Assert.True(Descendants(dialog).OfType<ModernButton>().Single(button => button.Text == "Apply profile").Enabled);
        });

        var log = File.ReadAllText(AppPaths.ActivityLogPath);
        Assert.Contains("PRO_BACKUP_IMPORTED path=" + importPath, log, StringComparison.Ordinal);
        Assert.Contains("files=applications,profiles", log, StringComparison.Ordinal);
        Assert.NotNull(Directory.GetDirectories(BackupService.BackupsDirectory, "pre-import-*"));
    }

    [Fact]
    public void Dialog_ImportBackupFrom_InvalidFile_ShowsTheError_AndLeavesCommandsChangedFalse()
    {
        using var root = new TempDataRoot();
        root.Write("applications.json", ProTestData.SampleApplicationsJson);
        var bad = root.PathFor("bad.json");
        File.WriteAllText(bad, "{}");
        var before = root.Read("applications.json");

        StaThreadRunner.Run(() =>
        {
            using var owner = new Form();
            using var dialog = new ProProfilesDialog(owner, ThemeCatalog.Resolve("Dark", true));

            dialog.ImportBackupFrom(bad);

            Assert.False(dialog.CommandsChanged);
            Assert.True(dialog.ClientSize.Height >= 690);
            var labels = Descendants(dialog).OfType<Label>().Select(label => label.Text).ToArray();
            Assert.Contains(labels, text => text.StartsWith("Could not import backup:", StringComparison.Ordinal));
            Assert.Contains(labels, text => text.Contains("Current commands: 3 commands", StringComparison.Ordinal));
            var close = Descendants(dialog).OfType<ModernButton>().Single(button => button.Text == "Close");
            Assert.True(close.Enabled);
        });

        Assert.Equal(before, root.Read("applications.json"));
        Assert.False(Directory.Exists(BackupService.BackupsDirectory));
        var log = File.ReadAllText(AppPaths.ActivityLogPath);
        Assert.Contains("PRO_BACKUP_IMPORT_FAILED", log, StringComparison.Ordinal);
        Assert.Contains("format", log, StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (var grandchild in Descendants(child)) yield return grandchild;
        }
    }
}
