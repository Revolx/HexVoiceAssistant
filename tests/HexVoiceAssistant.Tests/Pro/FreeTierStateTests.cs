using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests.Pro;

/// <summary>
/// 0.44: the authoritative free Detailed-preview counter lives outside app-settings.json. These tests pin that
/// editing SystemDetailedPreviewUses down to 0 (or deleting the setting) cannot grant extra previews, that JSON 2
/// still blocks, that Pro is unaffected, and that fresh/missing/corrupt protected state behaves sensibly.
/// </summary>
[Collection(SettingsStoreCollection.Name)]
public class FreeTierStateTests
{
    [Fact]
    public void FreshDataRoot_HasNoState_AndUsesTheJsonValue()
    {
        using var root = new TempDataRoot();
        Assert.False(File.Exists(FreeTierState.StatePath));
        Assert.Equal(0, FreeTierState.ReadDetailedPreviewUses());
        Assert.Equal(0, FreeTierState.EffectiveDetailedPreviewUses(0));
        Assert.Equal(1, FreeTierState.EffectiveDetailedPreviewUses(1));
        Assert.Equal(2, FreeTierState.EffectiveDetailedPreviewUses(2));
        Assert.Equal(2, FreeTierState.EffectiveDetailedPreviewUses(99));
        Assert.Equal(0, FreeTierState.EffectiveDetailedPreviewUses(-5));
        // A fresh profile still gets both free previews.
        Assert.True(FreeTierPolicy.CanViewDetailed(FreeTierState.EffectiveDetailedPreviewUses(0), isPro: false));
        Assert.Equal(2, FreeTierPolicy.RemainingDetailedPreviews(FreeTierState.EffectiveDetailedPreviewUses(0)));
    }

    [Fact]
    public void RecordOne_ThenEditingTheJsonBackToZero_DoesNotGrantAnExtraPreview()
    {
        using var root = new TempDataRoot();

        Assert.True(FreeTierState.RecordDetailedPreviewUses(1));
        // The user edits app-settings.json SystemDetailedPreviewUses from 1 back to 0 (or deletes the setting).
        var afterEdit = FreeTierState.EffectiveDetailedPreviewUses(0);

        Assert.Equal(1, afterEdit);
        Assert.Equal(1, FreeTierPolicy.RemainingDetailedPreviews(afterEdit));
        Assert.True(FreeTierPolicy.CanViewDetailed(afterEdit, isPro: false));
        // Consuming the next preview reaches 2, and resetting the JSON again still blocks.
        Assert.True(FreeTierState.RecordDetailedPreviewUses(2));
        Assert.Equal(2, FreeTierState.EffectiveDetailedPreviewUses(0));
        Assert.False(FreeTierPolicy.CanViewDetailed(FreeTierState.EffectiveDetailedPreviewUses(0), isPro: false));
        Assert.True(FreeTierPolicy.IsDetailedPreviewExhausted(FreeTierState.EffectiveDetailedPreviewUses(0), isPro: false));
    }

    [Fact]
    public void JsonTwo_WithNoProtectedState_StillBlocksDetailed()
    {
        using var root = new TempDataRoot();
        Assert.Equal(2, FreeTierState.EffectiveDetailedPreviewUses(2));
        Assert.False(FreeTierPolicy.CanViewDetailed(FreeTierState.EffectiveDetailedPreviewUses(2), isPro: false));
        Assert.False(FreeTierPolicy.CanViewDetailed(2, isPro: false));
    }

    [Fact]
    public void JsonValueHigherThanTheProtectedValue_IsHonoured()
    {
        using var root = new TempDataRoot();
        Assert.True(FreeTierState.RecordDetailedPreviewUses(1));
        Assert.Equal(2, FreeTierState.EffectiveDetailedPreviewUses(2));
        Assert.Equal(1, FreeTierState.EffectiveDetailedPreviewUses(0));
    }

    [Fact]
    public void Pro_IsUnaffected_ByAnExhaustedProtectedCounter()
    {
        using var root = new TempDataRoot();
        Assert.True(FreeTierState.RecordDetailedPreviewUses(2));
        var effective = FreeTierState.EffectiveDetailedPreviewUses(0);
        Assert.Equal(2, effective);
        Assert.True(FreeTierPolicy.CanViewDetailed(effective, isPro: true));
        Assert.True(FreeTierPolicy.CanViewDetailed(2, isPro: true));
        // Pro consuming nothing never touches or lowers the historical free counter.
        Assert.Equal(2, FreeTierState.ReadDetailedPreviewUses());
    }

    [Fact]
    public void Record_IsMonotonic_NeverLowersAHigherProtectedValue()
    {
        using var root = new TempDataRoot();
        Assert.True(FreeTierState.RecordDetailedPreviewUses(2));
        Assert.Equal(2, FreeTierState.ReadDetailedPreviewUses());
        Assert.True(FreeTierState.RecordDetailedPreviewUses(0));
        Assert.Equal(2, FreeTierState.ReadDetailedPreviewUses());
        Assert.Equal(2, FreeTierState.EffectiveDetailedPreviewUses(0));
    }

    [Fact]
    public void MissingState_AfterTheJsonWasExhausted_StillUsesTheJsonValue()
    {
        using var root = new TempDataRoot();
        Assert.False(File.Exists(FreeTierState.StatePath));
        Assert.Equal(2, FreeTierState.EffectiveDetailedPreviewUses(2));
        Assert.False(FreeTierPolicy.CanViewDetailed(FreeTierState.EffectiveDetailedPreviewUses(2), isPro: false));
    }

    [Fact]
    public void CorruptState_IsTreatedAsExhausted_SoTamperingCannotUnlockPreviews()
    {
        var cases = new[]
        {
            new byte[] { 1, 2, 3 },
            new byte[] { 0, 0, 0, 0, 0, 0, 0, 0 },
            new byte[38],
            System.Text.Encoding.ASCII.GetBytes("HXFT" + new string('0', 34)),
        };
        foreach (var bytes in cases)
        {
            using var root = new TempDataRoot();
            File.WriteAllBytes(FreeTierState.StatePath, bytes);

            Assert.Equal(FreeTierPolicy.FreeDetailedSystemPreviewLimit, FreeTierState.ReadDetailedPreviewUses());
            Assert.Equal(2, FreeTierState.EffectiveDetailedPreviewUses(0));
            Assert.False(FreeTierPolicy.CanViewDetailed(FreeTierState.EffectiveDetailedPreviewUses(0), isPro: false));
        }
    }

    [Fact]
    public void CorruptState_IsRepairedToExhaustedOnTheNextRecord()
    {
        using var root = new TempDataRoot();
        File.WriteAllBytes(FreeTierState.StatePath, new byte[] { 9, 9, 9 });

        Assert.True(FreeTierState.RecordDetailedPreviewUses(1));

        Assert.Equal(2, FreeTierState.ReadDetailedPreviewUses());
        Assert.Equal(2, FreeTierState.EffectiveDetailedPreviewUses(0));
    }

    [Fact]
    public void ProtectedState_IsIsolatedPerDataRoot_SoAFreshRootStartsAtZero()
    {
        using var first = new TempDataRoot();
        Assert.True(FreeTierState.RecordDetailedPreviewUses(2));
        var firstPath = FreeTierState.StatePath;
        Assert.Equal(2, FreeTierState.EffectiveDetailedPreviewUses(0));

        using (var second = new TempDataRoot())
        {
            Assert.NotEqual(firstPath, FreeTierState.StatePath);
            Assert.False(File.Exists(FreeTierState.StatePath));
            Assert.Equal(0, FreeTierState.EffectiveDetailedPreviewUses(0));
            Assert.True(FreeTierState.RecordDetailedPreviewUses(1));
            Assert.Equal(1, FreeTierState.EffectiveDetailedPreviewUses(0));
        }

        // Back on the first root: its own counter is untouched (2), while the second root's state never leaked in.
        Assert.Equal(firstPath, FreeTierState.StatePath);
        Assert.Equal(2, FreeTierState.EffectiveDetailedPreviewUses(0));
    }

    [Fact]
    public void JsonResetAfterOneUse_StillNeedsExactlyOneMoreVisitBeforeBasicFallback()
    {
        using var root = new TempDataRoot();
        Assert.True(FreeTierState.RecordDetailedPreviewUses(1));
        // The user resets the JSON to 0 after the first preview: the next visit is the second and final preview.
        var used = FreeTierState.EffectiveDetailedPreviewUses(0);
        Assert.Equal(1, used);
        var next = FreeTierPolicy.NextDetailedPreviewUses(used);
        Assert.Equal(2, next);
        Assert.True(FreeTierState.RecordDetailedPreviewUses(next));
        Assert.True(FreeTierPolicy.IsDetailedPreviewExhausted(FreeTierState.EffectiveDetailedPreviewUses(0), isPro: false));
    }
}
