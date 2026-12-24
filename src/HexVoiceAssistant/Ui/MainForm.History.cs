using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal sealed partial class MainForm
{
    private const int MaxHistoryEntries = 20;
    private readonly List<VoiceCommandHistoryEntry> _commandHistory = new();
    private TableLayoutPanel? _historyRows;
    private Label? _historyEmpty;
    private ModernButton? _clearHistoryButton;
    // 0.40 free preview: the in-card note plus a See Pro link, shown only when free and older entries are hidden.
    private TableLayoutPanel? _historyUpsell;
    private Label? _historyUpsellLabel;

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
        if (_commandHistory.Count > MaxHistoryEntries)
            _commandHistory.RemoveRange(MaxHistoryEntries, _commandHistory.Count - MaxHistoryEntries);
        RefreshHistoryUi();
    }

    private void ClearHistory()
    {
        _commandHistory.Clear();
        RefreshHistoryUi();
    }

    private void RefreshHistoryUi()
    {
        if (_historyRows is null || _historyEmpty is null || _clearHistoryButton is null || IsDisposed) return;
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
            // 0.40: free shows the 2 most recent commands and offers Pro; Pro shows up to 5. The full 20-entry
            // in-memory list is kept either way, so unlocking Pro never loses entries.
            var isPro = ProEntitlement.IsPro;
            var showUpsell = FreeTierPolicy.ShouldShowHistoryUpsell(_commandHistory.Count, isPro);
            if (_historyUpsell is not null) _historyUpsell.Visible = showUpsell;
            if (_historyUpsellLabel is not null) _historyUpsellLabel.Text = showUpsell ? FreeTierPolicy.HistoryPreviewNote(_commandHistory.Count) : string.Empty;
            var shown = _commandHistory.Take(FreeTierPolicy.VisibleHistoryCount(_commandHistory.Count, isPro)).ToList();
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
    /// Test-only seam: HEXVOICE_E2E_HISTORY_SEED=N preloads N synthetic entries into the in-memory list (newest
    /// first) so a UI harness can exercise the free 2-entry preview and the Pro 5-entry view without driving voice
    /// commands. The history stays in memory only; nothing is written to disk.
    /// </summary>
    private void SeedHistoryForTest()
    {
        var raw = Environment.GetEnvironmentVariable("HEXVOICE_E2E_HISTORY_SEED");
        if (string.IsNullOrWhiteSpace(raw) || !int.TryParse(raw, out var count)) return;
        count = Math.Clamp(count, 0, MaxHistoryEntries);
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
