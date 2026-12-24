using System.Drawing;
using System.Windows.Forms;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests.Pro;

/// <summary>
/// Dialog-level checks run on an STA thread without showing a modal window: stable control names and accessible
/// names, loaded values, inline validation (no save on invalid input), a successful save round-trip, disabled
/// persistence, a friendly corrupt-file constructor failure, and an inline write-failure message.
/// </summary>
public sealed class ProAlertsDialogTests
{
    private static readonly ThemePalette Palette = ThemeCatalog.Resolve("Dark", systemPrefersDark: true);

    [Fact]
    public void Dialog_LoadsSettings_AndExposesStableControlNamesAndAccessibleNames()
    {
        StaRunner.Run(() =>
        {
            using var temp = new TempDirectory();
            var store = new AlertSettingsStore(temp.File("alerts.json"));
            store.Save(new SystemAlertSettings { Enabled = true, CpuPercent = 81, MemoryPercent = 82, DiskFreePercent = 23, CooldownMinutes = 44 });
            using var owner = new Form();
            using var dialog = new ProAlertsDialog(owner, Palette, store);

            Assert.Equal("System alerts - Hex Voice Assistant", dialog.Text);
            Assert.False(dialog.ShowInTaskbar);
            Assert.True(dialog.TopMost);
            Assert.Equal(FormBorderStyle.FixedDialog, dialog.FormBorderStyle);
            Assert.False(dialog.Saved);

            var toggle = Find<ToggleSwitch>(dialog, ProAlertsDialog.EnableAlertsControlName);
            Assert.Equal("Enable system alerts", toggle.AccessibleName);
            Assert.True(toggle.Checked);

            var cpu = Find<ModernTextBox>(dialog, ProAlertsDialog.CpuThresholdControlName);
            Assert.Equal("CPU alert threshold", cpu.AccessibleName);
            Assert.Equal("CPU alert threshold", cpu.Editor.AccessibleName);
            Assert.Equal("81", cpu.Text);

            var memory = Find<ModernTextBox>(dialog, ProAlertsDialog.MemoryThresholdControlName);
            Assert.Equal("Memory alert threshold", memory.AccessibleName);
            Assert.Equal("Memory alert threshold", memory.Editor.AccessibleName);
            Assert.Equal("82", memory.Text);

            var disk = Find<ModernTextBox>(dialog, ProAlertsDialog.DiskThresholdControlName);
            Assert.Equal("Low disk space threshold", disk.AccessibleName);
            Assert.Equal("Low disk space threshold", disk.Editor.AccessibleName);
            Assert.Equal("23", disk.Text);

            var cooldown = Find<ModernTextBox>(dialog, ProAlertsDialog.CooldownMinutesControlName);
            Assert.Equal("Alert cooldown (minutes)", cooldown.AccessibleName);
            Assert.Equal("Alert cooldown (minutes)", cooldown.Editor.AccessibleName);
            Assert.Equal("44", cooldown.Text);

            var save = Find<ModernButton>(dialog, ProAlertsDialog.SaveButtonControlName);
            Assert.Equal("Save", save.Text);
            Assert.Equal("Save", save.AccessibleName);
            var cancel = Find<ModernButton>(dialog, ProAlertsDialog.CancelButtonControlName);
            Assert.Equal("Cancel", cancel.Text);
            Assert.Equal("Cancel", cancel.AccessibleName);
            Assert.Same(save, dialog.AcceptButton);
            Assert.Same(cancel, dialog.CancelButton);

            foreach (var errorName in new[]
            {
                ProAlertsDialog.CpuThresholdErrorControlName,
                ProAlertsDialog.MemoryThresholdErrorControlName,
                ProAlertsDialog.DiskThresholdErrorControlName,
                ProAlertsDialog.CooldownMinutesErrorControlName,
                ProAlertsDialog.SaveErrorControlName,
            })
            {
                var error = Find<Label>(dialog, errorName);
                Assert.Equal(string.Empty, error.Text);
            }

            var labels = AllControls(dialog).OfType<Label>().Select(label => label.Text).ToList();
            Assert.Contains("Enable system alerts", labels);
            Assert.Contains("CPU alert threshold", labels);
            Assert.Contains("Memory alert threshold", labels);
            Assert.Contains("Low disk space threshold", labels);
            Assert.Contains("Alert cooldown (minutes)", labels);
            Assert.Contains(labels, text => text.Contains("Alerts appear as tray notifications while Hex Voice Assistant is running.", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void TrySave_InvalidInput_BlocksSave_ShowsInlineErrors_AndClearsThemAsFieldsAreFixed()
    {
        StaRunner.Run(() =>
        {
            using var temp = new TempDirectory();
            var path = temp.File("alerts.json");
            var store = new AlertSettingsStore(path);
            using var owner = new Form();
            using var dialog = new ProAlertsDialog(owner, Palette, store);
            var cpu = Find<ModernTextBox>(dialog, ProAlertsDialog.CpuThresholdControlName);
            var memory = Find<ModernTextBox>(dialog, ProAlertsDialog.MemoryThresholdControlName);
            var disk = Find<ModernTextBox>(dialog, ProAlertsDialog.DiskThresholdControlName);
            var cooldown = Find<ModernTextBox>(dialog, ProAlertsDialog.CooldownMinutesControlName);
            var cpuError = Find<Label>(dialog, ProAlertsDialog.CpuThresholdErrorControlName);
            var memoryError = Find<Label>(dialog, ProAlertsDialog.MemoryThresholdErrorControlName);
            var diskError = Find<Label>(dialog, ProAlertsDialog.DiskThresholdErrorControlName);
            var cooldownError = Find<Label>(dialog, ProAlertsDialog.CooldownMinutesErrorControlName);
            var saveError = Find<Label>(dialog, ProAlertsDialog.SaveErrorControlName);

            cpu.Text = "0";
            memory.Text = "abc";
            disk.Text = "101";
            cooldown.Text = "0";

            Assert.False(dialog.TrySave());

            Assert.False(dialog.Saved);
            Assert.False(File.Exists(path));
            Assert.Equal("CPU threshold must be between 1 and 100.", cpuError.Text);
            Assert.Equal("Memory threshold must be a whole number from 1 to 100.", memoryError.Text);
            Assert.Equal("Low disk threshold must be between 1 and 100 % free.", diskError.Text);
            Assert.Equal("Cooldown must be between 1 and 1440 minutes.", cooldownError.Text);
            Assert.Equal("Check the highlighted values and try again.", saveError.Text);

            // After a failed save the inline validation is live: fixing one field clears that field's error.
            cpu.Text = "70";
            Assert.Equal(string.Empty, cpuError.Text);
            Assert.Equal("Memory threshold must be a whole number from 1 to 100.", memoryError.Text);

            memory.Text = "80";
            disk.Text = "20";
            cooldown.Text = "30";
            Assert.True(dialog.TrySave());

            Assert.True(dialog.Saved);
            Assert.Equal(DialogResult.OK, dialog.DialogResult);
            Assert.Equal(
                new SystemAlertSettings { Enabled = false, CpuPercent = 70, MemoryPercent = 80, DiskFreePercent = 20, CooldownMinutes = 30 },
                store.Load());
        });
    }

    [Fact]
    public void TrySave_WithAlertsEnabled_WritesEveryField_AndMarksSaved()
    {
        StaRunner.Run(() =>
        {
            using var temp = new TempDirectory();
            var path = temp.File("alerts.json");
            var store = new AlertSettingsStore(path);
            using var owner = new Form();
            using var dialog = new ProAlertsDialog(owner, Palette, store);
            Find<ToggleSwitch>(dialog, ProAlertsDialog.EnableAlertsControlName).Checked = true;
            Find<ModernTextBox>(dialog, ProAlertsDialog.CpuThresholdControlName).Text = "75";
            Find<ModernTextBox>(dialog, ProAlertsDialog.MemoryThresholdControlName).Text = "80";
            Find<ModernTextBox>(dialog, ProAlertsDialog.DiskThresholdControlName).Text = "20";
            Find<ModernTextBox>(dialog, ProAlertsDialog.CooldownMinutesControlName).Text = "30";

            Assert.True(dialog.TrySave());

            Assert.True(dialog.Saved);
            Assert.Equal(DialogResult.OK, dialog.DialogResult);
            Assert.Equal(
                new SystemAlertSettings { Enabled = true, CpuPercent = 75, MemoryPercent = 80, DiskFreePercent = 20, CooldownMinutes = 30 },
                store.Load());
        });
    }

    [Fact]
    public void TrySave_WithTheToggleOff_PersistsDisabledAndStillValidatesAndStoresTheNumbers()
    {
        StaRunner.Run(() =>
        {
            using var temp = new TempDirectory();
            var store = new AlertSettingsStore(temp.File("alerts.json"));
            using var owner = new Form();
            using var dialog = new ProAlertsDialog(owner, Palette, store);
            Assert.False(Find<ToggleSwitch>(dialog, ProAlertsDialog.EnableAlertsControlName).Checked);
            Find<ModernTextBox>(dialog, ProAlertsDialog.CpuThresholdControlName).Text = "65";
            Find<ModernTextBox>(dialog, ProAlertsDialog.MemoryThresholdControlName).Text = "70";
            Find<ModernTextBox>(dialog, ProAlertsDialog.DiskThresholdControlName).Text = "12";
            Find<ModernTextBox>(dialog, ProAlertsDialog.CooldownMinutesControlName).Text = "5";

            Assert.True(dialog.TrySave());

            Assert.True(dialog.Saved);
            Assert.Equal(
                new SystemAlertSettings { Enabled = false, CpuPercent = 65, MemoryPercent = 70, DiskFreePercent = 12, CooldownMinutes = 5 },
                store.Load());
        });
    }

    [Fact]
    public void Constructor_WithACorruptAlertsFile_ThrowsTheStoresFriendlyInvalidDataException()
    {
        StaRunner.Run(() =>
        {
            using var temp = new TempDirectory();
            var path = temp.File("alerts.json");
            File.WriteAllText(path, "{ definitely not json");
            using var owner = new Form();
            var store = new AlertSettingsStore(path);

            var error = Assert.Throws<InvalidDataException>(() => new ProAlertsDialog(owner, Palette, store));

            Assert.Contains("saved alert settings", error.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("alerts.json", error.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Reset the alert settings to the defaults", error.Message);
        });
    }

    [Fact]
    public void TrySave_WhenTheStoreCannotBeWritten_ShowsTheFooterError_AndDoesNotMarkSaved()
    {
        StaRunner.Run(() =>
        {
            using var temp = new TempDirectory();
            var path = temp.File("alerts.json");
            Directory.CreateDirectory(path); // a directory at alerts.json makes the atomic move fail
            var store = new AlertSettingsStore(path);
            using var owner = new Form();
            using var dialog = new ProAlertsDialog(owner, Palette, store);
            Find<ModernTextBox>(dialog, ProAlertsDialog.CpuThresholdControlName).Text = "70";

            Assert.False(dialog.TrySave());

            Assert.False(dialog.Saved);
            Assert.NotEqual(DialogResult.OK, dialog.DialogResult);
            var saveError = Find<Label>(dialog, ProAlertsDialog.SaveErrorControlName);
            Assert.StartsWith("Could not save system alerts. ", saveError.Text);
            Assert.DoesNotContain("alerts.json", saveError.Text, StringComparison.OrdinalIgnoreCase);
            Assert.True(Directory.Exists(path)); // the path that blocked the save is untouched
        });
    }

    private static T Find<T>(ProAlertsDialog dialog, string name) where T : Control
    {
        var matches = dialog.Controls.Find(name, searchAllChildren: true);
        return Assert.IsType<T>(Assert.Single(matches));
    }

    private static IEnumerable<Control> AllControls(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (var descendant in AllControls(child)) yield return descendant;
        }
    }
}
