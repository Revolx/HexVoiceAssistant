using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using HexVoiceAssistant;
using HexVoiceAssistant.Tests.Pro;
using Xunit;

namespace HexVoiceAssistant.Tests.ProLicensing;

/// <summary>
/// Dialog-level checks on an STA thread without showing a modal window: control names/accessible names, the
/// device-id display, inline refusal messages for malformed / wrong-PC / wrong-key codes, a successful save, a
/// blocking write failure, clipboard copy logging and the no-full-code-in-logs rule.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public class ProRedeemDialogTests
{
    private static readonly ThemePalette Palette = ThemeCatalog.Resolve("Dark", systemPrefersDark: true);

    private static string ReadLog(string dataRoot)
    {
        var path = Path.Combine(dataRoot, "logs", "activity.log");
        return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : string.Empty;
    }

    [Fact]
    public void Dialog_ExposesStableControls_AccessibleNames_AndTheCanonicalDeviceId()
    {
        StaRunner.Run(() =>
        {
            using var dataRoot = new TempDataRoot();
            using var temp = new TempDirectory();
            using var key = ProTestCodes.NewKey();
            // Pass the device id lower-case and without hyphens: the dialog must show the canonical grouped form.
            var store = new ProLicenseStore(temp.File("pro-license.json"), "abcdefghjkmnpqrs", key);
            using var owner = new Form();
            using var dialog = new ProRedeemDialog(owner, Palette, store);

            Assert.Equal("Redeem a Pro code - Hex Voice Assistant", dialog.Text);
            Assert.Equal("Redeem a Pro code", dialog.AccessibleName);
            Assert.True(dialog.TopMost);
            Assert.False(dialog.ShowInTaskbar);
            Assert.Equal(FormBorderStyle.FixedDialog, dialog.FormBorderStyle);
            Assert.False(dialog.Redeemed);

            var deviceBox = Find<ModernTextBox>(dialog, ProRedeemDialog.DeviceIdControlName);
            Assert.Equal(ProTestCodes.DeviceA, deviceBox.Text);
            Assert.Equal("Device ID", deviceBox.AccessibleName);
            Assert.Equal("Device ID", deviceBox.Editor.AccessibleName);
            Assert.True(deviceBox.ReadOnly);

            var codeBox = Find<TextBox>(dialog, ProRedeemDialog.CodeInputControlName);
            Assert.Equal("Pro redeem code", codeBox.AccessibleName);
            Assert.True(codeBox.Multiline);
            Assert.False(codeBox.AcceptsReturn);
            Assert.Equal(string.Empty, codeBox.Text);
            Assert.Equal("HVA1-...", codeBox.PlaceholderText);

            var copy = Find<ModernButton>(dialog, ProRedeemDialog.CopyDeviceIdButtonControlName);
            Assert.Equal("Copy device ID", copy.Text);
            Assert.Equal("Copy device ID", copy.AccessibleName);
            var redeem = Find<ModernButton>(dialog, ProRedeemDialog.RedeemButtonControlName);
            Assert.Equal("Redeem code", redeem.Text);
            Assert.Equal("Redeem code", redeem.AccessibleName);
            var cancel = Find<ModernButton>(dialog, ProRedeemDialog.CancelButtonControlName);
            Assert.Equal("Cancel", cancel.Text);
            Assert.Equal("Cancel", cancel.AccessibleName);
            Assert.Same(redeem, dialog.AcceptButton);
            Assert.Same(cancel, dialog.CancelButton);

            var error = Find<Label>(dialog, ProRedeemDialog.ErrorControlName);
            Assert.Equal(string.Empty, error.Text);

            var labels = AllControls(dialog).OfType<Label>().Select(label => label.Text).ToList();
            Assert.Contains("This PC's Device ID", labels);
            Assert.Contains(labels, text => text.Contains("works offline", StringComparison.Ordinal) && text.Contains("only works on the PC", StringComparison.Ordinal));
            Assert.Contains(labels, text => text.Contains("Offline:", StringComparison.Ordinal) && text.Contains("Device-bound:", StringComparison.Ordinal) && text.Contains("not a purchase", StringComparison.Ordinal));
            Assert.Contains(labels, text => text.Contains("Microsoft Store", StringComparison.Ordinal) && text.Contains("other way to unlock", StringComparison.Ordinal));
            Assert.Contains(labels, text => text.Contains("no raw hardware or account IDs", StringComparison.Ordinal));
            Assert.Contains(labels, text => text.Contains("Paste the whole HVA1-... code", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void TryRedeem_RefusesEmptyMalformedWrongPcAndWrongKeyCodes_WithInlineMessages_AndStaysOpen()
    {
        StaRunner.Run(() =>
        {
            using var dataRoot = new TempDataRoot();
            using var temp = new TempDirectory();
            using var ownerKey = ProTestCodes.NewKey();
            using var attackerKey = ProTestCodes.NewKey();
            var path = temp.File("pro-license.json");
            var store = new ProLicenseStore(path, ProTestCodes.DeviceA, ownerKey);
            using var owner = new Form();
            using var dialog = new ProRedeemDialog(owner, Palette, store);
            var codeBox = Find<TextBox>(dialog, ProRedeemDialog.CodeInputControlName);
            var error = Find<Label>(dialog, ProRedeemDialog.ErrorControlName);

            // (1) Empty code.
            Assert.False(dialog.TryRedeem());
            Assert.Equal("Enter a Pro redeem code.", error.Text);
            Assert.False(dialog.Redeemed);
            Assert.NotEqual(DialogResult.OK, dialog.DialogResult);
            Assert.False(File.Exists(path));

            // Editing clears the message; garbage is refused clearly.
            codeBox.Text = "HVA1-nonsense";
            Assert.Equal(string.Empty, error.Text);
            Assert.False(dialog.TryRedeem());
            Assert.Contains("doesn't look like", error.Text);
            Assert.False(dialog.Redeemed);
            Assert.False(File.Exists(path));

            // (2) A well-formed code for a different PC: signed correctly, wrong device.
            var otherPc = ProTestCodes.Issue(ownerKey, ProTestCodes.DeviceB);
            codeBox.Text = otherPc;
            Assert.False(dialog.TryRedeem());
            Assert.Contains("different PC", error.Text);
            Assert.Contains("device-bound", error.Text);
            Assert.False(dialog.Redeemed);
            Assert.False(File.Exists(path));

            // (3) A well-formed code for this PC but signed by someone else: bad signature.
            var forged = ProTestCodes.Issue(attackerKey, ProTestCodes.DeviceA);
            codeBox.Text = forged;
            Assert.False(dialog.TryRedeem());
            Assert.Contains("isn't valid", error.Text);
            Assert.False(dialog.Redeemed);
            Assert.False(File.Exists(path));

            // (4) A valid owner code for this PC: accepted, normalised, saved, dialog closed with OK.
            var good = ProTestCodes.Issue(ownerKey, ProTestCodes.DeviceA);
            codeBox.Text = "  hva1 " + good.Substring(5).ToLowerInvariant() + "  ";
            Assert.True(dialog.TryRedeem());
            Assert.True(dialog.Redeemed);
            Assert.Equal(DialogResult.OK, dialog.DialogResult);
            Assert.True(File.Exists(path));
            var saved = new ProLicenseStore(path, ProTestCodes.DeviceA, ownerKey).LoadValidated();
            Assert.True(saved.IsValid);
            Assert.Equal(ProCodeCodec.Verify(good, ProTestCodes.DeviceA, ownerKey).CodeId, saved.CodeId);

            var log = ReadLog(dataRoot.Root);
            Assert.Contains("PRO_REDEEM_ACCEPTED", log);
            Assert.Contains("PRO_REDEEM_REJECTED reason=malformed", log);
            Assert.Contains("PRO_REDEEM_REJECTED reason=wrong_device", log);
            Assert.Contains("PRO_REDEEM_REJECTED reason=bad_signature", log);
            Assert.DoesNotContain(good, log);
            Assert.DoesNotContain(good.Substring(5), log);
            Assert.DoesNotContain(otherPc, log);
            Assert.DoesNotContain(forged, log);
            Assert.DoesNotContain("HVA1-nonsense", log);
        });
    }

    [Fact]
    public void TryRedeem_WhenTheLicenceCannotBeSaved_ShowsTheSaveError_AndDoesNotUnlock()
    {
        StaRunner.Run(() =>
        {
            using var dataRoot = new TempDataRoot();
            using var temp = new TempDirectory();
            using var key = ProTestCodes.NewKey();
            var path = temp.File("pro-license.json");
            Directory.CreateDirectory(path); // a directory at the licence path makes the atomic move fail
            var store = new ProLicenseStore(path, ProTestCodes.DeviceA, key);
            using var owner = new Form();
            using var dialog = new ProRedeemDialog(owner, Palette, store);
            Find<TextBox>(dialog, ProRedeemDialog.CodeInputControlName).Text = ProTestCodes.Issue(key, ProTestCodes.DeviceA);

            Assert.False(dialog.TryRedeem());

            Assert.False(dialog.Redeemed);
            Assert.NotEqual(DialogResult.OK, dialog.DialogResult);
            var error = Find<Label>(dialog, ProRedeemDialog.ErrorControlName);
            Assert.Contains("Could not save the Pro licence", error.Text);
            Assert.True(Directory.Exists(path));
            Assert.Contains("PRO_REDEEM_SAVE_FAILED", ReadLog(dataRoot.Root));
        });
    }

    [Fact]
    public void CopyDeviceId_ReportsSuccessOrFailure_AndNeverLogsTheDeviceId()
    {
        StaRunner.Run(() =>
        {
            using var dataRoot = new TempDataRoot();
            using var temp = new TempDirectory();
            using var key = ProTestCodes.NewKey();
            var store = new ProLicenseStore(temp.File("pro-license.json"), ProTestCodes.DeviceA, key);
            using var owner = new Form();
            using var dialog = new ProRedeemDialog(owner, Palette, store);
            var status = Find<Label>(dialog, ProRedeemDialog.CopyDeviceIdStatusControlName);
            var logPath = Path.Combine(dataRoot.Root, "logs", "activity.log");

            var copied = dialog.CopyDeviceId();

            if (copied)
            {
                Assert.Equal("Copied.", status.Text);
                var log = ReadLog(dataRoot.Root);
                Assert.Contains("PRO_REDEEM_DEVICE_ID_COPIED", log);
                Assert.DoesNotContain(ProTestCodes.DeviceA, log);
                Assert.DoesNotContain(ProTestCodes.DeviceA.Replace("-", string.Empty), log);
                try { Assert.Equal(ProTestCodes.DeviceA, Clipboard.GetText()); }
                catch (System.Runtime.InteropServices.ExternalException) { }
            }
            else
            {
                Assert.Contains("Could not copy", status.Text);
                Assert.Contains("PRO_REDEEM_COPY_FAILED", ReadLog(dataRoot.Root));
                Assert.True(File.Exists(logPath));
            }
        });
    }

    private static T Find<T>(ProRedeemDialog dialog, string name) where T : Control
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
