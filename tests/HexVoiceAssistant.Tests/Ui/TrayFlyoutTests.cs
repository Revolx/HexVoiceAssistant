using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.47–0.56 custom tray flyout: borderless tool-window presentation, the preserved action set/accessibility names,
/// the highlighted Open action, dynamic state tiles/Start-Stop/update label and theme application. 0.56 adds the
/// bottom-right Quit button (existing exit action), X immediately left of it, themed 0-100 brightness/volume sliders
/// with live labels, the shared All displays toggle and a labelled volume Mute ToggleSwitch. The real MainForm
/// wiring (debounced latest-wins writes, All displays sharing, read-back/mute rollback) is covered by
/// tests/ui/harnesses/tray_flyout_run.ps1 and quick_controls_run.ps1.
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

    private static QuickPercentSlider Slider(TrayFlyout flyout, string accessibleName) =>
        flyout.Controls.OfType<QuickPercentSlider>().Single(s => s.AccessibleName == accessibleName);

    private static ToggleSwitch Toggle(TrayFlyout flyout, string accessibleName) =>
        flyout.Controls.OfType<ToggleSwitch>().Single(t => t.AccessibleName == accessibleName);

    private static Label LabelWithText(TrayFlyout flyout, string text) =>
        flyout.Controls.OfType<Label>().Single(l => l.Text == text);

    private static void Click(Control control) =>
        typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(control, new object[] { EventArgs.Empty });

    [Fact]
    public void Flyout_IsABorderlessTopMostToolWindow_WithQuitSlidersTogglesAndThePreservedActionSet()
    {
        StaThreadRunner.Run(() =>
        {
            using var flyout = new TrayFlyout(ThemeCatalog.Resolve("Dark", true), null, State());
            Assert.Equal(TrayFlyout.WindowTitle, flyout.Text);
            Assert.Equal("Hex Voice Assistant tray", flyout.Text);
            Assert.Equal(FormBorderStyle.None, flyout.FormBorderStyle);
            Assert.False(flyout.ShowInTaskbar);
            Assert.True(flyout.TopMost);
            Assert.Equal(new Size(520, 520), flyout.ClientSize); // 0.56: sliders, All displays, Mute, Keep awake + Quit footer

            var buttons = flyout.Controls.OfType<TrayButton>().ToList();
            var texts = buttons.Select(b => b.Text).ToList();
            foreach (var expected in new[] { "Open Hex Voice Assistant", "Start assistant", "Stop assistant", "Commands...", "Settings...", "Check for updates", "Exit" })
                Assert.Contains(expected, texts);
            // Footer: gear + refresh + X (icon-only; Text remains the accessible name) and the new bottom-right Quit.
            foreach (var expected in new[] { "Tray settings", "Refresh tray status", "Close tray menu", "Quit" })
                Assert.Contains(expected, texts);
            Assert.Equal(11, buttons.Count); // 7 action rows + gear + refresh + X + Quit (old step/mute step buttons retired)
            // 0.56: the old -/+ brightness/volume step buttons and the Mute push button are gone.
            Assert.DoesNotContain("Brightness down", texts);
            Assert.DoesNotContain("Brightness up", texts);
            Assert.DoesNotContain("Volume down", texts);
            Assert.DoesNotContain("Volume up", texts);
            Assert.DoesNotContain("Mute", texts);
            Assert.DoesNotContain("Unmute", texts);
            Assert.True(Button(flyout, "Open Hex Voice Assistant").Highlighted);
            Assert.False(Button(flyout, "Commands...").Highlighted);
            Assert.Equal("Open Hex Voice Assistant", Button(flyout, "Open Hex Voice Assistant").AccessibleName);
            Assert.Equal(AccessibleRole.PushButton, Button(flyout, "Open Hex Voice Assistant").AccessibleRole);

            // 0.56: two themed 0-100 sliders replace the step buttons; three ToggleSwitches (All displays, Mute, Keep awake).
            var brightness = Slider(flyout, "Brightness");
            var volume = Slider(flyout, "Volume");
            Assert.Equal(AccessibleRole.Slider, brightness.AccessibleRole);
            Assert.Equal(AccessibleRole.Slider, volume.AccessibleRole);
            Assert.Equal(2, flyout.Controls.OfType<QuickPercentSlider>().Count());
            Assert.Equal(3, flyout.Controls.OfType<ToggleSwitch>().Count());
            var allDisplays = Toggle(flyout, "All displays");
            var mute = Toggle(flyout, "Mute");
            var keepAwake = Toggle(flyout, "Keep this PC awake");
            Assert.IsType<ToggleSwitch>(allDisplays);
            Assert.IsType<ToggleSwitch>(mute);
            Assert.Contains("all monitors", allDisplays.AccessibleDescription);
            Assert.Contains("mute", mute.AccessibleDescription, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("sleeping", keepAwake.AccessibleDescription); // sanity: the existing toggle is untouched
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "All displays");
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Mute");
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Brightness —");
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume —");

            // 0.56 Quit: clearly labelled, accessible name/description, danger styling and power glyph.
            var quit = Button(flyout, "Quit");
            Assert.Equal("Quit", quit.Text);
            Assert.Equal("Quit Hex Voice Assistant", quit.AccessibleName);
            Assert.Equal(AccessibleRole.PushButton, quit.AccessibleRole);
            Assert.True(quit.Danger);
            Assert.True(quit.TabStop);
            Assert.Equal("\uE7E8", quit.Glyph);
            Assert.StartsWith("Quits Hex Voice Assistant", quit.AccessibleDescription);
            Assert.Contains("tray icon", quit.AccessibleDescription);

            // Quit sits at the bottom-right; X stays available immediately to its left; the version label ends before X.
            var close = Button(flyout, "Close tray menu");
            Assert.True(quit.Left > flyout.ClientSize.Width / 2);
            Assert.True(quit.Top > flyout.ClientSize.Height / 2);
            Assert.InRange(quit.Right, flyout.ClientSize.Width - 24, flyout.ClientSize.Width - 8);
            Assert.InRange(quit.Bottom, flyout.ClientSize.Height - 24, flyout.ClientSize.Height - 8);
            Assert.True(close.Left > flyout.ClientSize.Width / 2);
            Assert.InRange(close.Right, quit.Left - 8, quit.Left); // adjacent, X immediately left of Quit
            Assert.InRange(Math.Abs(close.Top - quit.Top), 0, 2); // same footer row
            Assert.True(close.Top > flyout.ClientSize.Height / 2);
            Assert.False(close.Bounds.IntersectsWith(quit.Bounds));
            var version = LabelWithText(flyout, "v0.47-test");
            Assert.True(version.Right <= close.Left);
            Assert.True(version.Left >= 80);

            // Nothing in the taller 520x520 layout falls outside the client area.
            foreach (Control child in flyout.Controls)
                Assert.True(flyout.ClientRectangle.Contains(child.Bounds), child.GetType().Name + " " + child.Text + " outside " + flyout.ClientRectangle);
        });
    }

    [Fact]
    public void QuitAndClose_RaiseTheExistingExitAndCloseActions()
    {
        StaThreadRunner.Run(() =>
        {
            using var flyout = new TrayFlyout(ThemeCatalog.Resolve("Dark", true), null, State());
            var actions = new List<string>();
            flyout.ActionRequested += actions.Add;
            Click(Button(flyout, "Quit"));
            Click(Button(flyout, "Close tray menu"));
            Click(Button(flyout, "Exit"));
            Assert.Equal(new[] { "exit", "close", "exit" }, actions);
        });
    }

    [Fact]
    public void BrightnessRow_IsPendingThenSliderAndAllDisplays_EventsAndMirroring_AndUnavailable()
    {
        StaThreadRunner.Run(() =>
        {
            using var flyout = new TrayFlyout(ThemeCatalog.Resolve("Dark", true), null, State());
            var slider = Slider(flyout, "Brightness");
            var allDisplays = Toggle(flyout, "All displays");
            Assert.False(slider.Enabled);
            Assert.False(allDisplays.Enabled);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Brightness —");

            var values = new List<int>();
            var allEvents = new List<bool>();
            flyout.BrightnessValueChanged += values.Add;
            flyout.AllDisplaysChanged += allEvents.Add;

            flyout.SetBrightnessValue(72); // async read-back sync: sets the slider + enables, never raises a write event
            Assert.Equal(72, slider.Value);
            Assert.True(slider.Enabled);
            Assert.True(allDisplays.Enabled);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Brightness 72%");
            Assert.Empty(values);
            Assert.Empty(allEvents);

            slider.Value = 65; // user drag / keyboard / UIA RangeValue
            Assert.Equal(new[] { 65 }, values);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Brightness 65%"); // live label updates immediately
            Assert.Empty(allEvents);

            allDisplays.Checked = true; // user toggles All displays
            Assert.Equal(new[] { true }, allEvents);
            Assert.True(slider.Enabled); // the slider stays enabled while a write is pending/in flight (latest wins)
            Assert.Equal(new Size(488, 36), slider.Bounds.Size);

            flyout.SetAllDisplaysState(false); // System -> tray mirror must not echo a request or a write
            Assert.False(allDisplays.Checked);
            Assert.Equal(new[] { true }, allEvents);

            flyout.SetBrightnessValue(70); // read-back sync after the owner applied the change: no ValueChanged loop
            Assert.Equal(70, slider.Value);
            Assert.Equal(new[] { 65 }, values);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Brightness 70%");

            flyout.SetBrightnessPending(); // pending read disables slider + All displays and shows the em dash
            Assert.False(slider.Enabled);
            Assert.False(allDisplays.Enabled);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Brightness —");

            flyout.SetBrightnessUnavailable(); // DDC/CI unsupported or failed
            Assert.False(slider.Enabled);
            Assert.False(allDisplays.Enabled);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Brightness unavailable");

            flyout.SetBrightnessValue(50); // a later successful read re-enables both
            Assert.True(slider.Enabled);
            Assert.True(allDisplays.Enabled);
            Assert.Equal(50, slider.Value);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Brightness 50%");
        });
    }

    [Fact]
    public void VolumeRow_IsPendingThenSliderAndMuteToggle_EventsMutedLabelMirroringAndUnavailable()
    {
        StaThreadRunner.Run(() =>
        {
            using var flyout = new TrayFlyout(ThemeCatalog.Resolve("Dark", true), null, State());
            var slider = Slider(flyout, "Volume");
            var mute = Toggle(flyout, "Mute");
            Assert.False(slider.Enabled);
            Assert.False(mute.Enabled);
            Assert.False(mute.Checked);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume —");

            var values = new List<int>();
            var muteEvents = new List<bool>();
            flyout.VolumeValueChanged += values.Add;
            flyout.MuteToggleRequested += muteEvents.Add;

            flyout.SetVolumeValue(42, muted: false); // async read-back sync: sets slider + mute, never raises requests
            Assert.Equal(42, slider.Value);
            Assert.False(mute.Checked);
            Assert.True(slider.Enabled);
            Assert.True(mute.Enabled);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume 42%");
            Assert.Empty(values);
            Assert.Empty(muteEvents);

            slider.Value = 55;
            Assert.Equal(new[] { 55 }, values);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume 55%");

            mute.Checked = true; // user clicks the labelled Mute toggle
            Assert.Equal(new[] { true }, muteEvents);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume 55% (muted)");

            flyout.SetVolumeValue(55, muted: true); // read-back sync: label stays muted, no events
            Assert.True(mute.Checked);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume 55% (muted)");
            Assert.Equal(new[] { 55 }, values);
            Assert.Equal(new[] { true }, muteEvents);

            slider.Value = 35; // dragging while muted keeps the (muted) suffix
            Assert.Equal(new[] { 55, 35 }, values);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume 35% (muted)");

            flyout.SetVolumeValue(42, muted: false); // unmuted read-back sync
            Assert.False(mute.Checked);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume 42%");
            Assert.Equal(new[] { 55, 35 }, values);
            Assert.Equal(new[] { true }, muteEvents);

            flyout.SetMuteState(true); // rollback/mirror sync toggles the checkbox and label without a MuteToggleRequested loop
            Assert.True(mute.Checked);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume 42% (muted)");
            Assert.Equal(new[] { true }, muteEvents);
            flyout.SetMuteState(false);
            Assert.False(mute.Checked);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume 42%");
            Assert.Equal(new[] { true }, muteEvents);

            mute.Checked = false; // already off: CheckBox suppresses the no-op change
            Assert.Equal(new[] { true }, muteEvents);
            mute.Checked = true;
            Assert.Equal(new[] { true, true }, muteEvents);
            mute.Checked = false;
            Assert.Equal(new[] { true, true, false }, muteEvents);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume 42%");

            flyout.SetVolumeUnavailable(); // read-back failed: label + slider + Mute disabled
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume unavailable");
            Assert.False(slider.Enabled);
            Assert.False(mute.Enabled);

            flyout.SetVolumePending(); // pending read disables until the value is known
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume —");
            Assert.False(slider.Enabled);
            Assert.False(mute.Enabled);

            flyout.SetVolumeValue(50, muted: true);
            Assert.True(slider.Enabled);
            Assert.True(mute.Enabled);
            Assert.Equal(50, slider.Value);
            Assert.True(mute.Checked);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Volume 50% (muted)");
        });
    }

    [Fact]
    public void KeepAwakeRow_IsAnAccessibleToggle_SyncDoesNotRaise_UserChangeRequestsTheNewState()
    {
        StaThreadRunner.Run(() =>
        {
            using var flyout = new TrayFlyout(ThemeCatalog.Resolve("Dark", true), null, State());
            var toggle = Toggle(flyout, "Keep this PC awake");
            Assert.False(toggle.Checked);
            Assert.Contains(flyout.Controls.OfType<Label>(), l => l.Text == "Keep this PC awake");
            Assert.True(toggle.Top > Toggle(flyout, "All displays").Bottom); // Keep awake stays below the new slider rows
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
    public void PercentSliders_ExposeHiddenRangeValueBar_AndKeyboardAndUiaValueChangesRaiseEvents()
    {
        StaThreadRunner.Run(() =>
        {
            using var flyout = new TrayFlyout(ThemeCatalog.Resolve("Dark", true), null, State());
            var slider = Slider(flyout, "Brightness");
            var range = slider.Controls.OfType<HScrollBar>().Single();
            Assert.Equal(AccessibleRole.Slider, range.AccessibleRole);
            Assert.Equal("Brightness", range.AccessibleName);
            Assert.Equal(0, range.Minimum);
            Assert.Equal(100, range.Maximum);
            Assert.Equal(1, range.SmallChange);
            Assert.Equal(10, range.LargeChange);
            flyout.SetBrightnessValue(60);
            var changed = new List<int>();
            flyout.BrightnessValueChanged += changed.Add;
            range.Value = 70; // what UIA RangeValuePattern.SetValue drives
            Assert.Equal(70, slider.Value);
            Assert.Equal(new[] { 70 }, changed);
            // The hidden range bar's WndProc handles Left/Right/PageUp/PageDown/Home/End (same contract as System).
            var applyKey = range.GetType().GetMethod("ApplySliderKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
            applyKey.Invoke(range, new object[] { Keys.Right });
            applyKey.Invoke(range, new object[] { Keys.PageDown });
            applyKey.Invoke(range, new object[] { Keys.Home });
            applyKey.Invoke(range, new object[] { Keys.End });
            applyKey.Invoke(range, new object[] { Keys.Left });
            applyKey.Invoke(range, new object[] { Keys.PageUp });
            Assert.Equal(new[] { 70, 71, 81, 0, 100, 99, 89 }, changed);
            Assert.Equal(89, slider.Value);
            // The volume slider uses the same QuickPercentSlider RangeValue contract.
            var volume = Slider(flyout, "Volume");
            var volumeRange = volume.Controls.OfType<HScrollBar>().Single();
            Assert.Equal("Volume", volumeRange.AccessibleName);
            Assert.Equal(0, volumeRange.Minimum);
            Assert.Equal(100, volumeRange.Maximum);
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
            // The 0.56 Quit button and its accessible name survive state refreshes.
            Assert.Equal("Quit Hex Voice Assistant", Button(flyout, "Quit").AccessibleName);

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
            Assert.All(flyout.Controls.OfType<QuickPercentSlider>(), s => Assert.Equal(palette.CardBackground, s.BackColor));
            Assert.All(flyout.Controls.OfType<ToggleSwitch>(), t => Assert.Equal(palette.CardBackground, t.BackColor));
            var version = flyout.Controls.OfType<Label>().Single(l => l.Text == "v0.47-test");
            Assert.Equal(palette.TextSecondary, version.ForeColor);
        });
    }
}
