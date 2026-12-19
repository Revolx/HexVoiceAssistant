using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal sealed class HandsFreeConsentDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly ToggleSwitch _consentToggle;
    private readonly ModernButton _acceptButton;
    private readonly ModernButton _cancelButton;
    private readonly bool _informational;
    private readonly bool _handsFreeOn;
    private readonly bool _canTurnOn;

    public bool Accepted { get; private set; }

    public HandsFreeConsentDialog(ThemePalette palette, string wakePhrase, string stopPhrase, bool informational = false, bool handsFreeOn = false, bool canTurnOn = true)
    {
        _palette = palette;
        _informational = informational;
        _handsFreeOn = handsFreeOn;
        _canTurnOn = canTurnOn;
        Text = (informational ? "How hands-free handles audio" : "Turn on hands-free?") + " - " + AppInfo.Name;
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterParent;
        if (UiTestMode.Quiet)
        {
            StartPosition = FormStartPosition.Manual;
            Location = UiTestMode.Offscreen;
            ShowInTaskbar = false;
        }
        TopMost = true;
        ShowInTaskbar = false;
        ShowIcon = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        BackColor = palette.CardBackground;
        ForeColor = palette.TextPrimary;
        ClientSize = new Size(620, informational ? 540 : 580);
        AutoScroll = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(26, 22, 26, 20),
            Margin = new Padding(0),
            BackColor = palette.CardBackground,
            AutoSize = true,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var heading = MakeLabel(informational ? "How hands-free handles audio" : "Turn on hands-free?", 17F, FontStyle.Bold, palette);
        heading.Margin = new Padding(0, 0, 0, 6);
        root.Controls.Add(heading, 0, 0);

        var body = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 0, Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0), BackColor = palette.CardBackground };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddSection(body, palette, "Microphone stays open", "While hands-free is on and the assistant is running, the microphone stays open between commands. Stop the assistant at any time to close it.");
        AddSection(body, palette, "Audio is processed locally by Hex", "Hex handles microphone capture and transcription locally on this PC, including speech before the wake phrase. This app checks the live transcript for the wake phrase and does not send audio to the cloud.");
        AddSection(body, palette, "Commands need your wake phrase", "Commands run only after \"" + wakePhrase + "\" is heard at the beginning of an utterance. Live captions appear only after the wake phrase; other speech is not treated as a command.");
        var ending = string.IsNullOrWhiteSpace(stopPhrase)
            ? "Pause for the configured silence grace to finish the current command."
            : "Say \"" + stopPhrase + "\" or pause for the configured silence grace to finish the current command.";
        AddSection(body, palette, "Ending a command", ending + " The microphone stays open for the next wake phrase. Use Stop assistant or the tray menu to close the mic.");
        AddSection(body, palette, "Your data", "In hands-free mode, this app discards pre-wake text and does not save transcripts. Its activity log records only metadata and executed action names. Hex keeps its own local logs and settings.");
        AddSection(body, palette, "While hands-free is capturing", "Hex ignores its own dictation shortcut and CLI start/stop commands for that capture, and shows its recording HUD. Hex audio settings such as while-dictating behavior still apply.");
        root.Controls.Add(body, 0, 1);

        // Informational mode is a plain explanation: when hands-free is already on (for example while it is
        // listening), there is no "Turn on hands-free" button at all. When it is off, the button is active and
        // leads into the normal consent flow; it is only disabled while the assistant is running (with a note).
        var showTurnOnInInfo = informational && !handsFreeOn;
        var showStopNote = informational && !handsFreeOn && !canTurnOn;
        var footerRowCount = !informational || showStopNote ? 2 : 1;
        var footer = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = footerRowCount, Dock = DockStyle.Fill, Margin = new Padding(0, 14, 0, 0), Padding = new Padding(0), BackColor = palette.CardBackground };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < footer.RowCount; i++) footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _consentToggle = new ToggleSwitch { AccessibleName = "I understand and want to turn on hands-free" };
        _consentToggle.ApplyTheme(palette, palette.CardBackground);
        _acceptButton = new ModernButton { Text = "Turn on hands-free", Kind = ButtonKind.Primary, Size = new Size(190, 38), Enabled = informational ? canTurnOn : false, Font = new Font("Segoe UI", 9F, FontStyle.Bold) };
        _cancelButton = new ModernButton { Text = informational ? "Close" : "Cancel", Kind = ButtonKind.Secondary, Size = new Size(100, 38), Font = new Font("Segoe UI", 9F, FontStyle.Bold) };
        _acceptButton.ApplyTheme(palette, palette.CardBackground);
        _cancelButton.ApplyTheme(palette, palette.CardBackground);
        _acceptButton.Click += (_, _) => { Accepted = true; DialogResult = DialogResult.OK; Close(); };
        _cancelButton.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        CancelButton = _cancelButton;

        var row = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0), BackColor = palette.CardBackground };
        if (!informational || showTurnOnInInfo) row.Controls.Add(_acceptButton);
        row.Controls.Add(_cancelButton);
        if (!informational)
        {
            var consentRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(0), BackColor = palette.CardBackground };
            var consentLabel = MakeLabel("I understand and want to turn on hands-free.", 9.5F, FontStyle.Bold, palette);
            consentLabel.Margin = new Padding(0, 4, 8, 0);
            consentRow.Controls.Add(consentLabel);
            consentRow.Controls.Add(_consentToggle);
            _consentToggle.CheckedChanged += (_, _) => { _acceptButton.Enabled = _consentToggle.Checked; _acceptButton.Invalidate(); };
            footer.Controls.Add(consentRow, 0, 0);
            footer.Controls.Add(row, 0, 1);
        }
        else
        {
            if (showStopNote)
            {
                var stopNote = MakeLabel("Stop the assistant first to turn on hands-free.", 8.75F, FontStyle.Regular, palette);
                stopNote.ForeColor = palette.TextSecondary;
                stopNote.Margin = new Padding(0, 0, 0, 6);
                footer.Controls.Add(stopNote, 0, 0);
            }
            footer.Controls.Add(row, 0, footerRowCount - 1);
        }
        root.Controls.Add(footer, 0, 2);
        Controls.Add(root);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowChrome.Apply(Handle, _palette);
    }

    protected override bool ShowWithoutActivation => UiTestMode.Quiet || base.ShowWithoutActivation;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            return UiTestMode.ApplyNoActivate(cp);
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!_informational) _consentToggle.Focus();
        else if (_handsFreeOn == false && _canTurnOn) _acceptButton.Focus();
        else _cancelButton.Focus();
    }

    private static Label MakeLabel(string text, float size, FontStyle style, ThemePalette palette) =>
        new()
        {
            Text = text,
            AutoSize = true,
            MaximumSize = new Size(560, 0),
            Font = new Font("Segoe UI", size, style),
            ForeColor = palette.TextPrimary,
            UseMnemonic = false,
            Margin = new Padding(0),
            BackColor = palette.CardBackground,
        };

    private static void AddSection(TableLayoutPanel body, ThemePalette palette, string title, string text)
    {
        var heading = MakeLabel(title, 9.75F, FontStyle.Bold, palette);
        heading.Margin = new Padding(0, 8, 0, 1);
        var paragraph = MakeLabel(text, 9F, FontStyle.Regular, palette);
        paragraph.ForeColor = palette.TextSecondary;
        paragraph.Margin = new Padding(0, 0, 0, 4);
        var row = body.RowCount;
        body.RowCount = row + 2;
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.Controls.Add(heading, 0, row);
        body.Controls.Add(paragraph, 0, row + 1);
    }
}