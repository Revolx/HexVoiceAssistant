using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal enum PendingUpdateCloseChoice
{
    Cancel,
    StayInTray,
    ExitAndUpdate,
}

internal sealed class PendingUpdateCloseDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly ModernButton _cancelButton;
    private readonly ModernButton _stayButton;
    private readonly ModernButton _exitButton;

    public PendingUpdateCloseChoice Choice { get; private set; } = PendingUpdateCloseChoice.Cancel;

    public PendingUpdateCloseDialog(string releaseTag, ThemePalette palette)
    {
        _palette = palette;
        Text = "Update ready - " + AppInfo.Name;
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        ShowInTaskbar = false;
        ShowIcon = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ClientSize = new Size(680, 340);
        BackColor = palette.WindowBackground;
        ForeColor = palette.TextPrimary;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(26),
            Margin = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var header = new Panel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), BackColor = palette.WindowBackground };
        var title = new Label
        {
            Text = "Update ready",
            AutoSize = true,
            Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            ForeColor = palette.TextPrimary,
            Location = new Point(0, 0),
            UseMnemonic = false,
        };
        var subtitle = new Label
        {
            Text = $"Version {releaseTag} is ready to install.",
            AutoSize = true,
            Font = new Font("Segoe UI", 9F),
            ForeColor = palette.TextSecondary,
            Location = new Point(1, 36),
            UseMnemonic = false,
        };
        header.Controls.Add(title);
        header.Controls.Add(subtitle);
        root.Controls.Add(header, 0, 0);

        var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0, 0, 0, 14) };
        card.ApplyTheme(palette, palette.WindowBackground);
        var body = new Label
        {
            Text = "Hex Voice Assistant is set to minimize to the tray when its window is closed. Exit now to install the update, or stay in the tray and install it when you exit later.",
            AutoSize = false,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9.5F),
            ForeColor = palette.TextSecondary,
            Margin = new Padding(0),
            UseMnemonic = false,
        };
        card.Controls.Add(body);
        root.Controls.Add(card, 0, 1);

        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, AutoSize = true, Margin = new Padding(0), Padding = new Padding(0) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _cancelButton = new ModernButton
        {
            Text = "Cancel",
            Kind = ButtonKind.Secondary,
            Size = new Size(92, 38),
            Margin = new Padding(0, 0, 10, 0),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
        };
        _stayButton = new ModernButton
        {
            Text = "Stay in tray",
            Kind = ButtonKind.Secondary,
            Size = new Size(132, 38),
            Margin = new Padding(0, 0, 10, 0),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
        };
        _exitButton = new ModernButton
        {
            Text = "Exit and update",
            Kind = ButtonKind.Primary,
            Size = new Size(154, 38),
            Margin = new Padding(0),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
        };
        _cancelButton.ApplyTheme(palette, palette.WindowBackground);
        _stayButton.ApplyTheme(palette, palette.WindowBackground);
        _exitButton.ApplyTheme(palette, palette.WindowBackground);
        _cancelButton.Click += (_, _) => Finish(PendingUpdateCloseChoice.Cancel, DialogResult.Cancel);
        _stayButton.Click += (_, _) => Finish(PendingUpdateCloseChoice.StayInTray, DialogResult.OK);
        _exitButton.Click += (_, _) => Finish(PendingUpdateCloseChoice.ExitAndUpdate, DialogResult.OK);
        AcceptButton = _exitButton;
        CancelButton = _cancelButton;

        footer.Controls.Add(_cancelButton, 1, 0);
        footer.Controls.Add(_stayButton, 2, 0);
        footer.Controls.Add(_exitButton, 3, 0);
        root.Controls.Add(footer, 0, 2);
        Controls.Add(root);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowChrome.Apply(Handle, _palette);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _exitButton.Focus();
    }

    private void Finish(PendingUpdateCloseChoice choice, DialogResult result)
    {
        Choice = choice;
        DialogResult = result;
        Close();
    }
}
