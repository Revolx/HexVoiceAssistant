using System.Drawing;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>
/// 0.53 "Snippets &amp; notes" page: the sidebar entry, the free management UI for saved snippets and quick
/// voice notes, and its direct store wiring. Add/edit/delete use the same validator helpers as the voice command
/// service; every mutation re-reads the file under the store lock so a voice-created item is never lost. Controls
/// are ordinary WinForms buttons/text boxes (Tab, Enter, Ctrl+Enter, Escape) and carry accessible names/descriptions.
/// </summary>
internal sealed partial class MainForm
{
    private CardPanel _snippetsLoadErrorCard = null!;
    private Label _snippetsLoadErrorLabel = null!;
    private CardPanel _snippetsCard = null!;
    private CardPanel _notesCard = null!;
    private Label _snippetStatus = null!;
    private Label _snippetFormTitle = null!;
    private ModernTextBox _snippetNameBox = null!;
    private TextBox _snippetContentBox = null!;
    private ModernButton _snippetSaveButton = null!;
    private ModernButton _snippetCancelButton = null!;
    private Label _snippetListTitle = null!;
    private Label _snippetEmpty = null!;
    private TableLayoutPanel _snippetRows = null!;
    private Label _noteStatus = null!;
    private Label _noteFormTitle = null!;
    private TextBox _noteContentBox = null!;
    private ModernButton _noteSaveButton = null!;
    private ModernButton _noteCancelButton = null!;
    private Label _noteListTitle = null!;
    private Label _noteEmpty = null!;
    private TableLayoutPanel _noteRows = null!;
    private SnippetNoteLibrary _snippetLibrary = SnippetNoteLibrary.Empty;
    private string? _editingSnippetId;
    private string? _editingNoteId;
    private bool _snippetsUiBuilt;

    private void BuildSnippetsPage()
    {
        var page = CreatePage("Snippets");

        BuildSnippetsLoadErrorCard(page);
        BuildSnippetsCard(page);
        BuildNotesCard(page);
        BuildSnippetsVoiceHelpCard(page);

        _snippetsUiBuilt = true;
        ReloadSnippetLibraryFromStore(announce: false);
    }

    private void BuildSnippetsLoadErrorCard(ModernScrollPage page)
    {
        _snippetsLoadErrorCard = new CardPanel { Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16), Visible = false, AccessibleName = "Snippets and notes load problem" };
        var layout = NewCardLayout(_snippetsLoadErrorCard);
        var heading = MakeLabel("Snippets & notes couldn't be loaded", 11.5F, FontStyle.Bold);
        heading.Margin = new Padding(0, 0, 0, 2);
        AddAutoRow(layout, heading);
        _snippetsLoadErrorLabel = MakeLabel(string.Empty, 9.25F, FontStyle.Regular, "danger");
        _snippetsLoadErrorLabel.AutoSize = true;
        _snippetsLoadErrorLabel.MaximumSize = new Size(620, 0);
        _snippetsLoadErrorLabel.Margin = new Padding(0, 0, 0, 8);
        AddAutoRow(layout, _snippetsLoadErrorLabel);

        var retry = new ModernButton { Text = "Try again", Kind = ButtonKind.Primary, Size = new Size(112, 36), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(0, 0, 8, 4), AccessibleName = "Try again loading snippets and notes" };
        retry.Click += (_, _) => ReloadSnippetLibraryFromStore(announce: true);
        var reset = new ModernButton { Text = "Reset saved snippets & notes", Kind = ButtonKind.DangerSubtle, Size = new Size(236, 36), Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point), Margin = new Padding(0, 0, 8, 4), AccessibleName = "Reset saved snippets and notes" };
        reset.Click += (_, _) => ResetSnippetLibraryWithConfirmation();
        AddAutoRow(layout, MakeButtonRow(retry, reset));
        AddAutoRow(layout, MakeSnippetParagraph("Saved snippets and notes stay on this PC. Reset deletes all of them and starts a fresh file; nothing changes unless you confirm.", 8.5F));
        page.Controls.Add(_snippetsLoadErrorCard);
    }

    private void BuildSnippetsCard(ModernScrollPage page)
    {
        _snippetsCard = new CardPanel { Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16), AccessibleName = "Snippets" };
        var layout = NewCardLayout(_snippetsCard);

        var heading = MakeLabel("Snippets", 11.5F, FontStyle.Bold);
        heading.Margin = new Padding(0, 0, 0, 2);
        AddAutoRow(layout, heading);
        AddAutoRow(layout, MakeSnippetParagraph(
            "Save text you use often, then insert it into the focused app or copy it. Say \"save this as my email\" while text is on the clipboard, " +
            "or \"save my email as you@example.com\". Snippets are free and stay on this PC."));

        _snippetStatus = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _snippetStatus.AutoSize = true;
        _snippetStatus.MaximumSize = new Size(620, 0);
        _snippetStatus.Margin = new Padding(0, 0, 0, 4);
        AddAutoRow(layout, _snippetStatus);

        _snippetFormTitle = MakeLabel("Add a snippet", 9.75F, FontStyle.Bold);
        _snippetFormTitle.Margin = new Padding(0, 6, 0, 2);
        AddAutoRow(layout, _snippetFormTitle);
        AddAutoRow(layout, MakeSnippetFieldLabel("Name"));
        _snippetNameBox = new ModernTextBox
        {
            Name = "SnippetNameInput",
            AccessibleName = "Snippet name",
            AccessibleDescription = "The short name you say, for example my email. Up to 60 characters.",
            PlaceholderText = "For example: my email",
            MaxLength = SnippetNoteLimits.MaxSnippetNameLength,
            Height = 42,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 6),
            Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point),
        };
        _snippetNameBox.ApplyTheme(_palette, _palette.CardBackground);
        _snippetNameBox.KeyDown += OnSnippetNameKeyDown;
        AddAutoRow(layout, _snippetNameBox);

        AddAutoRow(layout, MakeSnippetFieldLabel("Text to insert or copy"));
        AddAutoRow(layout, BuildSnippetMultilineField(
            "SnippetContentInput", "Snippet text",
            "The text to insert or copy. For example: you@example.com",
            SnippetNoteLimits.MaxSnippetContentLength, 88,
            "The text inserted, pasted or copied by voice. Up to 4000 characters. Press Ctrl+Enter to save.",
            out _snippetContentBox));
        _snippetContentBox.KeyDown += OnSnippetContentKeyDown;

        _snippetSaveButton = new ModernButton
        {
            Text = "Add snippet",
            Kind = ButtonKind.Primary,
            Size = new Size(126, 36),
            Margin = new Padding(0, 0, 8, 4),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleDescription = "Save the snippet in the form. Ctrl+Enter also saves.",
        };
        _snippetSaveButton.Click += (_, _) => SaveSnippetFromForm();
        _snippetCancelButton = new ModernButton
        {
            Text = "Cancel",
            Kind = ButtonKind.Secondary,
            Size = new Size(96, 36),
            Margin = new Padding(0, 0, 8, 4),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleName = "Cancel snippet edit",
            Visible = false,
        };
        _snippetCancelButton.Click += (_, _) => CancelSnippetEdit();
        AddAutoRow(layout, MakeButtonRow(_snippetSaveButton, _snippetCancelButton));

        AddAutoRow(layout, MakeSnippetParagraph(
            "By voice: \"save my email as you@example.com\" · \"save this as my email\" (uses clipboard text) · " +
            "\"insert my email\" / \"paste my address\" / \"insert my signature\" · \"copy my email\" · \"delete my email\". " +
            "Enter in the name box, Ctrl+Enter in the text box, or the buttons above also save."));

        _snippetListTitle = MakeLabel("Saved snippets", 10F, FontStyle.Bold);
        _snippetListTitle.Margin = new Padding(0, 8, 0, 2);
        AddAutoRow(layout, _snippetListTitle);
        _snippetEmpty = MakeSnippetParagraph("No snippets yet. Add one above, or copy some text and say \"save this as my email\".", 8.75F);
        _snippetEmpty.Margin = new Padding(0, 2, 0, 4);
        AddAutoRow(layout, _snippetEmpty);
        _snippetRows = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 0,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 0),
            Padding = new Padding(0),
            BackColor = _palette.CardBackground,
            AccessibleName = "Saved snippets",
        };
        _snippetRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddAutoRow(layout, _snippetRows);
        page.Controls.Add(_snippetsCard);
    }

    private void BuildNotesCard(ModernScrollPage page)
    {
        _notesCard = new CardPanel { Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16), AccessibleName = "Voice notes" };
        var layout = NewCardLayout(_notesCard);

        var heading = MakeLabel("Voice notes", 11.5F, FontStyle.Bold);
        heading.Margin = new Padding(0, 0, 0, 2);
        AddAutoRow(layout, heading);
        AddAutoRow(layout, MakeSnippetParagraph(
            "Quick notes you can dictate. Say \"note that the parcel is at the door\", then \"what are my notes?\" or \"read my notes\" " +
            "to hear them. Notes are free and stay on this PC."));

        _noteStatus = MakeLabel(string.Empty, 8.75F, FontStyle.Regular, "muted");
        _noteStatus.AutoSize = true;
        _noteStatus.MaximumSize = new Size(620, 0);
        _noteStatus.Margin = new Padding(0, 0, 0, 4);
        AddAutoRow(layout, _noteStatus);

        _noteFormTitle = MakeLabel("Add a note", 9.75F, FontStyle.Bold);
        _noteFormTitle.Margin = new Padding(0, 6, 0, 2);
        AddAutoRow(layout, _noteFormTitle);
        AddAutoRow(layout, MakeSnippetFieldLabel("Note text"));
        AddAutoRow(layout, BuildSnippetMultilineField(
            "NoteContentInput", "Note text",
            "For example: the parcel is at the door",
            SnippetNoteLimits.MaxNoteLength, 88,
            "The note text. Up to 2000 characters. Press Ctrl+Enter to save.",
            out _noteContentBox));
        _noteContentBox.KeyDown += OnNoteContentKeyDown;

        _noteSaveButton = new ModernButton
        {
            Text = "Add note",
            Kind = ButtonKind.Primary,
            Size = new Size(116, 36),
            Margin = new Padding(0, 0, 8, 4),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleDescription = "Save the note in the form. Ctrl+Enter also saves.",
        };
        _noteSaveButton.Click += (_, _) => SaveNoteFromForm();
        _noteCancelButton = new ModernButton
        {
            Text = "Cancel",
            Kind = ButtonKind.Secondary,
            Size = new Size(96, 36),
            Margin = new Padding(0, 0, 8, 4),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleName = "Cancel note edit",
            Visible = false,
        };
        _noteCancelButton.Click += (_, _) => CancelNoteEdit();
        AddAutoRow(layout, MakeButtonRow(_noteSaveButton, _noteCancelButton));

        AddAutoRow(layout, MakeSnippetParagraph(
            "By voice: \"note that the parcel is at the door\" · \"remember that ...\" · \"add a note ...\" · " +
            "\"what are my notes?\" / \"read my notes\" · \"delete note 2\" · \"delete the note about the parcel\". " +
            "Ctrl+Enter or the buttons above also save."));

        _noteListTitle = MakeLabel("Saved notes", 10F, FontStyle.Bold);
        _noteListTitle.Margin = new Padding(0, 8, 0, 2);
        AddAutoRow(layout, _noteListTitle);
        _noteEmpty = MakeSnippetParagraph("No notes yet. Add one above, or say \"note that the parcel is at the door\".", 8.75F);
        _noteEmpty.Margin = new Padding(0, 2, 0, 4);
        AddAutoRow(layout, _noteEmpty);
        _noteRows = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 0,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 0),
            Padding = new Padding(0),
            BackColor = _palette.CardBackground,
            AccessibleName = "Saved notes",
        };
        _noteRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddAutoRow(layout, _noteRows);
        page.Controls.Add(_notesCard);
    }

    private void BuildSnippetsVoiceHelpCard(ModernScrollPage page)
    {
        var card = new CardPanel { Padding = new Padding(24), Margin = new Padding(0, 0, 0, 16), AccessibleName = "Snippet and note voice commands" };
        var layout = NewCardLayout(card);
        var heading = MakeLabel("By voice & privacy", 11.5F, FontStyle.Bold);
        heading.Margin = new Padding(0, 0, 0, 2);
        AddAutoRow(layout, heading);
        AddAutoRow(layout, MakeSnippetParagraph(
            "Snippets: \"save this as my email\" (uses clipboard text) · \"save my email as you@example.com\" · \"save snippet signature: Best regards\" · " +
            "\"insert my email\" / \"paste my address\" / \"insert my signature\" · \"copy my email\" · \"delete snippet my email\"."));
        AddAutoRow(layout, MakeSnippetParagraph(
            "Notes: \"note that the parcel is at the door\" · \"remember that ...\" · \"add a note ...\" · \"what are my notes?\" / \"read my notes\" · " +
            "\"delete note 2\" · \"delete the last note\" · \"delete the note about the parcel\"."));
        AddAutoRow(layout, MakeSnippetParagraph(
            "Privacy: snippets and notes are saved only on this PC. The activity log records snippet names, counts and outcomes only — " +
            "never snippet text, note content or note search words. Recent-command history hides snippet text and note content; " +
            "reading notes shows them in the notification only. Inserting uses the clipboard and Ctrl+V in the focused app; if Windows " +
            "refuses the paste, the text stays on the clipboard so you can press Ctrl+V yourself."));
        page.Controls.Add(card);
    }

    private static Label MakeSnippetParagraph(string text, float size = 8.75F)
    {
        var label = MakeLabel(text, size, FontStyle.Regular, "muted");
        label.AutoSize = true;
        label.MaximumSize = new Size(620, 0);
        label.Margin = new Padding(0, 0, 0, 8);
        label.UseMnemonic = false;
        return label;
    }

    private static Label MakeSnippetFieldLabel(string text)
    {
        var label = MakeLabel(text, 9F, FontStyle.Bold);
        label.Margin = new Padding(0, 2, 0, 2);
        return label;
    }

    /// <summary>Themed multiline text field (CardPanel shell + borderless native TextBox for real editing/keyboard access).</summary>
    private CardPanel BuildSnippetMultilineField(string name, string accessibleName, string placeholder, int maxLength, int height, string help, out TextBox box)
    {
        var shell = new CardPanel
        {
            Height = height,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 6),
            Padding = new Padding(10, 7, 10, 7),
            CornerRadius = 14,
        };
        shell.ApplyTheme(_palette, _palette.CardBackground);
        var field = new TextBox
        {
            Name = name,
            AccessibleName = accessibleName,
            AccessibleDescription = help,
            Multiline = true,
            AcceptsReturn = true,
            AcceptsTab = false,
            BorderStyle = BorderStyle.None,
            Dock = DockStyle.Fill,
            BackColor = _palette.CardBackground,
            ForeColor = _palette.TextPrimary,
            Font = new Font("Segoe UI", 9.75F, FontStyle.Regular, GraphicsUnit.Point),
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true,
            MaxLength = maxLength,
            PlaceholderText = placeholder,
        };
        if (_palette.IsDark) field.HandleCreated += (_, _) => RoutineDialogUi.ApplyDarkScrollbarTheme(field.Handle);
        shell.Controls.Add(field);
        box = field;
        return shell;
    }

    /// <summary>
    /// Returning to the window while this page is showing refreshes the lists: a hands-free/PTT snippet or note
    /// command run against another app is visible as soon as the user comes back. Unsaved form text is kept.
    /// </summary>
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (!_snippetsUiBuilt || !_interfaceReady || IsDisposed) return;
        if (string.Equals(_currentPageName, "Snippets", StringComparison.Ordinal)) ReloadSnippetLibraryFromStore(announce: false);
    }

    // ----- Page open / load / error state ----------------------------------------------------------------------

    /// <summary>Page-open refresh: picks up snippets/notes added or deleted by voice since the last visit.</summary>
    private void RefreshSnippetsForPageOpen()
    {
        if (!_snippetsUiBuilt) return;
        ReloadSnippetLibraryFromStore(announce: false);
    }

    private void ReloadSnippetLibraryFromStore(bool announce)
    {
        if (!_snippetsUiBuilt || IsDisposed) return;
        SnippetNoteLibrary library;
        try
        {
            lock (SnippetNoteStore.SyncRoot) library = SnippetNoteStore.Load();
        }
        catch (InvalidDataException ex)
        {
            AppLog.Warn("SNIPPETS_NOTES_LOAD_FAILED reason=invalid-data");
            ShowSnippetLoadError(ex.Message);
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("SNIPPETS_NOTES_LOAD_FAILED reason=" + (ex is UnauthorizedAccessException ? "access" : "io"));
            ShowSnippetLoadError("Snippets & notes couldn't be loaded right now. Choose Try again in a moment.");
            return;
        }

        _snippetLibrary = library;
        ClearSnippetLoadError();
        // An item being edited may have been removed by voice while this page was hidden: drop that edit.
        if (_editingSnippetId is not null && FindSnippetById(_editingSnippetId) is null) ResetSnippetFormCore();
        if (_editingNoteId is not null && FindNoteIndexById(_editingNoteId) < 0) ResetNoteFormCore();
        UpdateSnippetFormMode();
        UpdateNoteFormMode();
        RebuildSnippetRows();
        RebuildNoteRows();
        if (announce) SetSnippetStatus("Snippets & notes refreshed from the saved library.", "muted", reveal: false);
        RelayoutCurrentPage();
    }

    private void ShowSnippetLoadError(string message)
    {
        _snippetLibrary = SnippetNoteLibrary.Empty;
        ResetSnippetFormCore();
        ResetNoteFormCore();
        UpdateSnippetFormMode();
        UpdateNoteFormMode();
        RebuildSnippetRows();
        RebuildNoteRows();
        _snippetStatus.Text = string.Empty;
        _snippetStatus.Tag = "muted";
        _snippetStatus.ForeColor = _palette.TextSecondary;
        _noteStatus.Text = string.Empty;
        _noteStatus.Tag = "muted";
        _noteStatus.ForeColor = _palette.TextSecondary;
        _snippetsLoadErrorLabel.Text = message;
        _snippetsLoadErrorCard.Visible = true;
        _snippetsCard.Enabled = false;
        _notesCard.Enabled = false;
        RelayoutCurrentPage();
    }

    private void ClearSnippetLoadError()
    {
        _snippetsLoadErrorCard.Visible = false;
        _snippetsLoadErrorLabel.Text = string.Empty;
        _snippetsCard.Enabled = true;
        _notesCard.Enabled = true;
    }

    private void ResetSnippetLibraryWithConfirmation()
    {
        if (IsDisposed) return;
        using var confirm = new ConfirmActionDialog(_palette, "Reset snippets & notes?",
            "Delete every saved snippet and note on this PC? This cannot be undone.", "Reset library");
        if (confirm.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            lock (SnippetNoteStore.SyncRoot) SnippetNoteStore.Save(SnippetNoteLibrary.Empty);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
        {
            AppLog.Warn("SNIPPETS_NOTES_RESET_FAILED reason=" + SnippetFailureKind(ex));
            ShowSnippetLoadError("Snippets & notes couldn't be reset right now. Try again in a moment.");
            return;
        }
        AppLog.Info("SNIPPETS_NOTES_RESET");
        _editingSnippetId = null;
        _editingNoteId = null;
        ResetSnippetFormCore();
        ResetNoteFormCore();
        ReloadSnippetLibraryFromStore(announce: false);
        SetSnippetStatus("Snippets & notes reset. You can add new ones above.", "success", reveal: false);
    }

    // ----- Snippets: form / list -------------------------------------------------------------------------------

    private void UpdateSnippetFormMode()
    {
        if (_snippetFormTitle is null || _snippetSaveButton is null || _snippetCancelButton is null) return;
        var editing = _editingSnippetId is not null;
        _snippetFormTitle.Text = editing ? "Edit snippet" : "Add a snippet";
        _snippetSaveButton.Text = editing ? "Save changes" : "Add snippet";
        _snippetSaveButton.AccessibleName = editing ? "Save snippet changes" : "Add snippet";
        _snippetCancelButton.Visible = editing;
    }

    private void UpdateNoteFormMode()
    {
        if (_noteFormTitle is null || _noteSaveButton is null || _noteCancelButton is null) return;
        var editing = _editingNoteId is not null;
        _noteFormTitle.Text = editing ? "Edit note" : "Add a note";
        _noteSaveButton.Text = editing ? "Save changes" : "Add note";
        _noteSaveButton.AccessibleName = editing ? "Save note changes" : "Add note";
        _noteCancelButton.Visible = editing;
    }

    private void ResetSnippetFormCore()
    {
        _editingSnippetId = null;
        if (_snippetNameBox is not null) _snippetNameBox.Text = string.Empty;
        if (_snippetContentBox is not null) _snippetContentBox.Text = string.Empty;
    }

    private void ResetNoteFormCore()
    {
        _editingNoteId = null;
        if (_noteContentBox is not null) _noteContentBox.Text = string.Empty;
    }

    private void ResetSnippetForm()
    {
        ResetSnippetFormCore();
        UpdateSnippetFormMode();
    }

    private void CancelSnippetEdit()
    {
        ResetSnippetForm();
        SetSnippetStatus("Edit cancelled.", "muted");
        _snippetNameBox.Focus();
    }

    private void CancelNoteEdit()
    {
        ResetNoteFormCore();
        UpdateNoteFormMode();
        SetNoteStatus("Edit cancelled.", "muted");
        _noteContentBox.Focus();
    }

    private void OnSnippetNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            SaveSnippetFromForm();
        }
        else if (e.KeyCode == Keys.Escape && _editingSnippetId is not null)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            CancelSnippetEdit();
        }
    }

    private void OnSnippetContentKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            SaveSnippetFromForm();
        }
        else if (e.KeyCode == Keys.Escape && _editingSnippetId is not null)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            CancelSnippetEdit();
        }
    }

    private void OnNoteContentKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            SaveNoteFromForm();
        }
        else if (e.KeyCode == Keys.Escape && _editingNoteId is not null)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            CancelNoteEdit();
        }
    }

    private void SaveSnippetFromForm()
    {
        if (!_snippetsUiBuilt || !_snippetsCard.Enabled || IsDisposed) return;
        var editingId = _editingSnippetId;
        var name = _snippetNameBox.Text;
        var content = _snippetContentBox.Text;
        SnippetEntry? saved = null;
        SnippetNoteLibrary? updated = null;
        try
        {
            lock (SnippetNoteStore.SyncRoot)
            {
                var library = SnippetNoteStore.Load();
                bool ok;
                string error;
                if (editingId is null)
                    ok = SnippetNoteValidator.TryAddSnippet(library, name, content, out saved, out updated, out error);
                else
                    ok = SnippetNoteValidator.TryUpdateSnippet(library, editingId, name, content, out saved, out updated, out error);
                if (!ok || saved is null || updated is null)
                {
                    SetSnippetStatus(string.IsNullOrWhiteSpace(error) ? "That snippet couldn't be saved." : error, "danger");
                    return;
                }
                SnippetNoteStore.Save(updated);
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppLog.Warn("SNIPPETS_UI_SAVE_FAILED operation=snippet reason=" + SnippetFailureKind(ex));
            SetSnippetStatus("I couldn't save your snippets right now. Try again in a moment.", "danger");
            return;
        }
        _snippetLibrary = updated;
        _editingSnippetId = null;
        ResetSnippetFormCore();
        UpdateSnippetFormMode();
        RebuildSnippetRows();
        SetSnippetStatus(editingId is null ? "Saved snippet \"" + saved.Name + "\"." : "Saved changes to \"" + saved.Name + "\".", "success");
        AppLog.Info((editingId is null ? "SNIPPET_ADDED" : "SNIPPET_UPDATED") + " name=" + saved.Name + " ui=true");
        _snippetNameBox.Focus();
    }

    private void SaveNoteFromForm()
    {
        if (!_snippetsUiBuilt || !_notesCard.Enabled || IsDisposed) return;
        var editingId = _editingNoteId;
        var content = _noteContentBox.Text;
        NoteEntry? saved = null;
        SnippetNoteLibrary? updated = null;
        try
        {
            lock (SnippetNoteStore.SyncRoot)
            {
                var library = SnippetNoteStore.Load();
                bool ok;
                string error;
                if (editingId is null)
                    ok = SnippetNoteValidator.TryAddNote(library, content, out saved, out updated, out error);
                else
                    ok = SnippetNoteValidator.TryUpdateNote(library, editingId, content, out saved, out updated, out error);
                if (!ok || saved is null || updated is null)
                {
                    SetNoteStatus(string.IsNullOrWhiteSpace(error) ? "That note couldn't be saved." : error, "danger");
                    return;
                }
                SnippetNoteStore.Save(updated);
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppLog.Warn("SNIPPETS_UI_SAVE_FAILED operation=note reason=" + SnippetFailureKind(ex));
            SetNoteStatus("I couldn't save your notes right now. Try again in a moment.", "danger");
            return;
        }
        _snippetLibrary = updated;
        _editingNoteId = null;
        ResetNoteFormCore();
        UpdateNoteFormMode();
        RebuildNoteRows();
        SetNoteStatus(editingId is null ? "Saved note " + updated.Notes.Count + "." : "Saved your note changes.", "success");
        AppLog.Info((editingId is null ? "NOTE_ADDED" : "NOTE_UPDATED") + " count=" + updated.Notes.Count + " ui=true");
        _noteContentBox.Focus();
    }

    private void BeginEditSnippet(string id)
    {
        var snippet = FindSnippetById(id);
        if (snippet is null)
        {
            ReloadSnippetLibraryFromStore(announce: false);
            SetSnippetStatus("That snippet is no longer saved. The list is refreshed.", "warning");
            return;
        }
        _editingSnippetId = id;
        _snippetNameBox.Text = snippet.Name;
        _snippetContentBox.Text = snippet.Content;
        UpdateSnippetFormMode();
        SetSnippetStatus("Editing \"" + snippet.Name + "\". Change the fields and choose Save changes.", "accent");
        _snippetNameBox.Focus();
        _snippetNameBox.SelectAll();
    }

    private void BeginEditNote(string id)
    {
        var index = FindNoteIndexById(id);
        if (index < 0)
        {
            ReloadSnippetLibraryFromStore(announce: false);
            SetNoteStatus("That note is no longer saved. The list is refreshed.", "warning");
            return;
        }
        _editingNoteId = id;
        _noteContentBox.Text = _snippetLibrary.Notes[index].Content;
        UpdateNoteFormMode();
        SetNoteStatus("Editing note " + (index + 1) + ". Change the text and choose Save changes.", "accent");
        _noteContentBox.Focus();
        _noteContentBox.SelectionStart = _noteContentBox.TextLength;
        _noteContentBox.ScrollToCaret();
    }

    private void ConfirmDeleteSnippet(string id)
    {
        if (IsDisposed) return;
        var snippet = FindSnippetById(id);
        if (snippet is null)
        {
            ReloadSnippetLibraryFromStore(announce: false);
            SetSnippetStatus("That snippet is no longer saved. The list is refreshed.", "warning");
            return;
        }
        using var confirm = new ConfirmActionDialog(_palette, "Delete snippet?",
            "Delete \"" + snippet.Name + "\"? You can add it again later.", "Delete snippet");
        if (confirm.ShowDialog(this) != DialogResult.OK) return;
        SnippetNoteLibrary? updated = null;
        try
        {
            lock (SnippetNoteStore.SyncRoot)
            {
                var library = SnippetNoteStore.Load();
                if (!SnippetNoteValidator.TryDeleteSnippet(library, id, out _, out updated, out var error) || updated is null)
                {
                    AppLog.Warn("SNIPPETS_UI_DELETE_REJECTED");
                    ReloadSnippetLibraryFromStore(announce: false);
                    SetSnippetStatus(string.IsNullOrWhiteSpace(error) ? "That snippet is no longer saved. The list is refreshed." : error, "warning");
                    return;
                }
                SnippetNoteStore.Save(updated);
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppLog.Warn("SNIPPETS_UI_DELETE_FAILED reason=" + SnippetFailureKind(ex));
            SetSnippetStatus("I couldn't save your snippets right now. Try again in a moment.", "danger");
            return;
        }
        _snippetLibrary = updated;
        if (_editingSnippetId == id)
        {
            ResetSnippetFormCore();
            UpdateSnippetFormMode();
        }
        RebuildSnippetRows();
        SetSnippetStatus("Deleted snippet \"" + snippet.Name + "\".", "success");
        AppLog.Info("SNIPPET_DELETED name=" + snippet.Name + " ui=true");
        _snippetNameBox.Focus();
    }

    private void ConfirmDeleteNote(string id)
    {
        if (IsDisposed) return;
        var index = FindNoteIndexById(id);
        if (index < 0)
        {
            ReloadSnippetLibraryFromStore(announce: false);
            SetNoteStatus("That note is no longer saved. The list is refreshed.", "warning");
            return;
        }
        var number = index + 1;
        using var confirm = new ConfirmActionDialog(_palette, "Delete note?",
            "Delete note " + number + "? This cannot be undone.", "Delete note");
        if (confirm.ShowDialog(this) != DialogResult.OK) return;
        SnippetNoteLibrary? updated = null;
        try
        {
            lock (SnippetNoteStore.SyncRoot)
            {
                var library = SnippetNoteStore.Load();
                if (!SnippetNoteValidator.TryDeleteNote(library, id, out _, out updated, out var error) || updated is null)
                {
                    AppLog.Warn("NOTE_UI_DELETE_REJECTED");
                    ReloadSnippetLibraryFromStore(announce: false);
                    SetNoteStatus(string.IsNullOrWhiteSpace(error) ? "That note is no longer saved. The list is refreshed." : error, "warning");
                    return;
                }
                SnippetNoteStore.Save(updated);
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppLog.Warn("SNIPPETS_UI_DELETE_FAILED operation=note reason=" + SnippetFailureKind(ex));
            SetNoteStatus("I couldn't save your notes right now. Try again in a moment.", "danger");
            return;
        }
        _snippetLibrary = updated;
        if (_editingNoteId == id)
        {
            ResetNoteFormCore();
            UpdateNoteFormMode();
        }
        RebuildNoteRows();
        SetNoteStatus("Deleted note " + number + ".", "success");
        AppLog.Info("NOTE_DELETED ui=true index=" + number + " remaining=" + updated.Notes.Count);
        _noteContentBox.Focus();
    }

    private SnippetEntry? FindSnippetById(string id) =>
        _snippetLibrary.Snippets.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal));

    private int FindNoteIndexById(string id)
    {
        for (var i = 0; i < _snippetLibrary.Notes.Count; i++)
        {
            if (string.Equals(_snippetLibrary.Notes[i].Id, id, StringComparison.Ordinal)) return i;
        }
        return -1;
    }

    private void RebuildSnippetRows()
    {
        if (_snippetRows is null || _snippetEmpty is null || _snippetListTitle is null) return;
        _snippetRows.SuspendLayout();
        try
        {
            ClearSnippetTable(_snippetRows);
            var snippets = _snippetLibrary.Snippets;
            _snippetEmpty.Visible = snippets.Count == 0;
            _snippetListTitle.Text = snippets.Count == 0 ? "Saved snippets" : "Saved snippets (" + snippets.Count + ")";
            for (var i = 0; i < snippets.Count; i++)
            {
                if (i > 0) AddSnippetDivider(_snippetRows);
                AddSnippetRow(snippets[i]);
            }
        }
        finally
        {
            _snippetRows.ResumeLayout(true);
        }
    }

    private void RebuildNoteRows()
    {
        if (_noteRows is null || _noteEmpty is null || _noteListTitle is null) return;
        _noteRows.SuspendLayout();
        try
        {
            ClearSnippetTable(_noteRows);
            var notes = _snippetLibrary.Notes;
            _noteEmpty.Visible = notes.Count == 0;
            _noteListTitle.Text = notes.Count == 0 ? "Saved notes" : "Saved notes (" + notes.Count + ")";
            for (var i = 0; i < notes.Count; i++)
            {
                if (i > 0) AddSnippetDivider(_noteRows);
                AddNoteRow(notes[i], i);
            }
        }
        finally
        {
            _noteRows.ResumeLayout(true);
        }
    }

    private void AddSnippetRow(SnippetEntry snippet)
    {
        var row = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 2,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 3, 0, 3),
            Padding = new Padding(0),
            BackColor = _palette.CardBackground,
            AccessibleName = "Snippet: " + snippet.Name,
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        row.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var nameLabel = MakeLabel(snippet.Name, 9.5F, FontStyle.Bold);
        nameLabel.AutoSize = false;
        nameLabel.Dock = DockStyle.Fill;
        nameLabel.AutoEllipsis = true;
        nameLabel.Height = 22;
        nameLabel.Margin = new Padding(0, 0, 12, 0);
        var preview = MakeLabel(SnippetPreview(snippet.Content), 8.75F, FontStyle.Regular, "muted");
        preview.AutoSize = false;
        preview.Dock = DockStyle.Fill;
        preview.AutoEllipsis = true;
        preview.Height = 20;
        preview.Margin = new Padding(0, 0, 12, 0);

        var edit = new ModernButton
        {
            Text = "Edit",
            Kind = ButtonKind.Secondary,
            Size = new Size(72, 32),
            Margin = new Padding(0, 0, 6, 0),
            Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleName = "Edit snippet " + snippet.Name,
            AccessibleDescription = "Loads this snippet into the form above for editing.",
        };
        edit.Click += (_, _) => BeginEditSnippet(snippet.Id);
        var delete = new ModernButton
        {
            Text = "Delete",
            Kind = ButtonKind.DangerSubtle,
            Size = new Size(78, 32),
            Margin = new Padding(0),
            Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleName = "Delete snippet " + snippet.Name,
            AccessibleDescription = "Asks for confirmation, then deletes this snippet.",
        };
        delete.Click += (_, _) => ConfirmDeleteSnippet(snippet.Id);
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = _palette.CardBackground,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
        };
        buttons.Controls.Add(edit);
        buttons.Controls.Add(delete);

        row.Controls.Add(nameLabel, 0, 0);
        row.Controls.Add(preview, 0, 1);
        row.Controls.Add(buttons, 1, 0);
        row.SetRowSpan(buttons, 2);
        AppendSnippetTableRow(_snippetRows, row);
        ApplyThemeToControl(row, _palette);
    }

    private void AddNoteRow(NoteEntry note, int index)
    {
        var number = index + 1;
        var previewText = SnippetPreview(note.Content);
        var row = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 3, 0, 3),
            Padding = new Padding(0),
            BackColor = _palette.CardBackground,
            AccessibleName = "Note " + number + ": " + previewText,
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var text = MakeLabel(number + ". " + previewText, 9F, FontStyle.Regular);
        text.AutoSize = false;
        text.Dock = DockStyle.Fill;
        text.AutoEllipsis = true;
        text.Height = 32;
        text.TextAlign = ContentAlignment.MiddleLeft;
        text.Margin = new Padding(0, 0, 12, 0);

        var edit = new ModernButton
        {
            Text = "Edit",
            Kind = ButtonKind.Secondary,
            Size = new Size(72, 32),
            Margin = new Padding(0, 0, 6, 0),
            Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleName = "Edit note " + number,
            AccessibleDescription = "Loads this note into the form above for editing.",
        };
        edit.Click += (_, _) => BeginEditNote(note.Id);
        var delete = new ModernButton
        {
            Text = "Delete",
            Kind = ButtonKind.DangerSubtle,
            Size = new Size(78, 32),
            Margin = new Padding(0),
            Font = new Font("Segoe UI", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
            AccessibleName = "Delete note " + number,
            AccessibleDescription = "Asks for confirmation, then deletes this note.",
        };
        delete.Click += (_, _) => ConfirmDeleteNote(note.Id);
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            Padding = new Padding(0),
            BackColor = _palette.CardBackground,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
        };
        buttons.Controls.Add(edit);
        buttons.Controls.Add(delete);

        row.Controls.Add(text, 0, 0);
        row.Controls.Add(buttons, 1, 0);
        AppendSnippetTableRow(_noteRows, row);
        ApplyThemeToControl(row, _palette);
    }

    private static void ClearSnippetTable(TableLayoutPanel table)
    {
        var old = table.Controls.Cast<Control>().ToList();
        table.Controls.Clear();
        table.RowCount = 0;
        table.RowStyles.Clear();
        foreach (var control in old) control.Dispose();
    }

    private static void AppendSnippetTableRow(TableLayoutPanel table, Control row)
    {
        var index = table.RowCount;
        table.RowCount = index + 1;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(row, 0, index);
    }

    private void AddSnippetDivider(TableLayoutPanel table)
    {
        var divider = new Panel { Height = 1, Dock = DockStyle.Fill, BackColor = _palette.Divider, Margin = new Padding(0, 3, 0, 3), Tag = "divider" };
        AppendSnippetTableRow(table, divider);
    }

    /// <summary>Single-line, length-capped preview for a list row (full text stays in the Edit form).</summary>
    private static string SnippetPreview(string? content)
    {
        if (string.IsNullOrEmpty(content)) return string.Empty;
        var single = string.Join(" ", content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return single.Length <= 140 ? single : single[..137] + "...";
    }

    // ----- Status / theme helpers -----------------------------------------------------------------------------

    private void SetSnippetStatus(string text, string tag, bool reveal = true)
    {
        if (_snippetStatus is null) return;
        _snippetStatus.Text = text;
        _snippetStatus.Tag = tag;
        _snippetStatus.ForeColor = SnippetStatusColor(tag);
        if (reveal) ScrollSnippetsPageToTop();
        RelayoutCurrentPage();
    }

    private void SetNoteStatus(string text, string tag, bool reveal = true)
    {
        if (_noteStatus is null) return;
        _noteStatus.Text = text;
        _noteStatus.Tag = tag;
        _noteStatus.ForeColor = SnippetStatusColor(tag);
        if (reveal) ScrollSnippetsPageToTop();
        RelayoutCurrentPage();
    }

    private Color SnippetStatusColor(string tag) => tag switch
    {
        "danger" => _palette.Danger,
        "success" => _palette.Success,
        "accent" => _palette.Accent,
        "warning" => _palette.Warning,
        _ => _palette.TextSecondary,
    };

    private void ScrollSnippetsPageToTop()
    {
        if (IsDisposed) return;
        if (!_pages.TryGetValue("Snippets", out var page) || page.IsDisposed || !page.Visible) return;
        page.AnimateScrollTo(0);
    }

    private static string SnippetFailureKind(Exception ex) => ex switch
    {
        InvalidDataException => "invalid-data",
        UnauthorizedAccessException => "access",
        ArgumentException => "invalid",
        _ => "io",
    };
}
