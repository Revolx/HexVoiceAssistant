using HexVoiceAssistant;

namespace HexVoiceAssistant.Tests;

/// <summary>Temp HEXVOICE_DATA_ROOT for snippets/notes store and voice-pipeline tests (same non-parallel collection as other env tests).</summary>
internal sealed class SnippetNoteTempData : IDisposable
{
    private readonly string? _previous;

    public SnippetNoteTempData()
    {
        _previous = Environment.GetEnvironmentVariable("HEXVOICE_DATA_ROOT");
        Root = Path.Combine(Path.GetTempPath(), "hexvoice-snippets-test-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", Root);
    }

    public string Root { get; }
    public string FilePath => Path.Combine(Root, SnippetNoteStore.FileName);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("HEXVOICE_DATA_ROOT", _previous);
        try
        {
            if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
        }
        catch
        {
            // Best-effort temp cleanup; the assertion result is already decided.
        }
    }
}

internal static class SnippetNoteFixtures
{
    public static SnippetEntry Snippet(string id = "s1", string name = "my email", string content = "you@example.com") =>
        new(id, name, content);

    public static NoteEntry Note(string id = "n1", string content = "the parcel is at the door") =>
        new(id, content);

    public static SnippetNoteLibrary Library() =>
        new(new[] { Snippet(), Snippet("s2", "my address", "123 Main St\nSpringfield") }, new[] { Note(), Note("n2", "buy milk") });

    public static SnippetNoteLibrary OneSnippet() => new(new[] { Snippet() });
    public static SnippetNoteLibrary OneNote() => new(notes: new[] { Note() });
}

/// <summary>In-memory clipboard fake. The real Windows clipboard is never touched by tests.</summary>
internal sealed class FakeSnippetClipboard : ISnippetClipboard
{
    public string Text { get; set; } = string.Empty;
    public bool ReadAvailable { get; set; } = true;
    public bool WriteAvailable { get; set; } = true;
    public bool ThrowOnRead { get; set; }
    public bool ThrowOnWrite { get; set; }
    public int Reads { get; private set; }
    public int Writes { get; private set; }
    public List<string> WrittenValues { get; } = new();

    public bool TryReadText(out string text)
    {
        Reads++;
        if (ThrowOnRead) throw new InvalidOperationException("simulated clipboard read failure");
        text = ReadAvailable ? Text : string.Empty;
        return ReadAvailable;
    }

    public bool TryWriteText(string text)
    {
        Writes++;
        if (ThrowOnWrite) throw new InvalidOperationException("simulated clipboard write failure");
        if (!WriteAvailable || string.IsNullOrEmpty(text)) return false;
        WrittenValues.Add(text);
        Text = text;
        return true;
    }
}

/// <summary>Fake focused-app Ctrl+V seam; can snapshot what the clipboard held at the moment of pasting.</summary>
internal sealed class FakeSnippetPasteInput : ITextPasteInput
{
    public bool Succeeds { get; set; } = true;
    public bool Throws { get; set; }
    public int Calls { get; private set; }
    public Func<string>? ClipboardTextAtPaste { get; set; }
    public string? SeenClipboardText { get; private set; }

    public bool TrySendPaste()
    {
        Calls++;
        SeenClipboardText = ClipboardTextAtPaste?.Invoke();
        if (Throws) throw new InvalidOperationException("simulated paste failure");
        return Succeeds;
    }
}
