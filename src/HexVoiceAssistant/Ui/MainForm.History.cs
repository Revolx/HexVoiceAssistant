using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal sealed partial class MainForm
{
    private readonly List<VoiceCommandHistoryEntry> _commandHistory = new();
    private TableLayoutPanel? _historyRows;
    private Label? _historyEmpty;
    private ModernButton? _clearHistoryButton;
    // 0.40 free preview: the in-card note plus a See Pro link, shown only when free and older entries are hidden.
    private TableLayoutPanel? _historyUpsell;
    private Label? _historyUpsellLabel;
    // 0.45 Settings -> APPLICATION: Pro activity-history choice (20 recent commands or Unlimited). The card is shown
    // for free users too but the combo stays disabled there; free history remains the 2-entry preview + upsell.
    private ModernComboBox? _proHistoryCombo;
    private Label? _proHistoryHelper;
    private bool _proHistoryUiBuilt;
    private bool _proHistoryUiSyncing;

    private void BuildHistoryCard(ModernScrollPage page)
    {
        var card = new CardPanel { Height = 380, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16) };
        var layout = NewCardLayout(card);

        var header = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var titles = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0) };
        titles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        titles.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        titles.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var title = MakeLabel("Recent voice commands", 11.5F, FontStyle.Bold);
        title.Margin = new Padding(0, 0, 0, 2);
        var subtitle = MakeLabel("This session only — what was heard and what happened. Hands-free entries show only your post-wake command. The list lives in memory and clears when the app exits; see Privacy for what the activity log records.", 9F, FontStyle.Regular, "muted");
        subtitle.MaximumSize = new Size(560, 0);
        subtitle.Margin = new Padding(0, 0, 0, 8);
        titles.Controls.Add(title, 0, 0);
        titles.Controls.Add(subtitle, 0, 1);
        header.Controls.Add(titles, 0, 0);

        _clearHistoryButton = new ModernButton { Text = "Clear", Kind = ButtonKind.Link, Size = new Size(70, 28), Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(8, 0, 0, 0) };
        _clearHistoryButton.AccessibleName = "Clear recent voice commands";
        _clearHistoryButton.Click += (_, _) => ClearHistory();
        header.Controls.Add(_clearHistoryButton, 1, 0);
        AddAutoRow(layout, header);

        _historyEmpty = MakeLabel("No voice commands yet. Hold Ctrl + Alt and speak, or use hands-free — what was heard and what happened will appear here.", 9.25F, FontStyle.Regular, "muted");
        _historyEmpty.AutoSize = false;
        _historyEmpty.Dock = DockStyle.Fill;
        _historyEmpty.Height = 40;
        _historyEmpty.Margin = new Padding(0, 4, 0, 4);
        AddAutoRow(layout, _historyEmpty);

        _historyUpsell = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 2, 0, 8), Padding = new Padding(0), Visible = false };
        _historyUpsell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _historyUpsell.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _historyUpsell.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _historyUpsellLabel = MakeLabel(string.Empty, 8.75F, FontStyle.Bold, "accent");
        _historyUpsellLabel.AutoSize = true;
        _historyUpsellLabel.MaximumSize = new Size(560, 0);
        _historyUpsellLabel.Margin = new Padding(0, 4, 12, 0);
        _historyUpsell.Controls.Add(_historyUpsellLabel, 0, 0);
        var historySeePro = new ModernButton { Text = "See Pro", Kind = ButtonKind.Link, Size = new Size(90, 28), Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(0, 0, 0, 0) };
        historySeePro.AccessibleName = "See Pro";
        historySeePro.AccessibleDescription = "Open the Pro page to unlock your full activity history.";
        historySeePro.Click += (_, _) => ShowPage("Pro");
        _historyUpsell.Controls.Add(historySeePro, 1, 0);
        AddAutoRow(layout, _historyUpsell);

        _historyRows = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0) };
        _historyRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddAutoRow(layout, _historyRows);
        SeedHistoryForTest();
        page.Controls.Add(card);
        RefreshHistoryUi();
    }

    private void AddHistoryEntry(VoiceCommandHistoryEntry entry)
    {
        _commandHistory.Insert(0, entry);
        // 0.45: 20 kept on free and in the default Pro mode; Unlimited (Pro) keeps every command for this session
        // up to the safety cap. History stays in memory only and clears when the app exits.
        TrimHistoryToRetention();
        RefreshHistoryUi();
    }

    private void TrimHistoryToRetention()
    {
        var limit = FreeTierPolicy.HistoryRetentionLimit(ProEntitlement.IsPro, _settings.ProHistoryMode);
        if (_commandHistory.Count > limit)
            _commandHistory.RemoveRange(limit, _commandHistory.Count - limit);
    }

    private void ClearHistory()
    {
        _commandHistory.Clear();
        RefreshHistoryUi();
    }

    private void RefreshHistoryUi()
    {
        if (_historyRows is null || _historyEmpty is null || _clearHistoryButton is null || IsDisposed) return;
        RefreshProHistorySettingsUi();
        _historyRows.SuspendLayout();
        try
        {
            var old = _historyRows.Controls.Cast<Control>().ToList();
            _historyRows.Controls.Clear();
            _historyRows.RowCount = 0;
            _historyRows.RowStyles.Clear();
            foreach (var control in old) control.Dispose();

            _historyEmpty.Visible = _commandHistory.Count == 0;
            _clearHistoryButton.Enabled = _commandHistory.Count > 0;
            // 0.40 free preview: 2 most recent + upsell. 0.45: Pro shows the 20 most recent by default, or every
            // retained entry when ProHistoryMode is Unlimited. The in-memory list is kept for the whole session, so
            // switching 20 -> Unlimited or unlocking Pro never loses entries (Unlimited -> 20 trims the visible tail
            // in OnProHistoryModeChanged).
            var isPro = ProEntitlement.IsPro;
            var proHistoryMode = _settings.ProHistoryMode;
            var showUpsell = FreeTierPolicy.ShouldShowHistoryUpsell(_commandHistory.Count, isPro);
            if (_historyUpsell is not null) _historyUpsell.Visible = showUpsell;
            if (_historyUpsellLabel is not null) _historyUpsellLabel.Text = showUpsell ? FreeTierPolicy.HistoryPreviewNote(_commandHistory.Count) : string.Empty;
            var shown = _commandHistory.Take(FreeTierPolicy.VisibleHistoryCount(_commandHistory.Count, isPro, proHistoryMode)).ToList();
            for (var i = 0; i < shown.Count; i++)
            {
                if (i > 0) AddHistoryDivider();
                AddHistoryRow(shown[i]);
            }
        }
        finally
        {
            _historyRows.ResumeLayout(true);
        }
        RelayoutCurrentPage();
    }

    private void AddHistoryRow(VoiceCommandHistoryEntry entry)
    {
        if (_historyRows is null) return;
        var row = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 2,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 2),
            Padding = new Padding(0),
            BackColor = _palette.CardBackground,
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
        row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        row.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var heardText = "Heard: " + ShortenHistory(entry.Transcript, 110);
        var heard = MakeLabel(heardText, 9.5F, FontStyle.Bold);
        heard.AutoSize = false;
        heard.Dock = DockStyle.Fill;
        heard.AutoEllipsis = true;
        heard.Height = 21;
        heard.Margin = new Padding(0, 0, 8, 0);

        var meta = MakeLabel(entry.Timestamp.ToLocalTime().ToString("HH:mm:ss") + "  ·  " + entry.Mode, 8.25F, FontStyle.Regular, "muted");
        meta.AutoSize = false;
        meta.Dock = DockStyle.Fill;
        meta.AutoEllipsis = true;
        meta.Height = 21;
        meta.TextAlign = ContentAlignment.MiddleRight;
        meta.Margin = new Padding(0);

        var resultText = "→  " + entry.Result + (string.IsNullOrWhiteSpace(entry.Detail) ? string.Empty : " — " + ShortenHistory(entry.Detail!, 110));
        var result = MakeLabel(resultText, 8.75F, FontStyle.Regular, entry.Success ? "success" : "danger");
        result.AutoSize = false;
        result.Dock = DockStyle.Fill;
        result.AutoEllipsis = true;
        result.Height = 19;
        result.Margin = new Padding(0, 1, 0, 0);

        row.Controls.Add(heard, 0, 0);
        row.Controls.Add(meta, 1, 0);
        row.Controls.Add(result, 0, 1);
        row.SetColumnSpan(result, 2);
        row.AccessibleName = heardText + ". " + entry.Result;

        var index = _historyRows.RowCount;
        _historyRows.RowCount = index + 1;
        _historyRows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _historyRows.Controls.Add(row, 0, index);
    }

    private void AddHistoryDivider()
    {
        if (_historyRows is null) return;
        var divider = new Panel { Height = 1, Dock = DockStyle.Fill, BackColor = _palette.Divider, Margin = new Padding(0, 3, 0, 3), Tag = "divider" };
        var index = _historyRows.RowCount;
        _historyRows.RowCount = index + 1;
        _historyRows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _historyRows.Controls.Add(divider, 0, index);
    }

    private static string ShortenHistory(string value, int maxLength)
    {
        var singleLine = value.Replace("\r", " ").Replace("\n", " ").Trim();
        if (singleLine.Length <= maxLength) return singleLine;
        return maxLength > 3 ? singleLine[..(maxLength - 3)] + "..." : singleLine[..maxLength];
    }

    /// <summary>
    /// 0.45 Settings -> APPLICATION: the Pro activity-history choice. "20 recent commands" is the default; "Unlimited"
    /// keeps every command for this session (in memory, safety-capped) until the app exits. Free users see the control
    /// disabled and keep the 2-entry preview with its upsell.
    /// </summary>
    private Control BuildProHistorySettingsCard()
    {
        var card = new CardPanel { Height = 226, Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16), AccessibleName = "Activity history" };
        var layout = NewCardLayout(card);
        AddCardTitle(layout, "Activity history", "Choose how many recent voice commands Pro shows on Home. History is kept in memory only and clears when the app exits.");

        _proHistoryCombo = new ModernComboBox { Name = "ProHistoryCombo", AccessibleName = "Pro history limit" };
        _proHistoryCombo.Items.AddRange(new object[] { FreeTierPolicy.ProHistoryRecentOption, FreeTierPolicy.ProHistoryUnlimitedOption });
        _proHistoryCombo.SelectedIndexChanged += OnProHistoryModeChanged;
        AddAutoRow(layout, MakeSoundComboRow("Pro history limit", "20 recent commands (default) shows the 20 most recent. Unlimited keeps every command until the app exits (up to 5,000; in memory only). Free always shows the 2 most recent with an upsell.", _proHistoryCombo));

        _proHistoryHelper = MakeLabel(string.Empty, 8.5F, FontStyle.Regular, "muted");
        _proHistoryHelper.AutoSize = false;
        _proHistoryHelper.Dock = DockStyle.Fill;
        _proHistoryHelper.Height = 42;
        _proHistoryHelper.Margin = new Padding(0, 0, 0, 0);
        _proHistoryHelper.UseMnemonic = false;
        AddAutoRow(layout, _proHistoryHelper);

        _proHistoryUiBuilt = true;
        RefreshProHistorySettingsUi();
        return card;
    }

    /// <summary>Syncs the Settings combo/helper with the saved ProHistoryMode and the current entitlement.</summary>
    private void RefreshProHistorySettingsUi()
    {
        if (!_proHistoryUiBuilt || IsDisposed || _proHistoryCombo is null || _proHistoryHelper is null) return;
        var previous = _proHistoryUiSyncing;
        _proHistoryUiSyncing = true;
        try
        {
            var isPro = ProEntitlement.IsPro;
            var mode = FreeTierPolicy.NormalizeProHistoryMode(_settings.ProHistoryMode);
            var label = FreeTierPolicy.ProHistoryModeOption(mode);
            var index = _proHistoryCombo.IndexOfLabel(label);
            if (index >= 0 && _proHistoryCombo.SelectedIndex != index) _proHistoryCombo.SelectedIndex = index;
            _proHistoryCombo.Enabled = isPro && !_maintenanceBusy && !_shutdownStarted;
            _proHistoryCombo.AccessibleDescription = isPro
                ? "Choose how many recent voice commands Pro shows on Home. Current: " + label + "."
                : "Pro setting. Free shows the 2 most recent commands; unlock Pro to choose 20 recent commands or Unlimited.";
            _proHistoryHelper.Text = !isPro
                ? "Pro setting: unlock Pro to choose 20 recent commands or Unlimited. Free always shows the 2 most recent commands with an upsell."
                : mode == FreeTierPolicy.ProHistoryUnlimitedMode
                    ? "Unlimited keeps every command from this session (up to " + FreeTierPolicy.ProHistoryUnlimitedSafetyCap.ToString("N0", CultureInfo.InvariantCulture) + "), in memory only; it clears when the app exits."
                    : "Showing the 20 most recent commands. Choose Unlimited to keep every command until the app exits (in memory only).";
        }
        finally
        {
            _proHistoryUiSyncing = previous;
        }
    }

    /// <summary>Persists a Pro history choice immediately, applies its retention and refreshes the Home history.</summary>
    private void OnProHistoryModeChanged(object? sender, EventArgs e)
    {
        if (_proHistoryUiSyncing || !_proHistoryUiBuilt || _proHistoryCombo is null) return;
        if (!ProEntitlement.IsPro)
        {
            RefreshProHistorySettingsUi();
            return;
        }
        var mode = string.Equals(_proHistoryCombo.SelectedItem as string, FreeTierPolicy.ProHistoryUnlimitedOption, StringComparison.Ordinal)
            ? FreeTierPolicy.ProHistoryUnlimitedMode
            : FreeTierPolicy.ProHistoryRecentMode;
        if (string.Equals(mode, FreeTierPolicy.NormalizeProHistoryMode(_settings.ProHistoryMode), StringComparison.Ordinal))
        {
            RefreshProHistorySettingsUi();
            return;
        }
        _settings.ProHistoryMode = mode;
        SaveSettings();
        // Unlimited -> 20 trims the retained list to the newest 20 (the Home rows refresh below). 20 -> Unlimited keeps
        // the current entries and records future ones up to the safety cap.
        TrimHistoryToRetention();
        AppLog.Info("PRO_HISTORY_SETTING: mode=" + mode + " retained=" + _commandHistory.Count);
        RefreshHistoryUi();
    }

    /// <summary>
    /// Test-only seam: HEXVOICE_E2E_HISTORY_SEED=N preloads N synthetic entries into the in-memory list (newest
    /// first) so a UI harness can exercise the free 2-entry preview, the Pro 20-recent default and the Pro Unlimited
    /// view without driving voice commands. The history stays in memory only; nothing is written to disk.
    /// </summary>
    private void SeedHistoryForTest()
    {
        var raw = Environment.GetEnvironmentVariable("HEXVOICE_E2E_HISTORY_SEED");
        if (string.IsNullOrWhiteSpace(raw) || !int.TryParse(raw, out var count)) return;
        count = Math.Clamp(count, 0, FreeTierPolicy.ProHistoryUnlimitedSafetyCap);
        if (count == 0) return;
        var now = DateTimeOffset.Now;
        for (var i = count; i >= 1; i--)
        {
            _commandHistory.Add(new VoiceCommandHistoryEntry(
                now.AddSeconds(-(count - i)),
                "Hands-free",
                "seeded command " + i,
                "Seeded result " + i,
                Success: true));
        }
        AppLog.Info("E2E_HISTORY_SEEDED count=" + count);
    }
}
