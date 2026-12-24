using System.Globalization;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal sealed partial class MainForm
{
    // Smart local actions (beta), 0.42: default-off, on-device intent parser; Pro since 0.43. The toggle and card
    // live on the Settings page; the confirmation + apply flow runs on the UI thread from the service callback.
    // The service gates execution on ProEntitlement.IsPro; this card only reflects that state (disabled + unchecked
    // toggle with an upsell note for a free user, and it follows ProEntitlement.Changed while the page is open).
    private readonly ToggleSwitch _smartActionsToggle = new();
    private Label _smartActionsProNote = null!;
    private ISmartAppAdapter? _smartOpAutoClicker;
    private bool _smartActionsSyncing;

    /// <summary>Settings card: "Smart local actions (beta)" with the default-off toggle and plain-language scope.</summary>
    private CardPanel BuildSmartActionsCard()
    {
        var card = new CardPanel { Height = 220, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        card.AccessibleName = "Smart local actions (beta)";
        var layout = NewCardLayout(card);

        var heading = MakeLabel("Smart local actions (beta)", 11.5F, FontStyle.Bold);
        heading.Margin = new Padding(0, 0, 0, 2);
        AddAutoRow(layout, heading);

        var blurb = MakeLabel(
            "Change supported app settings by voice, for example \"in OP Auto Clicker change the millisecond to 300\". " +
            SmartActionPolicy.ProCopy + " Off by default; every change is confirmed with the exact app, setting and value first.",
            9F, FontStyle.Regular, "muted");
        blurb.AutoSize = true;
        blurb.MaximumSize = new Size(620, 0);
        blurb.Margin = new Padding(0, 0, 0, 1);
        AddAutoRow(layout, blurb);

        _smartActionsToggle.Checked = _settings.SmartActionsEnabled;
        _smartActionsToggle.CheckedChanged += OnSmartActionsToggleChanged;
        AddAutoRow(layout, MakeCompactToggleRow(
            "Allow smart local actions",
            "Say an instruction like \"in Hex Voice Assistant change theme to Light\" or \"in OP Auto Clicker change the millisecond from 200 to 300\". Only allowlisted settings change — smart actions never click, type, start apps or run commands.",
            _smartActionsToggle));
        // MakeSettingRow/MakeCompactToggleRow set the accessible name from the row title; the switch itself is the
        // named control the harness and screen readers look for.
        _smartActionsToggle.AccessibleName = "Smart local actions (beta)";
        _smartActionsToggle.AccessibleDescription = "Default off. Pro feature. On-device intent parser; no cloud. Every change is confirmed.";

        // 0.43: Pro feature note (visible only while free). It sits AFTER the toggle row on purpose: WinForms uses the
        // preceding Label as a fallback accessible name for the next control, so a hidden note above the row would
        // leak its text into the row's UIA name even for Pro users. Below the row it is just the lock explanation.
        _smartActionsProNote = MakeLabel(ProFeaturePolicy.SmartActionsCardNote, 8.75F, FontStyle.Bold, "accent");
        _smartActionsProNote.AutoSize = true;
        _smartActionsProNote.MaximumSize = new Size(620, 0);
        _smartActionsProNote.Margin = new Padding(0, 6, 0, 0);
        AddAutoRow(layout, _smartActionsProNote);

        var note = MakeLabel(
            "Works with Hex Voice Assistant's own settings (theme, silence grace, minimize to tray, start listening on launch, " +
            "check for updates on launch, compact volume bubble) and OP Auto Clicker's click settings only. " +
            "If a request isn't on the allowlist, nothing changes.",
            8.5F, FontStyle.Regular, "muted");
        note.AutoSize = true;
        note.MaximumSize = new Size(620, 0);
        note.Margin = new Padding(0, 8, 0, 0);
        AddAutoRow(layout, note);

        // Creating the OP adapter here freezes the test seam (HEXVOICE_E2E_SMART_OP_VALUES) at startup; without it
        // the real Win32 adapter is used and looks up a fresh window handle for every read/write.
        _smartOpAutoClicker ??= OpAutoClickerAdapter.CreateFromEnvironment();

        // 0.43: follow the entitlement while the card is open (unlocked / redeemed / lapsed) without touching
        // MainForm.Pro.cs. The card's own Disposed handler unsubscribes, so no handler outlives the form.
        ProEntitlement.Changed += OnSmartActionsEntitlementChanged;
        card.Disposed += (_, _) => ProEntitlement.Changed -= OnSmartActionsEntitlementChanged;
        RefreshSmartActionsUi();
        return card;
    }

    private void OnSmartActionsToggleChanged(object? sender, EventArgs e)
    {
        if (_smartActionsSyncing) return;
        // A disabled toggle cannot be clicked; if anything ever flips it while Pro is locked, never persist that.
        if (!ProEntitlement.IsPro)
        {
            RefreshSmartActionsUi();
            return;
        }
        var enabled = _smartActionsToggle.Checked;
        if (_settings.SmartActionsEnabled == enabled) return;
        _settings.SmartActionsEnabled = enabled;
        SaveSettings();
        AppLog.Info(enabled ? "SMART_ACTIONS_ENABLED" : "SMART_ACTIONS_DISABLED");
    }

    /// <summary>Runs on the UI thread whenever ProEntitlement changes (refresh, purchase, redeem or lapse).</summary>
    private void OnSmartActionsEntitlementChanged()
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(OnSmartActionsEntitlementChanged)); } catch { }
            return;
        }
        RefreshSmartActionsUi();
    }

    /// <summary>
    /// Re-reads the persisted flag and the Pro entitlement into the switch and the lock note (called at build time
    /// and from ProEntitlement.Changed). A free user always sees an unchecked, disabled toggle while the saved
    /// SmartActionsEnabled value is left exactly as it was, so unlocking Pro again restores their earlier choice.
    /// </summary>
    private void RefreshSmartActionsUi()
    {
        if (IsDisposed) return;
        var isPro = ProEntitlement.IsPro;
        _smartActionsSyncing = true;
        try
        {
            _smartActionsToggle.Enabled = isPro;
            _smartActionsToggle.Checked = isPro && _settings.SmartActionsEnabled;
            if (_smartActionsProNote is not null) _smartActionsProNote.Visible = !isPro;
        }
        finally { _smartActionsSyncing = false; }
        // The note adds/removes a row, so the Settings page must re-fit when the entitlement changes on screen.
        RelayoutCurrentPage();
    }

    /// <summary>
    /// Service callback for Smart local actions: marshals to the UI thread (BeginInvoke + TaskCompletionSource,
    /// like ConfirmSystemActionAsync), shows the ConfirmActionDialog, applies the allowlisted setting through the
    /// real Settings controls, verifies the read-back and returns the outcome for the service to record.
    /// </summary>
    public async Task<SmartActionOutcome> HandleSmartActionRequestedAsync(SmartActionRequest request, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource<SmartActionOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (IsDisposed)
        {
            completion.TrySetResult(SmartActionOutcome.Failed("Smart local actions aren't available right now.", "unavailable"));
            return await completion.Task.ConfigureAwait(false);
        }

        try
        {
            BeginInvoke(new Action(async () =>
            {
                try
                {
                    if (IsDisposed)
                    {
                        completion.TrySetResult(SmartActionOutcome.Failed("Smart local actions aren't available right now.", "unavailable"));
                        return;
                    }
                    var outcome = await RunSmartActionAsync(request, cancellationToken).ConfigureAwait(true);
                    completion.TrySetResult(outcome);
                }
                catch (OperationCanceledException)
                {
                    completion.TrySetCanceled(cancellationToken);
                }
                catch (Exception ex)
                {
                    AppLog.Warn("SMART_ACTION_FAILED reason=handler-error " + ex.GetType().Name);
                    completion.TrySetResult(SmartActionOutcome.Failed("Smart local actions couldn't finish that change.", "handler-error"));
                }
            }));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            completion.TrySetResult(SmartActionOutcome.Failed("Smart local actions aren't available right now.", "unavailable"));
        }

        return await completion.Task.ConfigureAwait(false);
    }

    /// <summary>Runs on the UI thread: builds the runner around the real read/apply/confirm callbacks.</summary>
    private Task<SmartActionOutcome> RunSmartActionAsync(SmartActionRequest request, CancellationToken cancellationToken)
    {
        var runner = new SmartActionRunner(
            ReadSmartSettingValue,
            ApplySmartSettingValue,
            ConfirmSmartActionAsync,
            AppLog.Info);
        return runner.RunAsync(request.Parsed, cancellationToken);
    }

    /// <summary>Themed confirmation dialog (existing ConfirmActionDialog) while staying on the UI thread.</summary>
    private Task<bool> ConfirmSmartActionAsync(SmartConfirmation confirmation, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var dialog = new ConfirmActionDialog(
            _palette, confirmation.Title, confirmation.Message, confirmation.ConfirmLabel, confirmation.Danger, confirmation.CancelLabel);
        var result = Visible && WindowState != FormWindowState.Minimized
            ? dialog.ShowDialog(this)
            : dialog.ShowDialog();
        return Task.FromResult(result == DialogResult.OK);
    }

    // ----- read / apply dispatch ---------------------------------------------------------

    private SmartSettingReadResult ReadSmartSettingValue(SmartSettingDefinition definition)
    {
        if (definition.AppId == SmartActionCatalog.OpAutoClickerAppId) return GetSmartOpAutoClickerAdapter().Read(definition.Id);
        string? value = definition.Id switch
        {
            "theme" => ThemeCatalog.NormalizeName(_settings.Theme),
            "silence_grace_ms" => _settings.SilenceGraceMilliseconds.ToString(CultureInfo.InvariantCulture),
            "minimize_to_tray" => _settings.MinimizeToTray ? "true" : "false",
            "start_assistant_on_launch" => _settings.StartAssistantOnLaunch ? "true" : "false",
            "check_for_updates_on_launch" => _settings.CheckForUpdatesOnLaunch ? "true" : "false",
            "compact_volume_bubble" => _settings.CompactVolumeBubble ? "true" : "false",
            _ => null,
        };
        return value is null
            ? SmartSettingReadResult.Failure("That Hex Voice Assistant setting isn't supported by smart local actions.")
            : SmartSettingReadResult.Success(value);
    }

    private SmartSettingApplyResult ApplySmartSettingValue(SmartSettingDefinition definition, string value)
    {
        if (definition.AppId == SmartActionCatalog.OpAutoClickerAppId) return GetSmartOpAutoClickerAdapter().Apply(definition.Id, value);
        return ApplyOwnSmartSettingValue(definition, value);
    }

    private ISmartAppAdapter GetSmartOpAutoClickerAdapter() => _smartOpAutoClicker ??= OpAutoClickerAdapter.CreateFromEnvironment();

    /// <summary>
    /// Applies one of the six allowlisted Hex Voice Assistant settings through the real Settings controls/handlers
    /// (never by writing the JSON file), so the visible UI and _settings stay in sync. Runs on the UI thread.
    /// </summary>
    private SmartSettingApplyResult ApplyOwnSmartSettingValue(SmartSettingDefinition definition, string value)
    {
        try
        {
            if (!SmartActionValues.IsValidCanonical(definition, value))
                return SmartSettingApplyResult.Failure("Smart local actions won't write an invalid value for " + definition.DisplayName + ".");

            switch (definition.Id)
            {
                case "theme":
                    SelectTheme(value);
                    break;
                case "silence_grace_ms":
                    if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var milliseconds))
                        return SmartSettingApplyResult.Failure("Silence grace must be a whole number of milliseconds.");
                    if (HandsFreeSettings.NormalizeSilenceGrace(milliseconds) != milliseconds)
                        return SmartSettingApplyResult.Failure("Silence grace must snap to a 250 ms step between 250 and 10000 ms.");
                    SetSliderViaHandler(_silenceGraceSlider, milliseconds, () => OnSilenceGraceChanged(_silenceGraceSlider, EventArgs.Empty));
                    break;
                case "minimize_to_tray":
                    SetToggleViaHandler(_minimizeToggle, value == "true", () => OnMinimizeToTrayChanged(_minimizeToggle, EventArgs.Empty));
                    break;
                case "start_assistant_on_launch":
                    SetToggleViaHandler(_startToggle, value == "true", () => OnStartAssistantOnLaunchChanged(_startToggle, EventArgs.Empty));
                    break;
                case "check_for_updates_on_launch":
                    // In the packaged Store build the control is not built at all, and in portable/uninstalled runs it is
                    // disabled. Respect that: smart actions must never flip a setting the user cannot change in the UI.
                    if (StoreMode.IsPackaged || !_updateOnLaunchToggle.Enabled)
                        return SmartSettingApplyResult.Failure("Check for updates on launch is unavailable in this build, so smart actions can't change it.");
                    SetToggleViaHandler(_updateOnLaunchToggle, value == "true", () => OnCheckForUpdatesOnLaunchChanged(_updateOnLaunchToggle, EventArgs.Empty));
                    break;
                case "compact_volume_bubble":
                    SetToggleViaHandler(_volumeBubbleToggle, value == "true", () => OnVolumeBubbleToggleChanged(_volumeBubbleToggle, EventArgs.Empty));
                    break;
                default:
                    return SmartSettingApplyResult.Failure("That Hex Voice Assistant setting isn't supported by smart local actions.");
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("SMART_ACTION_OWN_APPLY_FAILED: " + ex.GetType().Name + ": " + ex.Message);
            return SmartSettingApplyResult.Failure("Couldn't change " + definition.DisplayName + ". " + ex.Message);
        }
        return SmartSettingApplyResult.Success();
    }

    /// <summary>Sets a toggle through its real CheckedChanged handler (also calling the handler when the value is already set).</summary>
    private static void SetToggleViaHandler(ToggleSwitch toggle, bool value, Action handler)
    {
        if (toggle.Checked == value) handler();
        else toggle.Checked = value; // raises CheckedChanged -> the existing Settings handler saves + syncs the UI
    }

    /// <summary>Sets the silence-grace slider through its real ValueChanged handler (also handles an already-equal value).</summary>
    private static void SetSliderViaHandler(ModernSlider slider, int value, Action handler)
    {
        if (slider.Value == value) handler();
        else slider.Value = value; // raises ValueChanged -> OnSilenceGraceChanged saves + syncs the UI
    }
}
