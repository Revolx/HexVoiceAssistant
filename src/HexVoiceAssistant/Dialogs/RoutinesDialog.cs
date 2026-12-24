using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// Pro → Voice Routines manager. Loads <c>routines.json</c> through <see cref="RoutineStore"/> when constructed and
/// saves on every add, edit or delete through the same store, so validation failures and IO errors never leave the
/// list and the file out of step. Themed with the supplied <see cref="ThemePalette"/> and owned by the caller's window.
/// </summary>
/// <remarks>
/// Public controls (UIA Name / Control.Name):
/// list "Routines list" (RoutinesList); buttons "Add routine" (AddRoutineButton), "Edit routine"
/// (EditRoutineButton), "Delete routine" (DeleteRoutineButton), "Close" (CloseRoutinesButton); empty state
/// "No routines yet" (RoutinesEmptyLabel); errors "Routines error" (RoutinesError) and "Routines load error"
/// (RoutinesLoadError). The editor opened by Add/Edit has fields "Routine name" (RoutineNameInput),
/// "Schedule" (RoutineScheduleKind combo: Off / Once / Daily), "Schedule date" (RoutineScheduleDate),
/// "Schedule time" (RoutineScheduleTime), "Trigger phrases" (RoutinePhrasesInput), "Steps" (RoutineStepsInput),
/// button "Add action" (AddActionButton) and buttons "Save routine" / "Cancel". Add action opens the action picker
/// (see <see cref="RoutineActionPickerDialog"/>).
/// </remarks>
public sealed class RoutinesDialog : Form
{
    private readonly ThemePalette _palette;
    private readonly List<VoiceRoutine> _routines = new();
    private readonly RoutineListBox _list;
    private readonly Label _emptyLabel;
    private readonly Label _loadErrorLabel;
    private readonly Label _errorLabel;
    private readonly ModernButton _addButton;
    private readonly ModernButton _editButton;
    private readonly ModernButton _deleteButton;
    private readonly ModernButton _closeButton;
    private string? _loadError;

    /// <summary>True once this dialog has successfully saved routines.json (after an add, edit or delete).</summary>
    public bool Changed { get; private set; }

    /// <summary>Raised on the UI thread after each successful save; use it to refresh / reload matching state.</summary>
    public event Action? RoutinesChanged;

    /// <summary>Null when the file loaded cleanly; otherwise the friendly load error that is shown in the dialog.</summary>
    public string? LoadError => _loadError;

    /// <summary>Snapshot of the routines currently shown by the dialog (in store order).</summary>
    public IReadOnlyList<VoiceRoutine> Routines => _routines.ToArray();

    public RoutinesDialog(IWin32Window owner, ThemePalette palette)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(palette);
        _palette = palette;
        if (owner is Form ownerForm) Owner = ownerForm;

        Text = "Voice Routines - " + AppInfo.Name;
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
        ClientSize = new Size(820, 620);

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

        // Header
        var header = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4), Padding = new Padding(0), BackColor = palette.WindowBackground };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var title = RoutineDialogUi.MakeLabel(palette, "Voice Routines", 18F, FontStyle.Bold, palette.TextPrimary, 760);
        title.Name = "RoutinesTitle";
        title.Margin = new Padding(0, 0, 0, 2);
        var subtitle = RoutineDialogUi.MakeLabel(palette, "Say a trigger phrase, or let a schedule run a routine while " + (SpeechEnginePolicy.UsesLegacyHex ? "Hex" : AppInfo.Name) + " is open. Steps are existing voice commands.", 9.25F, FontStyle.Regular, palette.TextSecondary, 760);
        subtitle.Name = "RoutinesSubtitle";
        header.Controls.Add(title, 0, 0);
        header.Controls.Add(subtitle, 0, 1);
        RoutineDialogUi.AddRow(root, header);

        // Load errors replace the list with a banner; editing stays disabled so a corrupt file is never overwritten.
        _loadErrorLabel = RoutineDialogUi.MakeLabel(palette, string.Empty, 9.25F, FontStyle.Regular, palette.Danger, 760);
        _loadErrorLabel.Name = "RoutinesLoadError";
        _loadErrorLabel.AccessibleName = "Routines load error";
        _loadErrorLabel.Margin = new Padding(0, 8, 0, 0);
        _loadErrorLabel.Visible = false;
        RoutineDialogUi.AddRow(root, _loadErrorLabel);

        // Routine list (owner-drawn rows: name, trigger phrases, step count, and the schedule when one is set)
        var listCard = new CardPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 12, 0, 8),
            Padding = new Padding(8),
            CornerRadius = 18,
        };
        listCard.ApplyTheme(palette, palette.WindowBackground);
        _list = new RoutineListBox(palette)
        {
            Name = "RoutinesList",
            AccessibleName = "Routines list",
            AccessibleRole = AccessibleRole.List,
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
        };
        _emptyLabel = new Label
        {
            Name = "RoutinesEmptyLabel",
            AccessibleName = "No routines yet",
            Text = "No routines yet.\r\nChoose Add routine to create your first one.",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            AutoSize = false,
            UseMnemonic = false,
            TabStop = false,
            ForeColor = palette.TextSecondary,
            BackColor = palette.CardBackground,
            Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point),
            Margin = new Padding(0),
            Visible = false,
        };
        if (palette.IsDark) _list.HandleCreated += (_, _) => RoutineDialogUi.ApplyDarkScrollbarTheme(_list.Handle);
        _list.SelectedIndexChanged += (_, _) => UpdateActionState();
        _list.DoubleClick += (_, _) => EditRoutine();
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                EditRoutine();
            }
            else if (e.KeyCode == Keys.Delete)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                DeleteRoutine();
            }
        };
        listCard.Controls.Add(_list);
        listCard.Controls.Add(_emptyLabel);
        _emptyLabel.BringToFront();
        RoutineDialogUi.AddRow(root, listCard, SizeType.Percent);

        // Save / delete errors sit just above the buttons.
        _errorLabel = RoutineDialogUi.MakeLabel(palette, string.Empty, 9.25F, FontStyle.Regular, palette.Danger, 760);
        _errorLabel.Name = "RoutinesError";
        _errorLabel.AccessibleName = "Routines error";
        _errorLabel.Margin = new Padding(0, 0, 0, 6);
        _errorLabel.Visible = false;
        RoutineDialogUi.AddRow(root, _errorLabel);

        // Buttons
        _addButton = RoutineDialogUi.MakeButton(palette, "Add routine", ButtonKind.Primary, 138, "AddRoutineButton", 10);
        _editButton = RoutineDialogUi.MakeButton(palette, "Edit routine", ButtonKind.Secondary, 126, "EditRoutineButton", 10);
        _deleteButton = RoutineDialogUi.MakeButton(palette, "Delete routine", ButtonKind.DangerSubtle, 138, "DeleteRoutineButton");
        _closeButton = RoutineDialogUi.MakeButton(palette, "Close", ButtonKind.Secondary, 96, "CloseRoutinesButton");
        _addButton.Click += (_, _) => AddRoutine();
        _editButton.Click += (_, _) => EditRoutine();
        _deleteButton.Click += (_, _) => DeleteRoutine();
        _closeButton.Click += (_, _) => Close();
        CancelButton = _closeButton;

        var footer = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 0), Padding = new Padding(0), BackColor = palette.WindowBackground };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var leftButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, Anchor = AnchorStyles.Left, Margin = new Padding(0), Padding = new Padding(0), BackColor = palette.WindowBackground };
        leftButtons.Controls.Add(_addButton);
        leftButtons.Controls.Add(_editButton);
        leftButtons.Controls.Add(_deleteButton);
        var rightButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, Anchor = AnchorStyles.Right, Margin = new Padding(0), Padding = new Padding(0), BackColor = palette.WindowBackground };
        rightButtons.Controls.Add(_closeButton);
        footer.Controls.Add(leftButtons, 0, 0);
        footer.Controls.Add(rightButtons, 1, 0);
        RoutineDialogUi.AddRow(root, footer);

        Controls.Add(root);
        LoadRoutines();
    }

    /// <summary>Reads routines.json; a missing file is simply empty. A corrupt file shows a friendly banner and disables editing.</summary>
    private void LoadRoutines()
    {
        try
        {
            _routines.Clear();
            _routines.AddRange(RoutineStore.Load());
        }
        catch (InvalidDataException ex)
        {
            _loadError = ex.Message;
            AppLog.Error("ROUTINES_LOAD_FAILED: " + ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _loadError = "Routines could not be loaded: " + ex.Message + " Try again in a moment.";
            AppLog.Error("ROUTINES_LOAD_FAILED: " + ex.Message);
        }

        if (_loadError is not null)
        {
            _loadErrorLabel.Text = _loadError;
            _loadErrorLabel.Visible = true;
        }
        RefreshList(-1);
    }

    private void RefreshList(int selectIndex)
    {
        _list.BeginUpdate();
        try
        {
            _list.Items.Clear();
            foreach (var routine in _routines) _list.Items.Add(new RoutineListItem(routine));
        }
        finally
        {
            _list.EndUpdate();
        }

        if (_loadError is not null)
        {
            _emptyLabel.Text = "Routines can't be shown because the saved routines are damaged.\r\nClose this window, then reset your saved routines to start fresh.";
            _emptyLabel.Visible = true;
            _list.Visible = false;
        }
        else
        {
            _emptyLabel.Text = "No routines yet.\r\nChoose Add routine to create your first one.";
            _emptyLabel.Visible = _routines.Count == 0;
            _list.Visible = _routines.Count > 0;
            if (_routines.Count > 0)
            {
                var target = selectIndex >= 0 ? selectIndex : (_list.SelectedIndex >= 0 ? _list.SelectedIndex : 0);
                _list.SelectedIndex = Math.Min(target, _routines.Count - 1);
            }
        }
        UpdateActionState();
    }

    private void UpdateActionState()
    {
        var canEdit = _loadError is null && _routines.Count > 0;
        var hasSelection = canEdit && _list.SelectedIndex >= 0 && _list.SelectedIndex < _routines.Count;
        _addButton.Enabled = _loadError is null;
        _editButton.Enabled = hasSelection;
        _deleteButton.Enabled = hasSelection;
    }

    private void AddRoutine()
    {
        if (_loadError is not null) return;
        HideError();
        using var editor = new RoutineEditorDialog(this, _palette, existing: null, draft => TrySaveRoutine(draft, -1));
        editor.ShowDialog(this);
    }

    private void EditRoutine()
    {
        if (_loadError is not null) return;
        var index = _list.SelectedIndex;
        if (index < 0 || index >= _routines.Count) return;
        HideError();
        using var editor = new RoutineEditorDialog(this, _palette, _routines[index], draft => TrySaveRoutine(draft, index));
        editor.ShowDialog(this);
    }

    private void DeleteRoutine()
    {
        if (_loadError is not null) return;
        var index = _list.SelectedIndex;
        if (index < 0 || index >= _routines.Count) return;
        HideError();
        var routine = _routines[index];
        using var confirm = new ConfirmActionDialog(_palette, "Delete routine?", "Delete \"" + routine.Name + "\"? This cannot be undone.", "Delete");
        if (confirm.ShowDialog(this) != DialogResult.OK) return;

        var candidate = new List<VoiceRoutine>(_routines);
        candidate.RemoveAt(index);
        var saveError = Persist(candidate);
        if (saveError is not null)
        {
            ShowError(saveError);
            return;
        }
        _routines.Clear();
        _routines.AddRange(candidate);
        Changed = true;
        RefreshList(Math.Min(index, _routines.Count - 1));
        RoutinesChanged?.Invoke();
    }

    /// <summary>
    /// Validates the draft against the other routines, reconciles its schedule with the stored LastRunKey (unchanged
    /// schedules keep it; a new/changed Daily time already passed today starts tomorrow), saves the whole candidate
    /// list, then updates the UI.
    /// </summary>
    private string? TrySaveRoutine(VoiceRoutine draft, int editingIndex)
    {
        var existing = editingIndex >= 0 && editingIndex < _routines.Count ? _routines[editingIndex] : null;
        var prepared = draft with { Schedule = RoutineSchedules.ForSavedDraft(draft.Schedule, existing?.Schedule, DateTime.Now) };

        var candidate = new List<VoiceRoutine>(_routines);
        if (editingIndex >= 0 && editingIndex < candidate.Count)
        {
            candidate[editingIndex] = prepared;
        }
        else
        {
            editingIndex = candidate.Count;
            candidate.Add(prepared);
        }

        if (!RoutineValidator.TryValidate(prepared, _routines, out var validationError, editingIndex))
            return validationError;

        var saveError = Persist(candidate);
        if (saveError is not null) return saveError;

        _routines.Clear();
        _routines.AddRange(candidate);
        Changed = true;
        HideError();
        RefreshList(editingIndex);
        RoutinesChanged?.Invoke();
        return null;
    }

    private string? Persist(List<VoiceRoutine> candidate)
    {
        try
        {
            RoutineStore.Save(candidate);
            return null;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppLog.Error("ROUTINES_SAVE_FAILED: " + ex.Message);
            return "Could not save routines: " + ex.Message;
        }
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
        if (_loadError is not null || _routines.Count == 0) _addButton.Focus();
        else _list.Focus();
    }

    /// <summary>There is no single default action here, so Enter activates whichever button currently has focus.</summary>
    protected override bool ProcessDialogKey(Keys keyData)
    {
        if ((keyData & Keys.KeyCode) == Keys.Enter && (keyData & (Keys.Control | Keys.Alt)) == 0 && ActiveControl is Button button && button.Enabled)
        {
            button.PerformClick();
            return true;
        }
        return base.ProcessDialogKey(keyData);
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

/// <summary>
/// Add/Edit routine form. Fields: Name; optional Schedule (Off / Once / Daily, with a YYYY-MM-DD date for Once and an
/// HH:mm time for Once/Daily); Trigger phrases (optional when scheduled); Steps (one existing voice command per line),
/// with an Add action button opening <see cref="RoutineActionPickerDialog"/> (appends to the typed steps; existing
/// text is preserved). Save validates the draft first (new/changed Once must be in the future); only a valid,
/// successfully saved routine closes the form with <see cref="DialogResult.OK"/> and a non-null <see cref="Result"/>.
/// The save callback returns null on success or a friendly error to show without closing (so typed input is kept).
/// </summary>
internal sealed class RoutineEditorDialog : Form
{
    private const string ScheduleOffLabel = "Off";
    private const string ScheduleOnceLabel = "Once";
    private const string ScheduleDailyLabel = "Daily";

    private readonly ThemePalette _palette;
    private readonly Func<VoiceRoutine, string?> _save;
    private readonly RoutineSchedule? _existingSchedule;
    private readonly ModernTextBox _nameBox;
    private readonly ModernComboBox _scheduleKindBox;
    private readonly ModernTextBox _scheduleDateBox;
    private readonly ModernTextBox _scheduleTimeBox;
    private readonly TextBox _phrasesBox;
    private readonly TextBox _stepsBox;
    private readonly Label _errorLabel;
    private readonly ModernButton _saveButton;
    private readonly ModernButton _cancelButton;

    /// <summary>The saved draft on success; null when the editor was cancelled or never saved.</summary>
    public VoiceRoutine? Result { get; private set; }

    public RoutineEditorDialog(IWin32Window owner, ThemePalette palette, VoiceRoutine? existing, Func<VoiceRoutine, string?> save)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentNullException.ThrowIfNull(save);
        _palette = palette;
        _save = save;
        _existingSchedule = existing?.Schedule;
        if (owner is Form ownerForm) Owner = ownerForm;

        var editing = existing is not null;
        Text = (editing ? "Edit routine" : "Add routine") + " - " + AppInfo.Name;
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
        ClientSize = new Size(700, 660);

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
        var title = RoutineDialogUi.MakeLabel(palette, editing ? "Edit routine" : "Add routine", 17F, FontStyle.Bold, palette.TextPrimary, 640);
        title.Name = "RoutineEditorTitle";
        title.Margin = new Padding(0, 0, 0, 2);
        var subtitle = RoutineDialogUi.MakeLabel(palette, "A trigger phrase or schedule runs the steps in order. Matching a phrase ignores case, punctuation, and extra spaces.", 9.25F, FontStyle.Regular, palette.TextSecondary, 640);
        subtitle.Name = "RoutineEditorSubtitle";
        heading.Controls.Add(title, 0, 0);
        heading.Controls.Add(subtitle, 0, 1);
        RoutineDialogUi.AddRow(root, heading);

        var nameLabel = RoutineDialogUi.MakeLabel(palette, "Name", 9.25F, FontStyle.Bold, palette.TextPrimary, 640);
        nameLabel.Name = "RoutineNameLabel";
        nameLabel.Margin = new Padding(0, 4, 0, 4);
        RoutineDialogUi.AddRow(root, nameLabel);

        _nameBox = new ModernTextBox
        {
            Name = "RoutineNameInput",
            AccessibleName = "Routine name",
            PlaceholderText = "For example: Focus mode",
            Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point),
            Height = 42,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 0, 0, 12),
        };
        _nameBox.Text = existing?.Name ?? string.Empty;
        _nameBox.ApplyTheme(palette, palette.WindowBackground);
        _nameBox.TextChanged += (_, _) => HideError();
        RoutineDialogUi.AddRow(root, _nameBox);

        // 0.46 optional schedule: themed text fields (not a native DateTimePicker) so the dialog matches the app theme.
        RoutineDialogUi.AddRow(root, RoutineDialogUi.MakeFieldHeader(palette, "Schedule", "Optional · Once: date + time; Daily: time · runs only while the app is open"));
        var scheduleRow = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 1,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 12),
            Padding = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        scheduleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 205));
        scheduleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        scheduleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        scheduleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        scheduleRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _scheduleKindBox = new ModernComboBox
        {
            Name = "RoutineScheduleKind",
            AccessibleName = "Schedule",
            Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point),
            Size = new Size(193, 40),
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 0, 12, 0),
        };
        _scheduleKindBox.Items.AddRange(new object[] { ScheduleOffLabel, ScheduleOnceLabel, ScheduleDailyLabel });
        _scheduleDateBox = new ModernTextBox
        {
            Name = "RoutineScheduleDate",
            AccessibleName = "Schedule date",
            PlaceholderText = "Date: YYYY-MM-DD",
            Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point),
            Height = 42,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 0, 12, 0),
            Text = existing?.Schedule?.Date is { } existingDate ? RoutineSchedules.DateText(existingDate) : string.Empty,
        };
        _scheduleTimeBox = new ModernTextBox
        {
            Name = "RoutineScheduleTime",
            AccessibleName = "Schedule time",
            PlaceholderText = "Time: HH:mm",
            Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point),
            Height = 42,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0),
            Text = existing?.Schedule?.Time is { } existingTime ? RoutineSchedules.TimeText(existingTime) : string.Empty,
        };
        _scheduleDateBox.ApplyTheme(palette, palette.WindowBackground);
        _scheduleTimeBox.ApplyTheme(palette, palette.WindowBackground);
        _scheduleKindBox.ApplyTheme(palette, palette.WindowBackground);
        _scheduleDateBox.TextChanged += (_, _) => HideError();
        _scheduleTimeBox.TextChanged += (_, _) => HideError();
        scheduleRow.Controls.Add(_scheduleKindBox, 0, 0);
        scheduleRow.Controls.Add(_scheduleDateBox, 1, 0);
        scheduleRow.Controls.Add(_scheduleTimeBox, 2, 0);
        RoutineDialogUi.AddRow(root, scheduleRow);

        RoutineDialogUi.AddRow(root, RoutineDialogUi.MakeFieldHeader(palette, "Trigger phrases", "Optional when scheduled · separate with commas, semicolons or new lines · up to 10"));
        var phrasesCard = new CardPanel
        {
            Height = 96,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(10, 7, 10, 7),
            CornerRadius = 14,
        };
        phrasesCard.ApplyTheme(palette, palette.WindowBackground);
        _phrasesBox = new TextBox
        {
            Name = "RoutinePhrasesInput",
            AccessibleName = "Trigger phrases",
            Multiline = true,
            AcceptsReturn = true,
            AcceptsTab = false,
            BorderStyle = BorderStyle.None,
            Dock = DockStyle.Fill,
            BackColor = palette.CardBackground,
            ForeColor = palette.TextPrimary,
            Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point),
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            PlaceholderText = "For example: focus mode, deep work",
            Text = existing is null ? string.Empty : string.Join(Environment.NewLine, existing.Phrases),
        };
        _phrasesBox.TextChanged += (_, _) => HideError();
        if (palette.IsDark) _phrasesBox.HandleCreated += (_, _) => RoutineDialogUi.ApplyDarkScrollbarTheme(_phrasesBox.Handle);
        phrasesCard.Controls.Add(_phrasesBox);
        RoutineDialogUi.AddRow(root, phrasesCard);

        var addActionButton = new ModernButton
        {
            Text = "Add action",
            Name = "AddActionButton",
            AccessibleName = "Add action",
            Kind = ButtonKind.Secondary,
            Size = new Size(112, 32),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
        };
        addActionButton.ApplyTheme(palette, palette.WindowBackground);
        addActionButton.Click += (_, _) => AddAction();
        RoutineDialogUi.AddRow(root, RoutineDialogUi.MakeFieldHeader(palette, "Steps", "One existing voice command per line, run in order · up to 15", addActionButton));
        var stepsCard = new CardPanel
        {
            Height = 165,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(10, 7, 10, 7),
            CornerRadius = 14,
        };
        stepsCard.ApplyTheme(palette, palette.WindowBackground);
        _stepsBox = new TextBox
        {
            Name = "RoutineStepsInput",
            AccessibleName = "Steps",
            Multiline = true,
            AcceptsReturn = true,
            AcceptsTab = false,
            BorderStyle = BorderStyle.None,
            Dock = DockStyle.Fill,
            BackColor = palette.CardBackground,
            ForeColor = palette.TextPrimary,
            Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point),
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            PlaceholderText = "For example:\r\nopen notepad\r\nset volume to 30\r\nlock computer",
            Text = existing is null ? string.Empty : string.Join(Environment.NewLine, existing.Steps),
        };
        _stepsBox.TextChanged += (_, _) => HideError();
        if (palette.IsDark) _stepsBox.HandleCreated += (_, _) => RoutineDialogUi.ApplyDarkScrollbarTheme(_stepsBox.Handle);
        stepsCard.Controls.Add(_stepsBox);
        RoutineDialogUi.AddRow(root, stepsCard);

        _errorLabel = RoutineDialogUi.MakeLabel(palette, string.Empty, 9.25F, FontStyle.Regular, palette.Danger, 640);
        _errorLabel.Name = "RoutineEditorError";
        // No static AccessibleName: the UIA Name is the validation message itself, so screen readers and the harness read it.
        _errorLabel.Margin = new Padding(0, 0, 0, 6);
        _errorLabel.Visible = false;
        RoutineDialogUi.AddRow(root, _errorLabel);

        _saveButton = RoutineDialogUi.MakeButton(palette, "Save routine", ButtonKind.Primary, 150, "SaveRoutineButton");
        _saveButton.Margin = new Padding(10, 0, 0, 0);
        _cancelButton = RoutineDialogUi.MakeButton(palette, "Cancel", ButtonKind.Secondary, 104, "CancelRoutineButton");
        _cancelButton.DialogResult = DialogResult.Cancel;
        _saveButton.Click += (_, _) => TrySave();
        _cancelButton.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        AcceptButton = _saveButton;
        CancelButton = _cancelButton;

        var footer = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 0), Padding = new Padding(0), BackColor = palette.WindowBackground };
        footer.Controls.Add(_saveButton);
        footer.Controls.Add(_cancelButton);
        RoutineDialogUi.AddRow(root, footer);

        // Select the existing schedule (Off for a new routine) and wire the enable/disable rules after all fields exist.
        _scheduleKindBox.SelectedIndex = existing?.Schedule?.Kind switch
        {
            RoutineScheduleKind.Once => 1,
            RoutineScheduleKind.Daily => 2,
            _ => 0,
        };
        _scheduleKindBox.SelectedIndexChanged += (_, _) => OnScheduleKindChanged();
        OnScheduleKindChanged();

        Controls.Add(root);
    }

    private RoutineScheduleKind? SelectedScheduleKind => _scheduleKindBox.SelectedIndex switch
    {
        1 => RoutineScheduleKind.Once,
        2 => RoutineScheduleKind.Daily,
        _ => null,
    };

    /// <summary>Off disables both schedule fields; Once enables date and time; Daily enables only the time.</summary>
    private void OnScheduleKindChanged()
    {
        var kind = SelectedScheduleKind;
        _scheduleDateBox.Enabled = kind == RoutineScheduleKind.Once;
        _scheduleTimeBox.Enabled = kind is RoutineScheduleKind.Once or RoutineScheduleKind.Daily;
        HideError();
    }

    /// <summary>Opens the action picker and appends the chosen command phrase to the end of the steps (typed steps stay).</summary>
    private void AddAction()
    {
        HideError();
        var existingCount = _stepsBox.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length;
        if (existingCount >= RoutineLimits.MaxSteps)
        {
            ShowError($"A routine can have at most {RoutineLimits.MaxSteps} steps. Remove one before adding another action.");
            return;
        }
        using var picker = new RoutineActionPickerDialog(this, _palette);
        if (picker.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(picker.SelectedPhrase))
            AppendStep(picker.SelectedPhrase);
    }

    /// <summary>Appends one action phrase as a new step without losing anything already typed or picked.</summary>
    private void AppendStep(string phrase)
    {
        var trimmed = (phrase ?? string.Empty).Trim();
        if (trimmed.Length == 0) return;
        var current = _stepsBox.Text;
        if (current.Trim().Length == 0)
        {
            _stepsBox.Text = trimmed;
        }
        else if (current.EndsWith("\n", StringComparison.Ordinal) || current.EndsWith("\r", StringComparison.Ordinal))
        {
            _stepsBox.Text = current + trimmed;
        }
        else
        {
            _stepsBox.Text = current + Environment.NewLine + trimmed;
        }
        _stepsBox.SelectionStart = _stepsBox.TextLength;
        _stepsBox.SelectionLength = 0;
        _stepsBox.Focus();
        HideError();
    }

    private void TrySave()
    {
        HideError();
        if (!RoutineValidator.TryCreateDraft(
                _nameBox.Text, _phrasesBox.Text, _stepsBox.Text,
                SelectedScheduleKind, _scheduleDateBox.Text, _scheduleTimeBox.Text,
                DateTime.Now, out var draft, out var error, _existingSchedule) || draft is null)
        {
            ShowError(error);
            FocusFieldFor(error);
            return;
        }

        string? saveError;
        try
        {
            saveError = _save(draft);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            saveError = "Could not save routines: " + ex.Message;
        }
        if (!string.IsNullOrWhiteSpace(saveError))
        {
            ShowError(saveError);
            return;
        }

        Result = draft;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void FocusFieldFor(string message)
    {
        if (message.Contains("trigger phrase", StringComparison.OrdinalIgnoreCase)) _phrasesBox.Focus();
        else if (message.Contains("step", StringComparison.OrdinalIgnoreCase)) _stepsBox.Focus();
        else if (message.Contains("date", StringComparison.OrdinalIgnoreCase) || message.Contains("once", StringComparison.OrdinalIgnoreCase) || message.Contains("future", StringComparison.OrdinalIgnoreCase)) _scheduleDateBox.Focus();
        else if (message.Contains("time", StringComparison.OrdinalIgnoreCase)) _scheduleTimeBox.Focus();
        else if (message.Contains("schedule", StringComparison.OrdinalIgnoreCase)) _scheduleKindBox.Focus();
        else _nameBox.Focus();
    }

    private void ShowError(string message)
    {
        _errorLabel.Text = message;
        _errorLabel.Visible = true;
        _errorLabel.ForeColor = _palette.Danger;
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
        _nameBox.Focus();
        if (_nameBox.Text.Length > 0) _nameBox.SelectAll();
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

/// <summary>
/// Accessible text for one routine row: name, trigger phrases (or "no trigger phrases" for a schedule-only routine),
/// step count and, when scheduled, the schedule. Unscheduled rows keep the 0.39 text exactly.
/// </summary>
internal sealed class RoutineListItem
{
    public RoutineListItem(VoiceRoutine routine) { Routine = routine; }

    public VoiceRoutine Routine { get; }

    public override string ToString()
    {
        var phraseList = Routine.Phrases ?? Array.Empty<string>();
        var phrases = phraseList.Count == 0
            ? "no trigger phrases"
            : "triggers: " + string.Join(", ", phraseList.Select(phrase => "\"" + phrase + "\""));
        var count = Routine.Steps.Count;
        var schedule = Routine.Schedule is null ? string.Empty : " — " + RoutineSchedules.Describe(Routine.Schedule);
        return Routine.Name + " — " + phrases + " — " + (count == 1 ? "1 step" : count + " steps") + schedule;
    }
}

/// <summary>
/// Owner-drawn routine list. Each row shows the routine name (bold), its trigger phrases, its step count and, for a
/// scheduled routine, a third accent line with the schedule (Once on … / Daily at …); scheduled rows are taller.
/// Selection uses the palette's SelectedBackground with an accent bar. UIA exposes the rows as ListItems named by
/// <see cref="RoutineListItem.ToString"/>.
/// </summary>
internal sealed class RoutineListBox : ListBox
{
    private readonly ThemePalette _palette;
    private readonly Font _nameFont;
    private readonly Font _metaFont;
    private readonly Font _countFont;
    private readonly Font _scheduleFont;

    public RoutineListBox(ThemePalette palette)
    {
        _palette = palette;
        _nameFont = new Font("Segoe UI", 10.5F, FontStyle.Bold, GraphicsUnit.Point);
        _metaFont = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        _countFont = new Font("Segoe UI", 8.75F, FontStyle.Regular, GraphicsUnit.Point);
        _scheduleFont = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point);
        DrawMode = DrawMode.OwnerDrawVariable;
        BorderStyle = BorderStyle.None;
        IntegralHeight = false;
        ItemHeight = 72;
        Font = new Font("Segoe UI", 9.25F, FontStyle.Regular, GraphicsUnit.Point);
        BackColor = palette.CardBackground;
        ForeColor = palette.TextPrimary;
        SelectionMode = SelectionMode.One;
        TabStop = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint, true);
    }

    private float ScaleFactor => Math.Max(1f, DeviceDpi / 96f);
    private int Scaled(float value) => (int)Math.Round(value * ScaleFactor);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ItemHeight = Scaled(72);
    }

    protected override void OnMeasureItem(MeasureItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        var scheduled = Items[e.Index] is RoutineListItem item && item.Routine.Schedule is not null;
        e.ItemHeight = Scaled(scheduled ? 94 : 72);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        if (Items[e.Index] is not RoutineListItem item) return;

        var palette = _palette;
        var graphics = e.Graphics;
        var bounds = e.Bounds;
        var routine = item.Routine;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var background = new SolidBrush(palette.CardBackground))
            graphics.FillRectangle(background, bounds);

        var selected = (e.State & DrawItemState.Selected) != 0;
        var inset = Scaled(4);
        var row = new RectangleF(bounds.X + inset, bounds.Y + inset, Math.Max(1, bounds.Width - (inset * 2)), Math.Max(1, bounds.Height - (inset * 2)));
        if (selected)
        {
            UiDrawing.FillRounded(graphics, row, palette.SelectedBackground, Scaled(10));
            if (Focused)
                UiDrawing.DrawRounded(graphics, new RectangleF(row.X + 0.5f, row.Y + 0.5f, Math.Max(1f, row.Width - 1f), Math.Max(1f, row.Height - 1f)), palette.Accent, Scaled(10), 1f);
            var bar = new RectangleF(row.X + Scaled(5), row.Y + Scaled(13), Math.Max(2, Scaled(3)), Math.Max(2, row.Height - Scaled(26)));
            UiDrawing.FillRounded(graphics, bar, palette.Accent, bar.Width / 2f);
        }

        var rightPad = Scaled(16);
        var count = routine.Steps.Count;
        var countText = count == 1 ? "1 step" : count + " steps";
        var countSize = TextRenderer.MeasureText(graphics, countText, _countFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        var countRect = new Rectangle(bounds.Right - rightPad - countSize.Width, bounds.Y + Scaled(14), countSize.Width, Scaled(22));
        TextRenderer.DrawText(graphics, countText, _countFont, countRect, palette.TextSecondary,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

        var textLeft = bounds.X + Scaled(selected ? 22 : 18);
        var nameRect = new Rectangle(textLeft, bounds.Y + Scaled(11), Math.Max(10, countRect.Left - Scaled(10) - textLeft), Scaled(24));
        TextRenderer.DrawText(graphics, routine.Name, _nameFont, nameRect, palette.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

        var phraseList = routine.Phrases ?? Array.Empty<string>();
        var phraseText = phraseList.Count == 0
            ? "No trigger phrase - runs on its schedule"
            : "Say: " + string.Join("  ·  ", phraseList.Select(phrase => "\"" + phrase + "\""));
        var metaRect = new Rectangle(textLeft, bounds.Y + Scaled(39), Math.Max(10, bounds.Right - rightPad - textLeft), Scaled(22));
        TextRenderer.DrawText(graphics, phraseText, _metaFont, metaRect, palette.TextSecondary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

        if (routine.Schedule is not null)
        {
            var scheduleText = "Schedule: " + RoutineSchedules.Describe(routine.Schedule);
            var scheduleRect = new Rectangle(textLeft, bounds.Y + Scaled(63), Math.Max(10, bounds.Right - rightPad - textLeft), Scaled(22));
            TextRenderer.DrawText(graphics, scheduleText, _scheduleFont, scheduleRect, palette.Accent,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _nameFont.Dispose();
            _metaFont.Dispose();
            _countFont.Dispose();
            _scheduleFont.Dispose();
        }
        base.Dispose(disposing);
    }
}

/// <summary>Small shared layout helpers so the routine forms follow the same spacing, fonts and button styling.</summary>
internal static class RoutineDialogUi
{
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hWnd, string? subAppName, string? subIdList);

    /// <summary>Asks Windows for the dark Explorer scrollbar on a native child control (best effort; in dark themes only).</summary>
    public static void ApplyDarkScrollbarTheme(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return;
        try
        {
            _ = SetWindowTheme(handle, "DarkMode_Explorer", null);
        }
        catch
        {
            // Older Windows builds may not ship the dark Explorer theme; the default scrollbar still works.
        }
    }

    public static Label MakeLabel(ThemePalette palette, string text, float size, FontStyle style, Color color, int maxWidth = 0) =>
        new()
        {
            Text = text,
            AutoSize = true,
            MaximumSize = maxWidth > 0 ? new Size(maxWidth, 0) : Size.Empty,
            Font = new Font("Segoe UI", size, style, GraphicsUnit.Point),
            ForeColor = color,
            BackColor = palette.WindowBackground,
            UseMnemonic = false,
            Margin = new Padding(0),
        };

    public static ModernButton MakeButton(ThemePalette palette, string text, ButtonKind kind, int width, string name, int rightMargin = 0)
    {
        var button = new ModernButton
        {
            Text = text,
            Kind = kind,
            Size = new Size(width, 40),
            Font = new Font("Segoe UI", 9.25F, FontStyle.Bold, GraphicsUnit.Point),
            Name = name,
            AccessibleName = text,
            Margin = new Padding(0, 0, rightMargin, 0),
        };
        button.ApplyTheme(palette, palette.WindowBackground);
        return button;
    }

    public static void AddRow(TableLayoutPanel root, Control control, SizeType sizeType = SizeType.AutoSize)
    {
        var row = root.RowCount;
        root.RowCount = row + 1;
        root.RowStyles.Add(new RowStyle(sizeType, sizeType == SizeType.Percent ? 100F : 0F));
        root.Controls.Add(control, 0, row);
    }

    /// <summary>Field label + wrapping hint, with an optional trailing control (for example the Steps "Add action" button).</summary>
    public static TableLayoutPanel MakeFieldHeader(ThemePalette palette, string label, string hint, Control? trailing = null)
    {
        var row = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 3,
            RowCount = 1,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 4),
            Padding = new Padding(0),
            BackColor = palette.WindowBackground,
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var title = new Label
        {
            Text = label,
            AutoSize = true,
            Font = new Font("Segoe UI", 9.25F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = palette.TextPrimary,
            BackColor = palette.WindowBackground,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 16, 0),
        };
        var note = new Label
        {
            Text = hint,
            AutoSize = true,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = palette.TextSecondary,
            BackColor = palette.WindowBackground,
            UseMnemonic = false,
            Margin = new Padding(0, 4, 0, 0),
        };
        row.Controls.Add(title, 0, 0);
        row.Controls.Add(note, 1, 0);
        if (trailing is not null)
        {
            trailing.Margin = new Padding(10, 0, 0, 0);
            row.Controls.Add(trailing, 2, 0);
        }
        return row;
    }
}
