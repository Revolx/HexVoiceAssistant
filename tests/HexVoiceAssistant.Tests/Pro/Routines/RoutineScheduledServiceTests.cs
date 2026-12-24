using System.Collections.Concurrent;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

// Exercises the public scheduler -> service entry point. The entitlement override is process-wide, so this shares
// the non-parallel settings-store collection with the other Pro/environment tests.
[Collection(SettingsStoreCollection.Name)]
public class RoutineScheduledServiceTests
{
    private static VoiceRoutine CalcRoutine() =>
        new("Calc", Array.Empty<string>(), new[] { "what is 12 times 8" }, RoutineSchedule.Daily(new TimeOnly(7, 30)));

    [Fact]
    public async Task RunScheduledRoutineAsync_WithoutTheAssistantStarted_RunsStepsThroughTheExistingPipeline()
    {
        using var data = new RoutineTempData();
        var previous = ProEntitlement.TestOverride;
        ProEntitlement.TestOverride = true;
        await ProEntitlement.RefreshAsync();
        try
        {
            using var service = new VoiceAssistantService();
            var recorded = new ConcurrentQueue<VoiceCommandHistoryEntry>();
            service.CommandRecorded += entry => recorded.Enqueue(entry);

            // StartAsync is deliberately never called: a scheduled routine must still load the catalog and run its steps.
            var ran = await service.RunScheduledRoutineAsync(CalcRoutine());

            Assert.True(ran);
            var entries = recorded.ToArray();
            Assert.Contains(entries, e => e.Mode == "Scheduled" && e.Transcript == "what is 12 times 8" && e.Success && e.Result.Contains("96"));
            Assert.Contains(entries, e => e.Mode == "Scheduled" && e.Result == "Routine: Calc (1/1 steps)" && e.Success);
            Assert.All(entries, e => Assert.Equal("Scheduled", e.Mode));

            var log = File.ReadAllText(AppPaths.ActivityLogPath);
            Assert.Contains("ROUTINE_STARTED name=Calc steps=1", log);
            Assert.Contains("ROUTINE_STEP index=1 ok=true", log);
            Assert.Contains("ROUTINE_FINISHED name=Calc completed=1/1", log);
            Assert.Contains("CALCULATOR ok=true", log);
        }
        finally
        {
            ProEntitlement.TestOverride = previous;
            ProEntitlement.ResetForTests();
        }
    }

    [Fact]
    public async Task RunScheduledRoutineAsync_WhenNotPro_ReturnsFalseWithAMetadataLogAndNoHistory()
    {
        using var data = new RoutineTempData();
        var previous = ProEntitlement.TestOverride;
        ProEntitlement.TestOverride = false;
        await ProEntitlement.RefreshAsync();
        try
        {
            using var service = new VoiceAssistantService();
            var recorded = new ConcurrentQueue<VoiceCommandHistoryEntry>();
            service.CommandRecorded += entry => recorded.Enqueue(entry);

            var ran = await service.RunScheduledRoutineAsync(CalcRoutine());

            Assert.False(ran);
            Assert.Empty(recorded);
            var log = File.ReadAllText(AppPaths.ActivityLogPath);
            Assert.Contains("ROUTINE_BLOCKED pro=false scheduled=true", log);
            Assert.DoesNotContain("ROUTINE_STARTED name=Calc", log);
        }
        finally
        {
            ProEntitlement.TestOverride = previous;
            ProEntitlement.ResetForTests();
        }
    }
}
