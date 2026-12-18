using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

internal enum UpdateInstallChoice
{
    Cancel,
    InstallOnExit,
    RestartNow,
}

internal sealed class UpdateChoiceDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly ModernButton _laterButton;
    private readonly ModernButton _restartButton;
    private readonly ModernButton _installOnExitButton;

    public UpdateInstallChoice Choice { get; private set; } = UpdateInstallChoice.Cancel;

    public UpdateChoiceDialog(string releaseTag, string currentVersion, ThemePalette palette)
    {
        _palette = palette;
        Text = "Update available - " + AppInfo.Name;
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        ShowInTaskbar = false;
        ShowIcon = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ClientSize = new Size(700, 400);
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
            Text = "Update available",
            AutoSize = true,
            Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            ForeColor = palette.TextPrimary,
            Location = new Point(0, 0),
            UseMnemonic = false,
        };
        var subtitle = new Label
        {
            Text = $"Version {releaseTag} is available. You have v{currentVersion}.",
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
        var cardLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = new Padding(0), Padding = new Padding(0) };
        cardLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        cardLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        cardLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        cardLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        cardLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        cardLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var installTitle = new Label
        {
            Text = "Install on exit",
            AutoSize = true,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = palette.TextPrimary,
            Margin = new Padding(0, 0, 0, 2),
            UseMnemonic = false,
        };
        var installBody = new Label
        {
            Text = "Download and verify the update now, then keep working. It installs quietly when you next fully exit Hex Voice Assistant, and the new version starts the next time you open it. You can also click Restart to update later on the Updates page.",
            AutoSize = false,
            Dock = DockStyle.Fill,
            Height = 58,
            Font = new Font("Segoe UI", 9F),
            ForeColor = palette.TextSecondary,
            Margin = new Padding(0, 0, 0, 10),
            UseMnemonic = false,
        };
        var divider = new Panel { Height = 1, Dock = DockStyle.Fill, BackColor = palette.Divider, Margin = new Padding(0, 0, 0, 12) };
        var restartTitle = new Label
        {
            Text = "Restart now",
            AutoSize = true,
            Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
            ForeColor = palette.TextPrimary,
            Margin = new Padding(0, 0, 0, 2),
            UseMnemonic = false,
        };
        var restartBody = new Label
        {
            Text = "Download and install immediately. Hex Voice Assistant closes, updates, and reopens the new version.",
            AutoSize = false,
            Dock = DockStyle.Fill,
            Height = 38,
            Font = new Font("Segoe UI", 9F),
            ForeColor = palette.TextSecondary,
            Margin = new Padding(0),
            UseMnemonic = false,
        };
        cardLayout.Controls.Add(installTitle, 0, 0);
        cardLayout.Controls.Add(installBody, 0, 1);
        cardLayout.Controls.Add(divider, 0, 2);
        cardLayout.Controls.Add(restartTitle, 0, 3);
        cardLayout.Controls.Add(restartBody, 0, 4);
        card.Controls.Add(cardLayout);
        root.Controls.Add(card, 0, 1);

        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, AutoSize = true, Margin = new Padding(0), Padding = new Padding(0) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _laterButton = new ModernButton
        {
            Text = "Later",
            Kind = ButtonKind.Secondary,
            Size = new Size(92, 38),
            Margin = new Padding(0, 0, 10, 0),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
        };
        _restartButton = new ModernButton
        {
            Text = "Restart now",
            Kind = ButtonKind.Secondary,
            Size = new Size(132, 38),
            Margin = new Padding(0, 0, 10, 0),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
        };
        _installOnExitButton = new ModernButton
        {
            Text = "Install on exit",
            Kind = ButtonKind.Primary,
            Size = new Size(154, 38),
            Margin = new Padding(0),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
        };
        _laterButton.ApplyTheme(palette, palette.WindowBackground);
        _restartButton.ApplyTheme(palette, palette.WindowBackground);
        _installOnExitButton.ApplyTheme(palette, palette.WindowBackground);
        _laterButton.Click += (_, _) => Finish(UpdateInstallChoice.Cancel, DialogResult.Cancel);
        _restartButton.Click += (_, _) => Finish(UpdateInstallChoice.RestartNow, DialogResult.OK);
        _installOnExitButton.Click += (_, _) => Finish(UpdateInstallChoice.InstallOnExit, DialogResult.OK);
        AcceptButton = _installOnExitButton;
        CancelButton = _laterButton;

        footer.Controls.Add(_laterButton, 1, 0);
        footer.Controls.Add(_restartButton, 2, 0);
        footer.Controls.Add(_installOnExitButton, 3, 0);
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
        _installOnExitButton.Focus();
    }

    private void Finish(UpdateInstallChoice choice, DialogResult result)
    {
        Choice = choice;
        DialogResult = result;
        Close();
    }
}
