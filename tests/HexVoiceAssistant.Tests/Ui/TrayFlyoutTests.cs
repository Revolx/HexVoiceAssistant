using System.Drawing;
using System.Windows.Forms;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.47 custom tray flyout: borderless tool-window presentation, the preserved action set/accessibility names, the
/// highlighted Open action, dynamic state tiles/Start-Stop/update label and theme application. The real restore/log
/// path is covered by tests/ui/harnesses/tray_flyout_run.ps1.
/// </summary>
public class TrayFlyoutTests
{
    private static TrayFlyoutState State(
        string status = "Stopped",
        TrayStatusTone tone = TrayStatusTone.Neutral,
        string edition = "Free",
        string mode = "Push-to-talk",
        string commands = "0",
        bool canStart = true,
        bool canStop = false,
        string update = "Check for updates",
        bool updateEnabled = false) =>
        new(status, tone, status, mode, edition, commands, canStart, canStop, update, updateEnabled, "v0.47-test");

    private static TrayButton Button(TrayFlyout flyout, string text) =>
        flyout.Controls.OfType<TrayButton>().Single(b => b.Text == text);

    [Fact]
    public void Flyout_IsABorderlessTopMostToolWindow_WithThePreservedActionSet()
    {
        StaThreadRunner.Run(() =>
        {
            using var flyout = new TrayFlyout(ThemeCatalog.Resolve("Dark", true), null, State());
            Assert.Equal(TrayFlyout.WindowTitle, flyout.Text);
            Assert.Equal("Hex Voice Assistant tray", flyout.Text);
            Assert.Equal(FormBorderStyle.None, flyout.FormBorderStyle);
            Assert.False(flyout.ShowInTaskbar);
            Assert.True(flyout.TopMost);
            Assert.Equal(new Size(520, 480), flyout.ClientSize); // 0.51: brightness + volume + Keep awake rows

            var texts = flyout.Controls.OfType<TrayButton>().Select(b => b.Text).ToList();
            foreach (var expected in new[] { "Open Hex Voice Assistant", "Start assistant", "Stop assistant", "Commands...", "Settings...", "Check for updates", "Exit" })
                Assert.Contains(expected, texts);
            // Footer: gear + refresh + X (icon-only; Text remains the accessible name).
            foreach (var expected in new[] { "Tray settings", "Refresh tray status", "Close tray menu" })
                Assert.Contains(expected, texts);
            // 0.50 brightness quick row: accessible down/up buttons plus the sun/value labels.
            Assert.Contains("Brightness down", texts);
            Assert.Contains("Brightness up", texts);
            // 0.51 volume quick row buttons (mute text flips to Unmute when muted).
            Assert.Contains("Volume down", texts);
            Assert.Contains("Volume up", texts);
            Assert.Contains("Mute", texts);
            Assert.Equal(15, flyout.Controls.OfType<TrayButton>().Count());
            Assert.True(Button(flyout, "Open Hex Voice Assistant").Highlighted);
            Assert.False(Button(flyout, "Commands...").Highlighted);
            Assert.Equal("Open Hex Voice Assistant", Button(flyout, "Open Hex Voice Assistant").AccessibleName);
            Assert.Equal(AccessibleRole.PushButton, Button(flyout, "Open Hex Voice Assistant").AccessibleRole);
        });
    }

    [Fact]
    public void BrightnessRow_IsPendingThenValue_StepsRequested_AndUnavailableDisablesBothButtons()
    {
        StaThreadRunner.Run(() =>
        {
            using var flyout = new TrayFlyout(ThemeCatalog.Resolve("Dark", true), null, State());
            var down = Button(flyout, "Brightness down");
            var up = Button(flyout, "Brightness up");
            Assert.False(down.Enabled);
            Assert.False(up.Enabled);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Brightness —");

            var steps = new List<int>();
            flyout.BrightnessStepRequested += steps.Add;
            flyout.SetBrightnessValue(72);
            Assert.True(down.Enabled);
            Assert.True(up.Enabled);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Brightness 72%");
            var onClick = typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            onClick.Invoke(down, new object[] { EventArgs.Empty });
            onClick.Invoke(up, new object[] { EventArgs.Empty });
            Assert.Equal(new[] { -10, 10 }, steps);

            flyout.SetBrightnessBusy(true);
            Assert.False(down.Enabled);
            Assert.False(up.Enabled);
            flyout.SetBrightnessUnavailable();
            Assert.False(down.Enabled);
            Assert.False(up.Enabled);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Brightness unavailable");

            flyout.SetBrightnessPending();
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Brightness —");
            Assert.False(down.Enabled);
            Assert.False(up.Enabled);
        });
    }

    [Fact]
    public void VolumeRow_IsPendingThenValueMuted_BusyAndUnavailable_AndStepMuteEventsFire()
    {
        StaThreadRunner.Run(() =>
        {
            using var flyout = new TrayFlyout(ThemeCatalog.Resolve("Dark", true), null, State());
            var down = Button(flyout, "Volume down");
            var up = Button(flyout, "Volume up");
            var mute = Button(flyout, "Mute");
            Assert.False(down.Enabled);
            Assert.False(up.Enabled);
            Assert.False(mute.Enabled);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume —");

            var steps = new List<int>(); var mutes = 0;
            flyout.VolumeStepRequested += steps.Add;
            flyout.MuteToggleRequested += () => mutes++;
            flyout.SetVolumeValue(42, muted: false);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume 42%");
            Assert.True(down.Enabled);
            Assert.True(up.Enabled);
            Assert.True(mute.Enabled);
            Assert.Equal("Mute", mute.Text);
            var onClick = typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            onClick.Invoke(down, new object[] { EventArgs.Empty });
            onClick.Invoke(up, new object[] { EventArgs.Empty });
            Assert.Equal(new[] { -10, 10 }, steps);

            flyout.SetVolumeValue(42, muted: true);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume 42% (muted)");
            var unmute = Button(flyout, "Unmute");
            Assert.Equal("Unmute", unmute.AccessibleName);
            onClick.Invoke(unmute, new object[] { EventArgs.Empty });
            Assert.Equal(1, mutes);

            flyout.SetVolumeBusy(true);
            Assert.False(down.Enabled);
            Assert.False(up.Enabled);
            Assert.False(unmute.Enabled);
            flyout.SetVolumeUnavailable();
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume unavailable");
            Assert.False(down.Enabled);
            Assert.False(up.Enabled);
            flyout.SetVolumePending();
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume —");
        });
    }

    [Fact]
    public void KeepAwakeRow_IsAnAccessibleToggle_SyncDoesNotRaise_UserChangeRequestsTheNewState()
    {
        StaThreadRunner.Run(() =>
        {
            using var flyout = new TrayFlyout(ThemeCatalog.Resolve("Dark", true), null, State());
            var toggle = flyout.Controls.OfType<ToggleSwitch>().Single(t => t.AccessibleName == "Keep this PC awake");
            Assert.False(toggle.Checked);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Keep this PC awake");
            var requested = new List<bool>();
            flyout.KeepAwakeToggleRequested += requested.Add;
            flyout.SetKeepAwakeState(true);
            Assert.True(toggle.Checked);
            Assert.Empty(requested); // programmatic sync from Changed must not echo a request
            toggle.Checked = false;
            Assert.Equal(new[] { false }, requested);
            flyout.SetKeepAwakeState(false);
            Assert.False(toggle.Checked);
            Assert.Single(requested);
        });
    }

    [Fact]
    public void Flyout_ExposesTilesStatusPillAndVersionAsAccessibleText()
    {
        StaThreadRunner.Run(() =>
        {
            using var flyout = new TrayFlyout(ThemeCatalog.Resolve("Dark", true), null, State("Listening", TrayStatusTone.Success, edition: "Pro", commands: "3"));
            Assert.Contains(flyout.Controls.OfType<TrayStatusPill>(), p => p.Text == "Assistant status: Listening");
            var tileTexts = flyout.Controls.OfType<TrayStatTile>().Select(t => t.Text).ToList();
            Assert.Contains("Assistant: Listening", tileTexts);
            Assert.Contains("Mode: Push-to-talk", tileTexts);
            Assert.Contains("Edition: Pro", tileTexts);
            Assert.Contains("Recent commands: 3", tileTexts);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "v0.47-test");
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.AccessibleName == "Version v0.47-test");
        });
    }

    [Fact]
    public void UpdateState_RefreshesStartStopUpdateAndTiles_AndKeepsAccessibleNamesInSync()
    {
        StaThreadRunner.Run(() =>
        {
            using var flyout = new TrayFlyout(ThemeCatalog.Resolve("Dark", true), null, State());
            Assert.True(Button(flyout, "Start assistant").Enabled);
            Assert.False(Button(flyout, "Stop assistant").Enabled);
            Assert.False(Button(flyout, "Check for updates").Enabled);

            flyout.UpdateState(State("Listening", TrayStatusTone.Success, edition: "Pro", mode: "Hands-free", commands: "7",
                canStart: false, canStop: true, update: "Restart to update", updateEnabled: true));
            Assert.False(Button(flyout, "Start assistant").Enabled);
            Assert.True(Button(flyout, "Stop assistant").Enabled);
            var update = Button(flyout, "Restart to update");
            Assert.True(update.Enabled);
            Assert.Equal("Restart to update", update.AccessibleName);
            Assert.DoesNotContain(flyout.Controls.OfType<TrayButton>(), b => b.Text == "Check for updates");
            Assert.Contains(flyout.Controls.OfType<TrayStatTile>(), t => t.Text == "Assistant: Listening");
            Assert.Contains(flyout.Controls.OfType<TrayStatTile>(), t => t.Text == "Mode: Hands-free");
            Assert.Contains(flyout.Controls.OfType<TrayStatTile>(), t => t.Text == "Edition: Pro");
            Assert.Contains(flyout.Controls.OfType<TrayStatTile>(), t => t.Text == "Recent commands: 7");
            Assert.Contains(flyout.Controls.OfType<TrayStatusPill>(), p => p.Text == "Assistant status: Listening");

            // Entitlement/state can change while the flyout object is reused: go back to Free/stopped.
            flyout.UpdateState(State());
            Assert.True(Button(flyout, "Start assistant").Enabled);
            Assert.True(Button(flyout, "Check for updates").Enabled == false);
            Assert.Contains(flyout.Controls.OfType<TrayStatTile>(), t => t.Text == "Edition: Free");
        });
    }

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void ApplyTheme_RecolorsTheFlyoutAndItsControls(string theme)
    {
        StaThreadRunner.Run(() =>
        {
            using var flyout = new TrayFlyout(ThemeCatalog.Resolve("Dark", true), null, State());
            var palette = ThemeCatalog.Resolve(theme, systemPrefersDark: theme == "Dark");
            flyout.ApplyTheme(palette);
            Assert.Equal(palette.CardBackground, flyout.BackColor);
            Assert.All(flyout.Controls.OfType<TrayButton>(), b => Assert.Equal(palette.CardBackground, b.BackColor));
            Assert.All(flyout.Controls.OfType<TrayStatTile>(), t => Assert.Equal(palette.CardBackground, t.BackColor));
            Assert.All(flyout.Controls.OfType<TrayStatusPill>(), p => Assert.Equal(palette.CardBackground, p.BackColor));
            var version = flyout.Controls.OfType<Label>().Single(l => l.Text == "v0.47-test");
            Assert.Equal(palette.TextSecondary, version.ForeColor);
        });
    }
}
