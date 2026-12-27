using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using HexVoiceAssistant;
using HexVoiceAssistant.Tests.Pro;
using Xunit;

namespace HexVoiceAssistant.Tests.Ui;

/// <summary>
/// 0.53 STA dialog-structure tests without showing a window: picker labels/order/defaults, result dialog read-only
/// scrollable text, Copy text / Close buttons and the injected-clipboard copy feedback (the real clipboard is never used).
/// </summary>
public class ScreenReadDialogTests
{
    private static readonly ThemePalette Palette = ThemeCatalog.Resolve("Dark", systemPrefersDark: true);

    private static IReadOnlyList<ScreenshotPromptScreen> TwoScreens() => new[]
    {
        new ScreenshotPromptScreen(0, "Screen 1 (Primary) - 1920 x 1080", true, 1920, 1080),
        new ScreenshotPromptScreen(1, "Screen 2 - 1280 x 720", false, 1280, 720),
    };

    private static T Find<T>(Form dialog, string name) where T : Control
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

    private static ScreenReadPromptRequest Request(bool copyToClipboard = false, bool activeWindow = true, IReadOnlyList<ScreenshotPromptScreen>? screens = null) =>
        new(screens ?? TwoScreens(), activeWindow, copyToClipboard);

    [Fact]
    public void Prompt_ReadMode_ListsScreensThenActiveWindowThenCancel_WithThemedAccessibleButtons()
    {
        StaRunner.Run(() =>
        {
            using var dialog = new ScreenReadPromptDialog(Palette, Request());

            Assert.Equal("Read screen - Hex Voice Assistant", dialog.Text);
            Assert.True(dialog.TopMost);
            Assert.False(dialog.ShowInTaskbar);
            Assert.Equal(FormBorderStyle.FixedDialog, dialog.FormBorderStyle);
            Assert.True(dialog.KeyPreview);
            Assert.Equal("Read this screen", Find<Label>(dialog, "ScreenReadHeading").Text);
            Assert.Equal("What should I read?", Find<Label>(dialog, "ScreenReadPrompt").Text);
            Assert.Equal("Text is recognized on this PC and never uploaded.", Find<Label>(dialog, "ScreenReadPrivacy").Text);

            var buttons = AllControls(dialog).OfType<ModernButton>().ToList();
            Assert.Equal(new[] { "Screen 1 (Primary) - 1920 x 1080", "Screen 2 - 1280 x 720", "Active window", "Cancel" },
                buttons.Select(b => b.Text).ToArray());
            Assert.Equal(new[] { "ScreenReadScreen0", "ScreenReadScreen1", "ScreenReadActiveWindow", "ScreenReadCancel" },
                buttons.Select(b => b.Name).ToArray());
            Assert.Equal(new[] { "Screen 1 (Primary) - 1920 x 1080", "Screen 2 - 1280 x 720", "Active window", "Cancel" },
                buttons.Select(b => b.AccessibleName).ToArray());
            Assert.Equal(ButtonKind.Primary, buttons[0].Kind);
            Assert.Equal(ButtonKind.Secondary, buttons[1].Kind);
            Assert.Equal(ButtonKind.Secondary, buttons[2].Kind);
            Assert.All(buttons, b => Assert.True(b.TabStop));
            Assert.Equal("Uses the window that was active before this prompt opened.", buttons[2].AccessibleDescription);
            Assert.Same(buttons[0], dialog.AcceptButton);
            Assert.Same(buttons[^1], dialog.CancelButton);
            Assert.Equal(ScreenReadPromptChoice.Cancelled, dialog.Choice);
        });
    }

    [Fact]
    public void Prompt_PrimaryMonitorIsTheDefaultChoice_EvenWhenItIsNotFirstInOsOrder()
    {
        StaRunner.Run(() =>
        {
            // Screen.AllScreens is not guaranteed to list the primary monitor first (observed on a 2-monitor PC).
            var screens = new[]
            {
                new ScreenshotPromptScreen(0, "Screen 1 - 1280 x 720", false, 1280, 720),
                new ScreenshotPromptScreen(1, "Screen 2 (Primary) - 1920 x 1080", true, 1920, 1080),
            };
            using var dialog = new ScreenReadPromptDialog(Palette, Request(screens: screens));
            var buttons = AllControls(dialog).OfType<ModernButton>().ToList();
            Assert.Equal(new[] { "Screen 1 - 1280 x 720", "Screen 2 (Primary) - 1920 x 1080", "Active window", "Cancel" },
                buttons.Select(b => b.Text).ToArray());
            Assert.Equal(ButtonKind.Secondary, buttons[0].Kind);
            Assert.Equal(ButtonKind.Primary, buttons[1].Kind);
            Assert.Same(buttons[1], dialog.AcceptButton);
            Assert.Same(buttons[^1], dialog.CancelButton);
        });
    }

    [Fact]
    public void Prompt_WithNoScreensAndNoActiveWindow_OnlyCancelIsAvailable()
    {
        StaRunner.Run(() =>
        {
            using var dialog = new ScreenReadPromptDialog(Palette, Request(activeWindow: false, screens: Array.Empty<ScreenshotPromptScreen>()));
            var buttons = AllControls(dialog).OfType<ModernButton>().ToList();
            var cancel = Assert.Single(buttons);
            Assert.Equal("Cancel", cancel.Text);
            Assert.Same(cancel, dialog.AcceptButton);
            Assert.Same(cancel, dialog.CancelButton);
        });
    }

    [Fact]
    public void Prompt_CopyMode_UsesCopyWording_AndOmitsActiveWindowWhenNoSnapshotExists()
    {
        StaRunner.Run(() =>
        {
            using var dialog = new ScreenReadPromptDialog(Palette, Request(copyToClipboard: true, activeWindow: false));

            Assert.Equal("Copy screen text - Hex Voice Assistant", dialog.Text);
            Assert.Equal("Copy text from this screen", Find<Label>(dialog, "ScreenReadHeading").Text);
            Assert.Equal("What should I copy?", Find<Label>(dialog, "ScreenReadPrompt").Text);
            var buttons = AllControls(dialog).OfType<ModernButton>().ToList();
            Assert.Equal(new[] { "Screen 1 (Primary) - 1920 x 1080", "Screen 2 - 1280 x 720", "Cancel" },
                buttons.Select(b => b.Text).ToArray());
            Assert.DoesNotContain(buttons, b => b.Name == "ScreenReadActiveWindow");
            Assert.Same(buttons[^1], dialog.CancelButton);
        });
    }

    [Fact]
    public void Prompt_WithNoMonitorsButAnActiveWindow_OffersActiveWindowAsThePrimaryChoice()
    {
        StaRunner.Run(() =>
        {
            using var dialog = new ScreenReadPromptDialog(Palette, Request(activeWindow: true, screens: Array.Empty<ScreenshotPromptScreen>()));
            var buttons = AllControls(dialog).OfType<ModernButton>().ToList();
            Assert.Equal(new[] { "Active window", "Cancel" }, buttons.Select(b => b.Text).ToArray());
            Assert.Equal(ButtonKind.Primary, buttons[0].Kind);
            Assert.Same(buttons[0], dialog.AcceptButton);
            Assert.Same(buttons[1], dialog.CancelButton);
        });
    }

    [Fact]
    public void Prompt_SelectingScreenActiveWindowOrCancel_RecordsTheChoiceAndDialogResult()
    {
        StaRunner.Run(() =>
        {
            using (var dialog = new ScreenReadPromptDialog(Palette, Request()))
            {
                dialog.Select(ScreenReadPromptChoice.ForScreen(1), DialogResult.OK);
                Assert.Equal(ScreenReadPromptChoice.ForScreen(1), dialog.Choice);
                Assert.Equal(DialogResult.OK, dialog.DialogResult);
            }
            using (var dialog = new ScreenReadPromptDialog(Palette, Request()))
            {
                dialog.Select(ScreenReadPromptChoice.ActiveWindow, DialogResult.OK);
                Assert.Equal(ScreenReadPromptChoice.ActiveWindow, dialog.Choice);
                Assert.Equal(DialogResult.OK, dialog.DialogResult);
            }
            using (var dialog = new ScreenReadPromptDialog(Palette, Request()))
            {
                dialog.Select(ScreenReadPromptChoice.Cancelled, DialogResult.Cancel);
                Assert.Equal(ScreenReadPromptChoice.Cancelled, dialog.Choice);
                Assert.Equal(DialogResult.Cancel, dialog.DialogResult);
            }
        });
    }

    [Fact]
    public void ResultDialog_ShowsReadOnlyScrollableText_CopyTextAndClose_WithKeyboardDefaults()
    {
        StaRunner.Run(() =>
        {
            const string text = "Line one\nLine two \u2014 caf\u00E9";
            using var dialog = new ScreenReadResultDialog(Palette, text, "Screen 1 (Primary) - 1920 x 1080", CancellationToken.None, copyText: _ => true);

            Assert.Equal("Screen text - Hex Voice Assistant", dialog.Text);
            Assert.True(dialog.TopMost);
            Assert.False(dialog.ShowInTaskbar);
            Assert.Equal(FormBorderStyle.Sizable, dialog.FormBorderStyle);
            Assert.Equal("Recognized text", Find<Label>(dialog, "ScreenReadResultHeading").Text);
            Assert.Equal("Read from Screen 1 (Primary) - 1920 x 1080 \u00B7 2 lines \u00B7 " + text.Length + " characters",
                Find<Label>(dialog, "ScreenReadResultSubtitle").Text);

            var box = Find<TextBox>(dialog, "ScreenReadResultText");
            Assert.Equal(text, box.Text);
            Assert.True(box.ReadOnly);
            Assert.True(box.Multiline);
            Assert.True(box.WordWrap);
            Assert.Equal(ScrollBars.Vertical, box.ScrollBars);
            Assert.True(box.TabStop);
            Assert.True(box.ShortcutsEnabled);
            Assert.False(box.AcceptsReturn);
            Assert.Equal(0, box.MaxLength);
            Assert.Equal("Recognized screen text", box.AccessibleName);
            Assert.Equal("Read-only \u00B7 Enter copies all text \u00B7 Esc closes", box.AccessibleDescription);

            var copy = Find<ModernButton>(dialog, "ScreenReadResultCopy");
            Assert.Equal("Copy text", copy.Text);
            Assert.Equal("Copy text", copy.AccessibleName);
            Assert.Equal(ButtonKind.Primary, copy.Kind);
            Assert.True(copy.TabStop);
            var close = Find<ModernButton>(dialog, "ScreenReadResultClose");
            Assert.Equal("Close", close.Text);
            Assert.Equal("Close", close.AccessibleName);
            Assert.Equal(ButtonKind.Secondary, close.Kind);
            Assert.True(close.TabStop);
            Assert.Same(copy, dialog.AcceptButton);
            Assert.Same(close, dialog.CancelButton);

            var status = Find<Label>(dialog, "ScreenReadResultStatus");
            Assert.Equal("Read-only \u00B7 Enter copies all text \u00B7 Esc closes", status.Text);
            Assert.False(dialog.Copied);
            Assert.False(dialog.CancelledByToken);
        });
    }

    [Fact]
    public void ResultDialog_CopyAllText_UsesTheInjectedClipboard_CopiesTheWholeText_AndReportsSuccess()
    {
        StaRunner.Run(() =>
        {
            const string text = "first line\nsecond line with more text";
            var copied = new List<string>();
            using var dialog = new ScreenReadResultDialog(Palette, text, "Active window", CancellationToken.None,
                copyText: value => { copied.Add(value); return true; });
            var status = Find<Label>(dialog, "ScreenReadResultStatus");

            dialog.CopyAllText();

            Assert.Equal(text, Assert.Single(copied));
            Assert.True(dialog.Copied);
            Assert.Equal("Copied to clipboard.", status.Text);
            Assert.Equal(Palette.Success, status.ForeColor);
        });
    }

    [Fact]
    public void ResultDialog_CopyAllText_WhenTheClipboardFails_ShowsFriendlyFailure_AndLeavesCopiedFalse()
    {
        StaRunner.Run(() =>
        {
            var attempts = 0;
            using var dialog = new ScreenReadResultDialog(Palette, "some text", "Active window", CancellationToken.None,
                copyText: _ => { attempts++; return false; });
            var status = Find<Label>(dialog, "ScreenReadResultStatus");

            dialog.CopyAllText();

            Assert.Equal(1, attempts);
            Assert.False(dialog.Copied);
            Assert.Equal("Couldn't copy to clipboard. The clipboard may be busy.", status.Text);
            Assert.Equal(Palette.Danger, status.ForeColor);
        });
    }

    [Fact]
    public void ResultDialog_CopyAllText_WhenTheClipboardSeamThrows_ShowsFriendlyFailure_WithoutThrowing()
    {
        StaRunner.Run(() =>
        {
            using var dialog = new ScreenReadResultDialog(Palette, "some text", "Active window", CancellationToken.None,
                copyText: _ => throw new InvalidOperationException("clipboard boom"));
            var status = Find<Label>(dialog, "ScreenReadResultStatus");

            dialog.CopyAllText();

            Assert.False(dialog.Copied);
            Assert.Equal("Couldn't copy to clipboard. The clipboard may be busy.", status.Text);
            Assert.Equal(Palette.Danger, status.ForeColor);
        });
    }

    [Fact]
    public void ResultDialog_EnterInTheTextBox_CopiesAllTextAndShowsTheCopiedStatus()
    {
        StaRunner.Run(() =>
        {
            const string text = "alpha\nbeta";
            var copied = new List<string>();
            using var dialog = new ScreenReadResultDialog(Palette, text, "Active window", CancellationToken.None,
                copyText: value => { copied.Add(value); return true; });
            var box = Find<TextBox>(dialog, "ScreenReadResultText");
            var onKeyDown = typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(onKeyDown);

            onKeyDown!.Invoke(box, new object[] { new KeyEventArgs(Keys.Enter) });

            Assert.Equal(text, Assert.Single(copied));
            Assert.True(dialog.Copied);
            Assert.Equal("Copied to clipboard.", Find<Label>(dialog, "ScreenReadResultStatus").Text);
        });
    }

    [Fact]
    public void ResultDialog_PreservesVeryLongRecognizedText_WithoutTruncatingAtTheDefaultLimit()
    {
        StaRunner.Run(() =>
        {
            var text = string.Join("\n", Enumerable.Range(0, 4000).Select(i => "line " + i + " " + new string('x', 24)));
            Assert.True(text.Length > 32767);
            using var dialog = new ScreenReadResultDialog(Palette, text, "Active window", CancellationToken.None, copyText: _ => true);
            var box = Find<TextBox>(dialog, "ScreenReadResultText");
            Assert.Equal(text.Length, box.Text.Length);
            Assert.Equal(text, box.Text);
            dialog.CopyAllText();
            Assert.True(dialog.Copied);
        });
    }

    [Fact]
    public void ResultDialog_SingularCounts_AndBlankSource_AreFormattedOnTheSubtitle()
    {
        StaRunner.Run(() =>
        {
            using var dialog = new ScreenReadResultDialog(Palette, "x", string.Empty, CancellationToken.None, copyText: _ => true);
            var subtitle = Find<Label>(dialog, "ScreenReadResultSubtitle");
            Assert.Equal("Read from 1 line \u00B7 1 character", subtitle.Text);
        });
    }
}
