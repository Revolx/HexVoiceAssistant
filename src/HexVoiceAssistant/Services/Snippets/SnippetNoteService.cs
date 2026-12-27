using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace HexVoiceAssistant;

/// <summary>Minimal clipboard seam for snippets so voice command tests never touch the real Windows clipboard.</summary>
public interface ISnippetClipboard
{
    /// <summary>Reads clipboard text. Returns false when the clipboard could not be read; <paramref name="text"/> is empty when it has no text.</summary>
    bool TryReadText(out string text);

    /// <summary>Replaces the clipboard text. Returns false when Windows refuses the write or the text is empty.</summary>
    bool TryWriteText(string text);
}

/// <summary>Minimal Ctrl+V seam for "insert my email" so tests can fake the focused-app input without SendInput.</summary>
public interface ITextPasteInput
{
    /// <summary>Sends Ctrl+V to the foreground window. False when there is no foreground window or Windows refuses the input.</summary>
    bool TrySendPaste();
}

/// <summary>Real clipboard adapter: System.Windows.Forms.Clipboard must run on an STA thread, so it marshals itself there.</summary>
internal sealed class WindowsSnippetClipboard : ISnippetClipboard
{
    private const int Attempts = 5;

    public bool TryReadText(out string text)
    {
        var value = string.Empty;
        var ok = RunOnStaThread(() => { value = Clipboard.ContainsText() ? Clipboard.GetText() : string.Empty; });
        text = ok ? value ?? string.Empty : string.Empty;
        return ok;
    }

    public bool TryWriteText(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        return RunOnStaThread(() => Clipboard.SetText(text));
    }

    private static bool RunOnStaThread(Action action)
    {
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            try
            {
                if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
                {
                    action();
                    return true;
                }
                var ok = false;
                var thread = new Thread(() =>
                {
                    try { action(); ok = true; }
                    catch (Exception) { ok = false; }
                }) { IsBackground = true };
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                if (thread.Join(TimeSpan.FromSeconds(3)) && ok) return true;
            }
            catch (Exception ex) when (ex is ExternalException or ThreadStateException)
            {
                // Clipboard busy / cannot create an STA thread: retry briefly, then report unavailable.
            }
            if (attempt < Attempts - 1) Thread.Sleep(30 * (attempt + 1));
        }
        return false;
    }
}

/// <summary>Real focused-app insertion: one SendInput Ctrl+V chord (VK_CONTROL + V down/up).</summary>
internal sealed class SendInputTextPaster : ITextPasteInput
{
    private const ushort VkV = 0x56;

    public bool TrySendPaste()
    {
        try
        {
            if (NativeMethods.GetForegroundWindow() == IntPtr.Zero) return false;
            var inputs = new[]
            {
                Key((ushort)NativeMethods.VkControl, 0),
                Key(VkV, 0),
                Key(VkV, NativeMethods.KeyEventFKeyUp),
                Key((ushort)NativeMethods.VkControl, NativeMethods.KeyEventFKeyUp),
            };
            return NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.Input>()) == inputs.Length;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static NativeMethods.Input Key(ushort virtualKey, uint flags) => new()
    {
        type = NativeMethods.InputKeyboard,
        u = new NativeMethods.InputUnion { ki = new NativeMethods.KeyboardInput { wVk = virtualKey, dwFlags = flags } },
    };
}

/// <summary>
/// 0.53 voice-command executor for local snippets + quick notes. Free (no Pro gate). All side effects go through
/// injectable seams (clipboard, focused-app paste, library load/save, id factory, log/notify/record callbacks), so
/// unit tests cover every branch with fakes and never touch the real clipboard or keyboard.
///
/// Privacy: the activity log receives snippet names and counts/outcome only; it never receives snippet text, note
/// content or note search words. History results are generic ("Added a note", "Read 3 notes", ...). Reading notes
/// puts the notes into the user-facing notification, never into logs or history.
/// </summary>
public sealed class SnippetNoteService
{
    // The read-back goes through the existing tray notification (a Win32 balloon: about 255 characters), so the
    // whole message is kept within that budget; the page always shows the full list.
    private const int MaxListedSnippetNames = 6;
    private const int MaxListedSnippetNameLength = 20;
    private const int MaxListedSnippetChars = 140;
    private const int MaxReadbackNotes = 5;
    private const int MaxReadbackChars = 200;
    private const int MaxReadbackNoteLength = 140;

    private readonly Action<string> _notify;
    private readonly Action<string, bool, string?> _record;
    private readonly ISnippetClipboard _clipboard;
    private readonly ITextPasteInput _paster;
    private readonly Func<SnippetNoteLibrary> _load;
    private readonly Action<SnippetNoteLibrary> _save;
    private readonly Func<string> _newId;
    private readonly Action<string> _logInfo;
    private readonly Action<string> _logWarn;

    public SnippetNoteService(
        Action<string> notify,
        Action<string, bool, string?> record,
        ISnippetClipboard? clipboard = null,
        ITextPasteInput? paster = null,
        Func<SnippetNoteLibrary>? load = null,
        Action<SnippetNoteLibrary>? save = null,
        Func<string>? newId = null,
        Action<string>? logInfo = null,
        Action<string>? logWarn = null)
    {
        _notify = notify ?? throw new ArgumentNullException(nameof(notify));
        _record = record ?? throw new ArgumentNullException(nameof(record));
        _clipboard = clipboard ?? new WindowsSnippetClipboard();
        _paster = paster ?? new SendInputTextPaster();
        _load = load ?? SnippetNoteStore.Load;
        _save = save ?? SnippetNoteStore.Save;
        _newId = newId ?? SnippetNoteValidator.NewId;
        _logInfo = logInfo ?? AppLog.Info;
        _logWarn = logWarn ?? AppLog.Warn;
    }

    /// <summary>Executes one parsed command. Unknown/None kinds are ignored; never throws for command input.</summary>
    public void Execute(SnippetNoteCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        switch (command.Kind)
        {
            case SnippetNoteCommandKind.None:
                return;
            case SnippetNoteCommandKind.SaveSnippetFromClipboard:
                SaveSnippetFromClipboard(command);
                return;
            case SnippetNoteCommandKind.SaveSnippet:
                SaveSnippet(command);
                return;
            case SnippetNoteCommandKind.InsertSnippet:
                InsertSnippet(command);
                return;
            case SnippetNoteCommandKind.CopySnippet:
                CopySnippet(command);
                return;
            case SnippetNoteCommandKind.DeleteSnippet:
                DeleteSnippet(command);
                return;
            case SnippetNoteCommandKind.DeleteNamed:
                DeleteNamed(command);
                return;
            case SnippetNoteCommandKind.ListSnippets:
                ListSnippets();
                return;
            case SnippetNoteCommandKind.AddNote:
                AddNote(command);
                return;
            case SnippetNoteCommandKind.ReadNotes:
                ReadNotes();
                return;
            case SnippetNoteCommandKind.DeleteNote:
                DeleteNote(command);
                return;
            case SnippetNoteCommandKind.RefuseBulkDelete:
                RefuseBulkDelete();
                return;
            default:
                return;
        }
    }

    // ----- Snippets: save ------------------------------------------------------------------------------------

    private void SaveSnippet(SnippetNoteCommand command)
    {
        try
        {
            lock (SnippetNoteStore.SyncRoot)
            {
                var library = _load();
                if (!SnippetNoteValidator.TryAddSnippet(library, command.Name, command.Content, out var entry, out var updated, out var error, _newId)
                    || entry is null || updated is null)
                {
                    RejectSnippet(error, command.Name, "save");
                    return;
                }
                _save(updated);
                _logInfo("SNIPPET_SAVED name=" + SafeName(entry.Name) + " source=spoken");
                _notify("Saved snippet \"" + entry.Name + "\".");
                Record("Saved snippet \"" + entry.Name + "\"", true);
            }
        }
        catch (Exception ex) when (IsLibraryFailure(ex))
        {
            Fail("SNIPPET_SAVE_FAILED", "Snippet not saved", ex);
        }
    }

    private void SaveSnippetFromClipboard(SnippetNoteCommand command)
    {
        var name = command.Name;
        if (VoiceCommandText.Normalize(name).Length == 0)
        {
            _logInfo("SNIPPET_SAVE_CLIPBOARD_NAME_MISSING");
            _notify("What should I call this snippet? Say \"save this as my email\".");
            Record("Snippet not saved: name needed", false);
            return;
        }
        bool readOk;
        string clipboardText;
        try { readOk = _clipboard.TryReadText(out clipboardText); }
        catch (Exception) { readOk = false; clipboardText = string.Empty; }
        if (!readOk)
        {
            _logWarn("SNIPPET_SAVE_CLIPBOARD_UNAVAILABLE name=" + SafeName(name));
            _notify("I couldn't read the clipboard. Copy the text first, then say \"save this as " + DisplayName(name) + "\" again.");
            Record("Snippet not saved: clipboard unavailable", false);
            return;
        }
        clipboardText ??= string.Empty;
        if (string.IsNullOrWhiteSpace(clipboardText))
        {
            _logInfo("SNIPPET_SAVE_CLIPBOARD_EMPTY name=" + SafeName(name));
            _notify("The clipboard has no text to save. Copy the text first, then say \"save this as " + DisplayName(name) + "\" again.");
            Record("Snippet not saved: clipboard empty", false);
            return;
        }
        try
        {
            lock (SnippetNoteStore.SyncRoot)
            {
                var library = _load();
                if (!SnippetNoteValidator.TryAddSnippet(library, name, clipboardText, out var entry, out var updated, out var error, _newId)
                    || entry is null || updated is null)
                {
                    RejectSnippet(error, name, "save-clipboard");
                    return;
                }
                _save(updated);
                _logInfo("SNIPPET_SAVED name=" + SafeName(entry.Name) + " source=clipboard");
                _notify("Saved snippet \"" + entry.Name + "\" from the clipboard.");
                Record("Saved snippet \"" + entry.Name + "\"", true);
            }
        }
        catch (Exception ex) when (IsLibraryFailure(ex))
        {
            Fail("SNIPPET_SAVE_FAILED", "Snippet not saved", ex);
        }
    }

    // ----- Snippets: insert / copy ----------------------------------------------------------------------------

    private void InsertSnippet(SnippetNoteCommand command)
    {
        var library = LoadLibrary("insert-snippet");
        if (library is null) return;
        var index = SnippetNoteMatcher.FindSnippetIndex(library, command.Name);
        if (index < 0)
        {
            MissingSnippet(command.Name, "insert");
            return;
        }
        var snippet = library.Snippets[index];
        bool wrote;
        try { wrote = _clipboard.TryWriteText(snippet.Content); }
        catch (Exception) { wrote = false; }
        if (!wrote)
        {
            _logWarn("SNIPPET_INSERT_FAILED name=" + SafeName(snippet.Name) + " reason=clipboard");
            _notify("I couldn't put \"" + snippet.Name + "\" on the clipboard, so I couldn't insert it. Try again, or copy it from the Snippets & notes page.");
            Record("Couldn't insert snippet \"" + snippet.Name + "\"", false);
            return;
        }
        bool pasted;
        try { pasted = _paster.TrySendPaste(); }
        catch (Exception) { pasted = false; }
        if (!pasted)
        {
            _logWarn("SNIPPET_INSERT_FAILED name=" + SafeName(snippet.Name) + " reason=paste");
            _notify("I put \"" + snippet.Name + "\" on the clipboard, but I couldn't paste it into the active app. Press Ctrl+V to paste it.");
            Record("Couldn't paste snippet \"" + snippet.Name + "\" (left on the clipboard)", false);
            return;
        }
        _logInfo("SNIPPET_INSERTED name=" + SafeName(snippet.Name));
        _notify("Inserted \"" + snippet.Name + "\".");
        Record("Inserted snippet \"" + snippet.Name + "\"", true);
    }

    private void CopySnippet(SnippetNoteCommand command)
    {
        var library = LoadLibrary("copy-snippet");
        if (library is null) return;
        var index = SnippetNoteMatcher.FindSnippetIndex(library, command.Name);
        if (index < 0)
        {
            MissingSnippet(command.Name, "copy");
            return;
        }
        var snippet = library.Snippets[index];
        bool wrote;
        try { wrote = _clipboard.TryWriteText(snippet.Content); }
        catch (Exception) { wrote = false; }
        if (!wrote)
        {
            _logWarn("SNIPPET_COPY_FAILED name=" + SafeName(snippet.Name) + " reason=clipboard");
            _notify("I couldn't copy \"" + snippet.Name + "\" to the clipboard. Try again in a moment.");
            Record("Couldn't copy snippet \"" + snippet.Name + "\"", false);
            return;
        }
        _logInfo("SNIPPET_COPIED name=" + SafeName(snippet.Name));
        _notify("Copied \"" + snippet.Name + "\" to the clipboard.");
        Record("Copied snippet \"" + snippet.Name + "\"", true);
    }

    // ----- Snippets / notes: delete ---------------------------------------------------------------------------

    private void DeleteSnippet(SnippetNoteCommand command)
    {
        if (VoiceCommandText.Normalize(command.Name).Length == 0)
        {
            _logWarn("SNIPPET_DELETE_NO_TARGET");
            _notify("Which snippet should I delete? Say \"delete snippet my email\".");
            Record("Snippet not deleted: name needed", false);
            return;
        }
        try
        {
            lock (SnippetNoteStore.SyncRoot)
            {
                var library = _load();
                var index = SnippetNoteMatcher.FindSnippetIndex(library, command.Name);
                if (index < 0)
                {
                    MissingSnippet(command.Name, "delete");
                    return;
                }
                var snippet = library.Snippets[index];
                if (!SnippetNoteValidator.TryDeleteSnippet(library, snippet.Id, out _, out var updated, out var error) || updated is null)
                {
                    _logWarn("SNIPPET_DELETE_REJECTED name=" + SafeName(snippet.Name));
                    _notify(string.IsNullOrWhiteSpace(error) ? "That snippet couldn't be deleted." : error!);
                    Record("Snippet not deleted", false);
                    return;
                }
                _save(updated);
                _logInfo("SNIPPET_DELETED name=" + SafeName(snippet.Name));
                _notify("Deleted snippet \"" + snippet.Name + "\".");
                Record("Deleted snippet \"" + snippet.Name + "\"", true);
            }
        }
        catch (Exception ex) when (IsLibraryFailure(ex))
        {
            Fail("SNIPPET_DELETE_FAILED", "Snippet not deleted", ex);
        }
    }

    private void DeleteNamed(SnippetNoteCommand command)
    {
        try
        {
            lock (SnippetNoteStore.SyncRoot)
            {
                var library = _load();
                var snippetIndex = SnippetNoteMatcher.FindSnippetIndex(library, command.Name);
                if (snippetIndex >= 0)
                {
                    var snippet = library.Snippets[snippetIndex];
                    if (!SnippetNoteValidator.TryDeleteSnippet(library, snippet.Id, out _, out var updated, out var error) || updated is null)
                    {
                        _logWarn("SNIPPET_DELETE_REJECTED name=" + SafeName(snippet.Name));
                        _notify(string.IsNullOrWhiteSpace(error) ? "That snippet couldn't be deleted." : error!);
                        Record("Snippet not deleted", false);
                        return;
                    }
                    _save(updated);
                    _logInfo("SNIPPET_DELETED name=" + SafeName(snippet.Name) + " source=named");
                    _notify("Deleted snippet \"" + snippet.Name + "\".");
                    Record("Deleted snippet \"" + snippet.Name + "\"", true);
                    return;
                }
                var matches = SnippetNoteMatcher.FindNoteIndexes(library, command.Name);
                if (matches.Count == 0)
                {
                    _logWarn("SNIPPET_NOTE_DELETE_MISSING");
                    _notify("I couldn't find a snippet named \"" + DisplayName(command.Name) + "\" or a matching note.");
                    Record("Nothing deleted: no matching snippet or note", false);
                    return;
                }
                if (matches.Count > 1)
                {
                    ReportNoteAmbiguous(matches);
                    return;
                }
                DeleteNoteAt(library, matches[0], "Deleted a note.", "Deleted a note", "named");
            }
        }
        catch (Exception ex) when (IsLibraryFailure(ex))
        {
            Fail("SNIPPET_NOTE_DELETE_FAILED", "Nothing deleted", ex);
        }
    }

    private void DeleteNote(SnippetNoteCommand command)
    {
        try
        {
            lock (SnippetNoteStore.SyncRoot)
            {
                var library = _load();
                var count = library.Notes.Count;
                if (command.LastNote)
                {
                    if (count == 0)
                    {
                        _logWarn("NOTE_DELETE_NO_TARGET last=true");
                        _notify("You don't have any notes to delete.");
                        Record("No notes to delete", false);
                        return;
                    }
                    DeleteNoteAt(library, count - 1, "Deleted the last note.", "Deleted the last note", "last");
                    return;
                }
                if (command.NoteNumber > 0)
                {
                    if (command.NoteNumber > count)
                    {
                        _logWarn("NOTE_DELETE_OUT_OF_RANGE number=" + command.NoteNumber.ToString(CultureInfo.InvariantCulture)
                            + " count=" + count.ToString(CultureInfo.InvariantCulture));
                        _notify(count == 0
                            ? "You don't have any notes yet."
                            : "I only have " + (count == 1 ? "1 note" : count.ToString(CultureInfo.InvariantCulture) + " notes")
                              + ". Say \"what are my notes?\" to hear them.");
                        Record("Note not deleted: no note " + command.NoteNumber.ToString(CultureInfo.InvariantCulture), false);
                        return;
                    }
                    DeleteNoteAt(library, command.NoteNumber - 1,
                        "Deleted note " + command.NoteNumber.ToString(CultureInfo.InvariantCulture) + ".",
                        "Deleted note " + command.NoteNumber.ToString(CultureInfo.InvariantCulture), "number");
                    return;
                }
                if (VoiceCommandText.Normalize(command.Name).Length == 0)
                {
                    _logWarn("NOTE_DELETE_NO_TARGET");
                    _notify("Which note should I delete? Say \"delete note 2\", \"delete the last note\", or a few words from the note.");
                    Record("Note not deleted: no note specified", false);
                    return;
                }
                var matches = SnippetNoteMatcher.FindNoteIndexes(library, command.Name);
                if (matches.Count == 0)
                {
                    _logWarn("NOTE_DELETE_NO_MATCH");
                    _notify("I couldn't find a note with those words. Say \"what are my notes?\" to hear them.");
                    Record("Note not deleted: no match", false);
                    return;
                }
                if (matches.Count > 1)
                {
                    ReportNoteAmbiguous(matches);
                    return;
                }
                DeleteNoteAt(library, matches[0], "Deleted the matching note.", "Deleted a note", "query");
            }
        }
        catch (Exception ex) when (IsLibraryFailure(ex))
        {
            Fail("NOTE_DELETE_FAILED", "Note not deleted", ex);
        }
    }

    /// <summary>Deletes one note (caller holds the library lock) and reports the outcome. Never logs note content.</summary>
    private bool DeleteNoteAt(SnippetNoteLibrary library, int index, string notifyMessage, string recordResult, string operation)
    {
        var note = library.Notes[index];
        if (!SnippetNoteValidator.TryDeleteNote(library, note.Id, out _, out var updated, out var error) || updated is null)
        {
            _logWarn("NOTE_DELETE_REJECTED operation=" + operation);
            _notify(string.IsNullOrWhiteSpace(error) ? "That note couldn't be deleted." : error!);
            Record("Note not deleted", false);
            return false;
        }
        try
        {
            _save(updated);
        }
        catch (Exception ex) when (IsLibraryFailure(ex))
        {
            Fail("NOTE_DELETE_FAILED", "Note not deleted", ex);
            return false;
        }
        _logInfo("NOTE_DELETED operation=" + operation + " index=" + (index + 1).ToString(CultureInfo.InvariantCulture)
            + " remaining=" + updated.Notes.Count.ToString(CultureInfo.InvariantCulture));
        _notify(notifyMessage);
        Record(recordResult, true);
        return true;
    }

    private void ReportNoteAmbiguous(IReadOnlyList<int> matches)
    {
        _logWarn("NOTE_DELETE_AMBIGUOUS matches=" + matches.Count.ToString(CultureInfo.InvariantCulture));
        var shown = matches.Take(5).Select(i => (i + 1).ToString(CultureInfo.InvariantCulture)).ToArray();
        var preview = string.Join(", ", shown) + (matches.Count > shown.Length ? ", and more" : string.Empty);
        _notify("I found " + matches.Count.ToString(CultureInfo.InvariantCulture) + " notes matching that (notes " + preview
            + "). Say \"delete note " + (matches[0] + 1).ToString(CultureInfo.InvariantCulture) + "\" or add more words so I know which one.");
        Record("Note not deleted: more than one match", false);
    }

    private void RefuseBulkDelete()
    {
        _logInfo("SNIPPET_NOTE_BULK_DELETE_REFUSED");
        _notify("I won't delete all snippets or notes by voice. Open Snippets & notes to manage or remove them.");
        Record("Bulk delete refused", false);
    }

    // ----- Notes: add / read ----------------------------------------------------------------------------------

    private void AddNote(SnippetNoteCommand command)
    {
        try
        {
            lock (SnippetNoteStore.SyncRoot)
            {
                var library = _load();
                if (!SnippetNoteValidator.TryAddNote(library, command.Content, out _, out var updated, out var error, _newId) || updated is null)
                {
                    _logWarn("NOTE_ADD_REJECTED");
                    _notify(string.IsNullOrWhiteSpace(error) ? "That note couldn't be saved." : error!);
                    Record("Note not added", false);
                    return;
                }
                _save(updated);
                var count = updated.Notes.Count;
                _logInfo("NOTE_ADDED count=" + count.ToString(CultureInfo.InvariantCulture));
                _notify("Saved note " + count.ToString(CultureInfo.InvariantCulture) + ".");
                Record("Added a note", true);
            }
        }
        catch (Exception ex) when (IsLibraryFailure(ex))
        {
            Fail("NOTE_ADD_FAILED", "Note not added", ex);
        }
    }

    private void ReadNotes()
    {
        var library = LoadLibrary("read-notes");
        if (library is null) return;
        var count = library.Notes.Count;
        if (count == 0)
        {
            _logInfo("NOTES_READ count=0");
            _notify("You don't have any notes yet. Say \"note that ...\" to add one.");
            Record("No notes to read", true);
            return;
        }
        var message = BuildNotesReadback(library, out var shown);
        _logInfo("NOTES_READ count=" + count.ToString(CultureInfo.InvariantCulture) + " shown=" + shown.ToString(CultureInfo.InvariantCulture));
        _notify(message);
        Record("Read " + count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " note" : " notes"), true);
    }

    private static string BuildNotesReadback(SnippetNoteLibrary library, out int shown)
    {
        var count = library.Notes.Count;
        var lines = new List<string>();
        var used = 0;
        shown = 0;
        for (var i = 0; i < count && shown < MaxReadbackNotes; i++)
        {
            var text = SingleLine(library.Notes[i].Content);
            if (text.Length > MaxReadbackNoteLength) text = text[..(MaxReadbackNoteLength - 1)] + "\u2026";
            var line = (i + 1).ToString(CultureInfo.InvariantCulture) + ". " + text;
            if (shown > 0 && used + line.Length > MaxReadbackChars) break;
            lines.Add(line);
            used += line.Length;
            shown++;
        }
        if (shown < count)
        {
            lines.Add("\u2026 and " + (count - shown).ToString(CultureInfo.InvariantCulture) + " more. Open Snippets & notes to see all.");
        }
        var heading = count == 1 ? "You have 1 note:" : "You have " + count.ToString(CultureInfo.InvariantCulture) + " notes:";
        return heading + "\n" + string.Join("\n", lines);
    }

    // ----- Snippets: list -------------------------------------------------------------------------------------

    private void ListSnippets()
    {
        var library = LoadLibrary("list-snippets");
        if (library is null) return;
        var count = library.Snippets.Count;
        if (count == 0)
        {
            _logInfo("SNIPPETS_LISTED count=0");
            _notify("You don't have any snippets yet. Say \"save my email as you@example.com\" to add one.");
            Record("No snippets to list", true);
            return;
        }
        var names = new List<string>();
        var used = 0;
        foreach (var snippet in library.Snippets)
        {
            if (names.Count >= MaxListedSnippetNames) break;
            var name = SingleLine(snippet.Name);
            if (name.Length > MaxListedSnippetNameLength) name = name[..(MaxListedSnippetNameLength - 1)] + "\u2026";
            if (names.Count > 0 && used + name.Length > MaxListedSnippetChars) break;
            names.Add(name);
            used += name.Length;
        }
        var message = "You have " + count.ToString(CultureInfo.InvariantCulture)
            + (count == 1 ? " snippet: " : " snippets: ") + string.Join(", ", names);
        if (names.Count < count) message += ", and " + (count - names.Count).ToString(CultureInfo.InvariantCulture) + " more";
        message += ". Say \"insert\" or \"copy\" and the name.";
        _logInfo("SNIPPETS_LISTED count=" + count.ToString(CultureInfo.InvariantCulture));
        _notify(message);
        Record("Listed " + count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " snippet" : " snippets"), true);
    }

    // ----- Shared helpers ------------------------------------------------------------------------------------

    private SnippetNoteLibrary? LoadLibrary(string operation)
    {
        try
        {
            lock (SnippetNoteStore.SyncRoot) return _load();
        }
        catch (Exception ex) when (IsLibraryFailure(ex))
        {
            _logWarn("SNIPPET_NOTE_LOAD_FAILED operation=" + operation + " reason=" + FailureKind(ex));
            _notify("Your snippets and notes couldn't be loaded right now. Try again in a moment.");
            Record("Snippets & notes couldn't be loaded", false);
            return null;
        }
    }

    private void MissingSnippet(string? spokenName, string action)
    {
        var display = DisplayName(spokenName);
        _logWarn("SNIPPET_MISSING action=" + action + " name=" + SafeName(spokenName));
        _notify("I don't have a snippet named \"" + display + "\". Add it on the Snippets & notes page, or say \"save my email as you@example.com\".");
        Record("Snippet not found: " + display, false);
    }

    private void RejectSnippet(string? error, string? name, string operation)
    {
        var message = string.IsNullOrWhiteSpace(error) ? "That snippet couldn't be saved." : error!;
        _logWarn("SNIPPET_SAVE_REJECTED operation=" + operation + " name=" + SafeName(name));
        _notify(message);
        Record("Snippet not saved", false);
    }

    private void Fail(string logPrefix, string recordResult, Exception ex)
    {
        _logWarn(logPrefix + " reason=" + FailureKind(ex));
        _notify("I couldn't update your snippets and notes right now. Try again in a moment.");
        Record(recordResult, false);
    }

    private void Record(string result, bool success, string? detail = null) => _record(result, success, detail);

    private static bool IsLibraryFailure(Exception ex) =>
        ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException;

    private static string FailureKind(Exception ex) => ex switch
    {
        InvalidDataException => "invalid-data",
        UnauthorizedAccessException => "access",
        ArgumentException => "invalid",
        _ => "io",
    };

    /// <summary>Single-line, control-free snippet name for log/metadata lines (snippet names may be logged; text never is).</summary>
    private static string SafeName(string? name)
    {
        var builder = new StringBuilder();
        foreach (var ch in name ?? string.Empty)
        {
            if (char.IsControl(ch))
            {
                builder.Append(' ');
                continue;
            }
            builder.Append(ch);
        }
        var text = builder.ToString().Trim();
        if (text.Length == 0) return "(none)";
        return text.Length <= 60 ? text : text[..57] + "...";
    }

    private static string DisplayName(string? name)
    {
        var text = SafeName(name);
        return text == "(none)" ? "that snippet" : text;
    }

    private static string SingleLine(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var builder = new StringBuilder(value.Length);
        var pendingSpace = false;
        foreach (var ch in value)
        {
            if (char.IsWhiteSpace(ch))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }
            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }
            builder.Append(ch);
        }
        return builder.ToString();
    }
}
