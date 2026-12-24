using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>One selectable action in the picker: display text plus the command phrase that gets inserted as a step.</summary>
internal sealed class RoutineActionChoice
{
    public RoutineActionChoice(string label, string phrase)
    {
        Label = label;
        Phrase = phrase;
    }

    public string Label { get; }
    public string Phrase { get; }

    public override string ToString() => Label;
}

/// <summary>
/// 0.46 action picker opened by the routine editor's "Add action" button. Three categories:
/// "Open application" lists the configured Commands apps and inserts <c>launch &lt;app name&gt;</c> (a phrase that
/// VoiceCommandParser resolves to that exact configured entry; verified by tests); "Common tasks" lists the curated
/// <see cref="RoutineActions.Presets"/> (each an existing voice command); "Custom command" accepts free text that is
/// added exactly as typed (only structurally validated - no arbitrary automation is promised). The picker only
/// chooses a phrase; the editor appends it to the steps field without discarding typed steps. Title:
/// <c>Add action - Hex Voice Assistant</c>. Controls: "Action type" combo (ActionCategory), "Action options" list
/// (ActionOptions), "Custom command" edit (ActionCustomInput), "Add to routine" / "Cancel" buttons, and the
/// "Action picker error" label.
/// </summary>
internal sealed class RoutineActionPickerDialog : Form
{
    private const string CategoryOpenApplication = "Open application";
    private const string CategoryCommonTasks = "Common tasks";
    private const string CategoryCustomCommand = "Custom command";

    private readonly ThemePalette _palette;
    private readonly List<RoutineActionChoice> _apps = new();
    private string? _appsError;
    private readonly ModernComboBox _categoryBox;
    private readonly ModernListBox _options;
    private readonly Label _optionsLabel;
    private readonly CardPanel _optionsCard;
    private readonly TableLayoutPanel _customHost;
    private readonly ModernTextBox _customBox;
    private readonly Label _previewLabel;
    private readonly Label _errorLabel;
    private readonly ModernButton _addButton;
    private readonly ModernButton _cancelButton;

    /// <summary>The phrase chosen when the picker closes with OK; null when cancelled.</summary>
    public string? SelectedPhrase { get; private set; }

    public RoutineActionPickerDialog(IWin32Window owner, ThemePalette palette)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(palette);
        _palette = palette;
        if (owner is Form ownerForm) Owner = ownerForm;

        try
        {
            foreach (var mapping in CommandMappings.List())
            {
                var name = (mapping.Name ?? string.Empty).Trim();
                if (name.Length == 0) continue;
                _apps.Add(new RoutineActionChoice(name, RoutineActions.OpenApplicationPhrase(name)));
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _appsError = ex.Message;
        }

        Text = "Add action - " + AppInfo.Name;
        Icon = BrandAssets.LoadAppIcon() ?? SystemIcons.Application;
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterParent;
        if (UiTestMode.Quiet)
        {
            StartPosition = FormStartPosition.Manual;
            Location = UiTestMode.Offscreen;
        }
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        BackColor = palette.WindowBackground;
        ForeColor = palette.TextPrimary;
        ClientSize = new Size(660, 570);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 0,
            Padding = new Padding(28, 22, 28, 20),
            Margin = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var heading = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10), Padding = new Padding(0), BackColor = palette.WindowBackground };
        heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heading.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        heading.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var title = RoutineDialogUi.MakeLabel(palette, "Add action", 17F, FontStyle.Bold, palette.TextPrimary, 600);
        title.Name = "ActionPickerTitle";
        title.Margin = new Padding(0, 0, 0, 2);
        var subtitle = RoutineDialogUi.MakeLabel(palette, "Choose an app, a common task, or type any voice command. The action is added to the end of the steps.", 9.25F, FontStyle.Regular, palette.TextSecondary, 600);
        subtitle.Name = "ActionPickerSubtitle";
        heading.Controls.Add(title, 0, 0);
        heading.Controls.Add(subtitle, 0, 1);
        RoutineDialogUi.AddRow(root, heading);

        var categoryLabel = RoutineDialogUi.MakeLabel(palette, "Action type", 9.25F, FontStyle.Bold, palette.TextPrimary, 600);
        categoryLabel.Margin = new Padding(0, 2, 0, 4);
        RoutineDialogUi.AddRow(root, categoryLabel);
        _categoryBox = new ModernComboBox
        {
            Name = "ActionCategory",
            AccessibleName = "Action type",
            Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point),
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 0, 0, 10),
        };
        _categoryBox.Items.AddRange(new object[] { CategoryOpenApplication, CategoryCommonTasks, CategoryCustomCommand });
        _categoryBox.ApplyTheme(palette, palette.WindowBackground);
        RoutineDialogUi.AddRow(root, _categoryBox);

        _optionsLabel = RoutineDialogUi.MakeLabel(palette, "Choose an app from your Commands list", 9F, FontStyle.Bold, palette.TextPrimary, 600);
        _optionsLabel.Name = "ActionOptionsLabel";
        _optionsLabel.Margin = new Padding(0, 2, 0, 4);
        RoutineDialogUi.AddRow(root, _optionsLabel);

        _optionsCard = new CardPanel
        {
            Height = 220,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(8),
            CornerRadius = 14,
        };
        _optionsCard.ApplyTheme(palette, palette.WindowBackground);
        _options = new ModernListBox
        {
            Name = "ActionOptions",
            AccessibleName = "Action options",
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
        };
        _options.ApplyTheme(palette, palette.WindowBackground);
        if (palette.IsDark) _options.HandleCreated += (_, _) => RoutineDialogUi.ApplyDarkScrollbarTheme(_options.Handle);
        _options.SelectedIndexChanged += (_, _) => OnOptionSelectionChanged();
        _options.DoubleClick += (_, _) => TryConfirm();
        _optionsCard.Controls.Add(_options);
        RoutineDialogUi.AddRow(root, _optionsCard);

        _customHost = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(0),
            BackColor = palette.WindowBackground,
            Visible = false,
        };
        _customHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _customHost.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _customHost.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _customBox = new ModernTextBox
        {
            Name = "ActionCustomInput",
            AccessibleName = "Custom command",
            PlaceholderText = "For example: set volume to 30",
            Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point),
            Height = 42,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 0, 0, 6),
        };
        _customBox.ApplyTheme(palette, palette.WindowBackground);
        _customBox.TextChanged += (_, _) => { HideError(); UpdateAddState(); };
        var customHint = RoutineDialogUi.MakeLabel(palette, "Any voice command the app already understands. It is added exactly as typed - nothing more is promised.", 8.5F, FontStyle.Regular, palette.TextSecondary, 600);
        customHint.Margin = new Padding(0, 0, 0, 4);
        _customHost.Controls.Add(_customBox, 0, 0);
        _customHost.Controls.Add(customHint, 0, 1);
        RoutineDialogUi.AddRow(root, _customHost);

        _previewLabel = RoutineDialogUi.MakeLabel(palette, string.Empty, 9F, FontStyle.Regular, palette.TextSecondary, 600);
        _previewLabel.Name = "ActionPreview";
        // No static AccessibleName: the UIA Name is the live preview text ("Adds step: ...").
        _previewLabel.Margin = new Padding(0, 2, 0, 4);
        RoutineDialogUi.AddRow(root, _previewLabel);

        _errorLabel = RoutineDialogUi.MakeLabel(palette, string.Empty, 9.25F, FontStyle.Regular, palette.Danger, 600);
        _errorLabel.Name = "RoutineActionError";
        // No static AccessibleName: the UIA Name is the validation message itself.
        _errorLabel.Margin = new Padding(0, 0, 0, 6);
        _errorLabel.Visible = false;
        RoutineDialogUi.AddRow(root, _errorLabel);

        _addButton = RoutineDialogUi.MakeButton(palette, "Add to routine", ButtonKind.Primary, 150, "AddActionConfirmButton");
        _addButton.Margin = new Padding(10, 0, 0, 0);
        _cancelButton = RoutineDialogUi.MakeButton(palette, "Cancel", ButtonKind.Secondary, 104, "CancelActionPickerButton");
        _cancelButton.DialogResult = DialogResult.Cancel;
        _addButton.Click += (_, _) => TryConfirm();
        _cancelButton.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        AcceptButton = _addButton;
        CancelButton = _cancelButton;

        var footer = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 0), Padding = new Padding(0), BackColor = palette.WindowBackground };
        footer.Controls.Add(_addButton);
        footer.Controls.Add(_cancelButton);
        RoutineDialogUi.AddRow(root, footer);

        _categoryBox.SelectedIndex = 0;
        _categoryBox.SelectedIndexChanged += (_, _) => OnCategoryChanged();
        OnCategoryChanged();
        Controls.Add(root);
    }

    private bool IsCustomCategory => _categoryBox.SelectedIndex == 2;

    private void OnCategoryChanged()
    {
        HideError();
        if (IsCustomCategory)
        {
            _optionsCard.Visible = false;
            _optionsLabel.Visible = false;
            _customHost.Visible = true;
            _previewLabel.Text = "Custom commands are added exactly as typed.";
            UpdateAddState();
            return;
        }

        _customHost.Visible = false;
        _optionsCard.Visible = true;
        _optionsLabel.Visible = true;
        _options.BeginUpdate();
        try
        {
            _options.Items.Clear();
            if (_categoryBox.SelectedIndex == 1)
            {
                _optionsLabel.Text = "Choose a common task";
                foreach (var preset in RoutineActions.Presets)
                    _options.Items.Add(new RoutineActionChoice(RoutineActions.PickerLabel(preset), preset.Phrase));
            }
            else
            {
                _optionsLabel.Text = _appsError is null ? "Choose an app from your Commands list" : "Your Commands apps could not be loaded";
                foreach (var app in _apps) _options.Items.Add(app);
            }
            _options.SelectedIndex = _options.Items.Count > 0 ? 0 : -1;
        }
        finally
        {
            _options.EndUpdate();
        }
        if (_categoryBox.SelectedIndex == 0 && _appsError is not null)
            ShowError("Could not read your Commands apps: " + _appsError);
        OnOptionSelectionChanged();
    }

    private void OnOptionSelectionChanged()
    {
        UpdatePreview();
        UpdateAddState();
    }

    private void UpdatePreview()
    {
        if (IsCustomCategory)
        {
            _previewLabel.Text = "Custom commands are added exactly as typed.";
            return;
        }
        if (_options.SelectedItem is RoutineActionChoice choice)
        {
            _previewLabel.Text = "Adds step: \"" + choice.Phrase + "\"";
            return;
        }
        _previewLabel.Text = _categoryBox.SelectedIndex == 0
            ? "No configured apps yet. Add one on the Commands page, or choose Common tasks."
            : "Choose a task to add.";
    }

    private void UpdateAddState()
    {
        _addButton.Enabled = IsCustomCategory
            ? _customBox.Text.Trim().Length > 0
            : _options.SelectedItem is RoutineActionChoice;
    }

    private void TryConfirm()
    {
        HideError();
        if (IsCustomCategory)
        {
            var command = _customBox.Text.Trim();
            if (!RoutineValidator.TryValidateStep(command, out var stepError))
            {
                ShowError(stepError);
                _customBox.Focus();
                return;
            }
            SelectedPhrase = command;
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        if (_options.SelectedItem is not RoutineActionChoice choice)
        {
            ShowError(_categoryBox.SelectedIndex == 0 && _appsError is null
                ? "No configured apps were found. Add an app on the Commands page first."
                : "Choose an action to add.");
            return;
        }
        SelectedPhrase = choice.Phrase;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void ShowError(string message)
    {
        _errorLabel.Text = message;
        _errorLabel.Visible = true;
    }

    private void HideError()
    {
        if (!_errorLabel.Visible && _errorLabel.Text.Length == 0) return;
        _errorLabel.Visible = false;
        _errorLabel.Text = string.Empty;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        WindowChrome.Apply(Handle, _palette);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (IsCustomCategory) _customBox.Focus();
        else _options.Focus();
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
}
