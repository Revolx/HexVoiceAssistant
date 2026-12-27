using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// Pipeline-level tests for the 0.53 free voice commands: a real VoiceAssistantService, the real JSON store under
/// a temp HEXVOICE_DATA_ROOT, and the existing command pipeline via the internal RunTranscriptForTestAsync seam.
/// No clipboard/paste command is routed here (those use the fake-seam service tests) and the real clipboard is
/// never touched. Pro is forced off so the tests prove the new commands are free.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public class SnippetNoteVoicePipelineTests
{
    private static async Task WithFreePipelineAsync(Func<VoiceAssistantService, List<VoiceCommandHistoryEntry>, List<string>, Task> test)
    {
        using var data = new SnippetNoteTempData();
        var previous = ProEntitlement.TestOverride;
        ProEntitlement.TestOverride = false;
        await ProEntitlement.RefreshAsync();
        try
        {
            using var service = new VoiceAssistantService();
            var recorded = new List<VoiceCommandHistoryEntry>();
            var notified = new List<string>();
            service.CommandRecorded += recorded.Add;
            service.NotificationRequested += notified.Add;
            await test(service, recorded, notified);
        }
        finally
        {
            ProEntitlement.TestOverride = previous;
            ProEntitlement.ResetForTests();
        }
    }

    [Fact]
    public async Task SaveSpokenSnippet_IsFree_AndHistoryHidesTheSnippetText()
    {
        await WithFreePipelineAsync(async (service, recorded, notified) =>
        {
            Assert.False(ProEntitlement.IsPro);
            await service.RunTranscriptForTestAsync("save my email as secret@example.com");

            var entry = Assert.Single(recorded);
            Assert.True(entry.Success);
            Assert.Equal("Push-to-talk", entry.Mode);
            Assert.Equal("Saved snippet \"my email\"", entry.Result);
            Assert.DoesNotContain("secret@example.com", entry.Transcript);
            Assert.DoesNotContain("secret@example.com", entry.Result);
            Assert.DoesNotContain("secret@example.com", entry.Detail ?? string.Empty);
            Assert.Contains("my email", entry.Transcript);
            Assert.Contains("text hidden", entry.Transcript);

            var stored = SnippetNoteStore.Load();
            var snippet = Assert.Single(stored.Snippets);
            Assert.Equal("my email", snippet.Name);
            Assert.Equal("secret@example.com", snippet.Content);
            Assert.True(SnippetNoteValidator.IsValidId(snippet.Id));

            var log = File.ReadAllText(AppPaths.ActivityLogPath);
            Assert.Contains("SNIPPET_SAVED name=my email source=spoken", log);
            Assert.DoesNotContain("secret@example.com", log);
            Assert.Contains(notified, message => message.Contains("Saved snippet \"my email\"", StringComparison.Ordinal));
            Assert.DoesNotContain(notified, message => message.Contains("secret@example.com", StringComparison.Ordinal));
        });
    }

    [Fact]
    public async Task AddNoteThenReadNotes_IsFree_AndReadbackContentStaysOutOfHistoryAndLogs()
    {
        await WithFreePipelineAsync(async (service, recorded, notified) =>
        {
            await service.RunTranscriptForTestAsync("note that the parcel is at the door");

            var added = Assert.Single(recorded);
            Assert.True(added.Success);
            Assert.Equal("Added a note", added.Result);
            Assert.Equal("add a note (content hidden)", added.Transcript);
            Assert.DoesNotContain("parcel", added.Transcript);
            Assert.DoesNotContain("parcel", added.Result);
            Assert.Contains("Saved note 1.", notified[^1]);
            Assert.Equal("the parcel is at the door", Assert.Single(SnippetNoteStore.Load().Notes).Content);

            await service.RunTranscriptForTestAsync("what are my notes?");

            Assert.Equal(2, recorded.Count);
            var read = recorded[1];
            Assert.True(read.Success);
            Assert.Equal("Read 1 note", read.Result);
            Assert.Equal("what are my notes?", read.Transcript);
            Assert.DoesNotContain("parcel", read.Result);
            Assert.DoesNotContain("parcel", read.Transcript);
            Assert.Contains("the parcel is at the door", notified[^1]);
            Assert.Contains("You have 1 note:", notified[^1]);

            var log = File.ReadAllText(AppPaths.ActivityLogPath);
            Assert.Contains("NOTE_ADDED count=1", log);
            Assert.Contains("NOTES_READ count=1 shown=1", log);
            Assert.DoesNotContain("parcel", log);
            Assert.DoesNotContain("the parcel is at the door", log);
        });
    }

    [Fact]
    public async Task SaveListDeleteSnippetRoundTrip_ThroughTheVoicePipeline()
    {
        await WithFreePipelineAsync(async (service, recorded, notified) =>
        {
            await service.RunTranscriptForTestAsync("save my email as hello@example.com");
            await service.RunTranscriptForTestAsync("what are my snippets?");
            await service.RunTranscriptForTestAsync("delete my email");

            Assert.Equal(3, recorded.Count);
            Assert.True(recorded[0].Success);
            Assert.Equal("Saved snippet \"my email\"", recorded[0].Result);
            Assert.Equal("Listed 1 snippet", recorded[1].Result);
            Assert.True(recorded[1].Success);
            Assert.Equal("Deleted snippet \"my email\"", recorded[2].Result);
            Assert.True(recorded[2].Success);
            Assert.Equal("delete item (details hidden)", recorded[2].Transcript);

            Assert.Contains(notified, message => message.Contains("You have 1 snippet: my email", StringComparison.Ordinal));
            Assert.DoesNotContain(notified, message => message.Contains("hello@example.com", StringComparison.Ordinal));
            Assert.DoesNotContain(recorded, entry => entry.Transcript.Contains("hello@example.com", StringComparison.Ordinal));
            Assert.DoesNotContain(recorded, entry => entry.Result.Contains("hello@example.com", StringComparison.Ordinal));
            Assert.Empty(SnippetNoteStore.Load().Snippets);

            var log = File.ReadAllText(AppPaths.ActivityLogPath);
            Assert.Contains("SNIPPETS_LISTED count=1", log);
            Assert.Contains("SNIPPET_DELETED name=my email source=named", log);
            Assert.DoesNotContain("hello@example.com", log);
        });
    }

    [Fact]
    public async Task DeleteNoteByNumber_ThroughTheFreePipeline_LeavesNoContentInHistoryOrLogs()
    {
        await WithFreePipelineAsync(async (service, recorded, notified) =>
        {
            await service.RunTranscriptForTestAsync("note that the parcel is at the door");
            await service.RunTranscriptForTestAsync("remember that the spare key is under the mat");
            await service.RunTranscriptForTestAsync("delete note 1");

            Assert.Equal(3, recorded.Count);
            var deleted = recorded[2];
            Assert.True(deleted.Success);
            Assert.Equal("Deleted note 1", deleted.Result);
            Assert.Equal("delete note (details hidden)", deleted.Transcript);
            Assert.Equal("Deleted note 1.", notified[^1]);

            var notes = SnippetNoteStore.Load().Notes;
            var remaining = Assert.Single(notes);
            Assert.Equal("the spare key is under the mat", remaining.Content);

            var log = File.ReadAllText(AppPaths.ActivityLogPath);
            Assert.Contains("NOTE_DELETED operation=number index=1 remaining=1", log);
            Assert.DoesNotContain("parcel", log);
            Assert.DoesNotContain("spare key", log);
        });
    }

    [Fact]
    public async Task InsertMissingSnippet_ThroughThePipeline_ReportsNotFoundWithoutTouchingTheClipboard()
    {
        await WithFreePipelineAsync(async (service, recorded, notified) =>
        {
            await service.RunTranscriptForTestAsync("insert my email");

            var entry = Assert.Single(recorded);
            Assert.False(entry.Success);
            Assert.Equal("Snippet not found: my email", entry.Result);
            Assert.Equal("insert my email", entry.Transcript);
            Assert.Contains("don't have a snippet named \"my email\"", notified[^1]);
            Assert.Contains("SNIPPET_MISSING action=insert name=my email", File.ReadAllText(AppPaths.ActivityLogPath));
            Assert.Empty(SnippetNoteStore.Load().Snippets);
        });
    }

    [Fact]
    public async Task ExistingSystemCommands_StillWinOverSnippetPhrases()
    {
        await WithFreePipelineAsync(async (service, recorded, notified) =>
        {
            await service.RunTranscriptForTestAsync("copy a screenshot");
            await service.RunTranscriptForTestAsync("use sharex to take a screenshot");

            Assert.Equal(2, recorded.Count);
            Assert.All(recorded, entry =>
            {
                Assert.False(entry.Success);
                Assert.Equal("Pro feature: screenshots by voice", entry.Result);
            });
            Assert.All(notified, message => Assert.Contains("Pro feature: screenshots by voice", message));
            Assert.Empty(SnippetNoteStore.Load().Snippets);
            Assert.Empty(SnippetNoteStore.Load().Notes);
            var log = File.ReadAllText(AppPaths.ActivityLogPath);
            Assert.Contains("PRO_GATE kind=SystemCommand kind=ScreenshotClipboard pro=false", log);
            Assert.Contains("PRO_GATE kind=SystemCommand kind=ScreenshotShareX pro=false", log);
            Assert.DoesNotContain("SNIPPET_", log);
        });
    }

    [Fact]
    public async Task PushToTalkHeardLog_NeverCarriesNoteContentOrSnippetText()
    {
        await WithFreePipelineAsync(async (service, recorded, notified) =>
        {
            // Prime the real catalog exactly as the PTT start path does before a transcript arrives.
            await service.RunTranscriptForTestAsync("what are my notes?");
            recorded.Clear();
            notified.Clear();
            await service.RunPushToTalkTranscriptAsync("note that the parcel is at the door", CancellationToken.None);
            await service.RunPushToTalkTranscriptAsync("save my email as secret@example.com", CancellationToken.None);
            await service.RunPushToTalkTranscriptAsync("delete the note about the parcel", CancellationToken.None);

            var log = File.ReadAllText(AppPaths.ActivityLogPath);
            Assert.Contains("HEARD: add a note (content hidden)", log);
            Assert.Contains("HEARD: save snippet \"my email\" (text hidden)", log);
            Assert.Contains("HEARD: delete note (details hidden)", log);
            Assert.DoesNotContain("parcel", log, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("secret@example.com", log, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(recorded, entry => entry.Transcript == "add a note (content hidden)");
            Assert.DoesNotContain(recorded, entry => entry.Transcript.Contains("parcel", StringComparison.OrdinalIgnoreCase));
        });
    }
}
