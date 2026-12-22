using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>Pure interpolation / easing / window-offset math behind the System page's graph and sparkline motion.</summary>
public class SystemMotionTests
{
    [Fact]
    public void EaseOutCubic_HitsEndpoints_IsMonotonic_AndClamps()
    {
        Assert.Equal(0.0, SystemMotionMath.EaseOutCubic(-1), 10);
        Assert.Equal(0.0, SystemMotionMath.EaseOutCubic(0), 10);
        Assert.Equal(0.875, SystemMotionMath.EaseOutCubic(0.5), 10);
        Assert.Equal(1.0, SystemMotionMath.EaseOutCubic(1), 10);
        Assert.Equal(1.0, SystemMotionMath.EaseOutCubic(2), 10);
        double prev = 0;
        for (var i = 1; i <= 20; i++)
        {
            var v = SystemMotionMath.EaseOutCubic(i / 20.0);
            Assert.True(v >= prev);
            prev = v;
        }
    }

    [Fact]
    public void EaseInOutCubic_IsSymmetric_AndHitsEndpoints()
    {
        Assert.Equal(0.0, SystemMotionMath.EaseInOutCubic(0), 10);
        Assert.Equal(0.5, SystemMotionMath.EaseInOutCubic(0.5), 10);
        Assert.Equal(1.0, SystemMotionMath.EaseInOutCubic(1), 10);
        for (var i = 0; i <= 10; i++)
        {
            var t = i / 10.0;
            Assert.Equal(1.0 - SystemMotionMath.EaseInOutCubic(t), SystemMotionMath.EaseInOutCubic(1 - t), 10);
        }
        Assert.True(SystemMotionMath.EaseInOutCubic(0.25) < 0.25);
        Assert.True(SystemMotionMath.EaseInOutCubic(0.75) > 0.75);
    }

    [Fact]
    public void Lerp_InterpolatesAndClampedVariantClamps()
    {
        Assert.Equal(25.0, SystemMotionMath.Lerp(20, 40, 0.25), 10);
        Assert.Equal(20.0, SystemMotionMath.LerpClamped(20, 40, -3), 10);
        Assert.Equal(40.0, SystemMotionMath.LerpClamped(20, 40, 3), 10);
        Assert.Equal(30.0, SystemMotionMath.LerpClamped(20, 40, 0.5), 10);
    }

    [Fact]
    public void SlotX_MapsFixedSlots_AcrossThePlot()
    {
        // capacity 5 -> slots 4: 5 samples fill left..right exactly.
        Assert.Equal(10f, SystemMotionMath.SlotX(10, 100, 0, 4));
        Assert.Equal(60f, SystemMotionMath.SlotX(10, 100, 2, 4));
        Assert.Equal(110f, SystemMotionMath.SlotX(10, 100, 4, 4));
        Assert.Equal(10f, SystemMotionMath.SlotX(10, 100, 0, 0)); // degenerate slots never divide by zero
    }

    [Fact]
    public void SlideX_OldWindowAtPhaseZero_NewWindowAtPhaseOne_NoJump()
    {
        // capacity 5, frame has 6 samples (5 old + new), slots = capacity-1 = 4.
        const float left = 10, width = 100;
        const int slots = 4;
        // phase 0: old window occupies exactly slots 0..4; the incoming sample sits one slot beyond the right edge.
        Assert.Equal(10f, SystemMotionMath.SlideX(left, width, 0, slots, 0));
        Assert.Equal(60f, SystemMotionMath.SlideX(left, width, 2, slots, 0));
        Assert.Equal(110f, SystemMotionMath.SlideX(left, width, 4, slots, 0));
        Assert.Equal(135f, SystemMotionMath.SlideX(left, width, 5, slots, 0));
        // phase 1: the old window is one slot to the left and the new sample reaches the right edge.
        Assert.Equal(-15f, SystemMotionMath.SlideX(left, width, 0, slots, 1));
        Assert.Equal(35f, SystemMotionMath.SlideX(left, width, 2, slots, 1));
        Assert.Equal(85f, SystemMotionMath.SlideX(left, width, 4, slots, 1));
        Assert.Equal(110f, SystemMotionMath.SlideX(left, width, 5, slots, 1));
        // halfway: fractional offset, never a full-slot jump.
        Assert.Equal(47.5f, SystemMotionMath.SlideX(left, width, 2, slots, 0.5));
        Assert.Equal(122.5f, SystemMotionMath.SlideX(left, width, 5, slots, 0.5));
    }

    [Fact]
    public void GrowingX_OldPointsKeepOldSpacingAtZero_AndSpreadAtOne_NewPointEntersFromRight()
    {
        const float left = 10, width = 100;
        // oldCount 4 -> newCount 5, start x for new point = left + width*(1 + 1/(5-1)) = 135.
        Assert.Equal(10f, SystemMotionMath.GrowingX(left, width, 0, 4, 5, 0));
        Assert.Equal(110f, SystemMotionMath.GrowingX(left, width, 3, 4, 5, 0));
        Assert.Equal(135f, SystemMotionMath.GrowingX(left, width, 4, 4, 5, 0));
        Assert.Equal(10f, SystemMotionMath.GrowingX(left, width, 0, 4, 5, 1));
        Assert.Equal(85f, SystemMotionMath.GrowingX(left, width, 3, 4, 5, 1));
        Assert.Equal(110f, SystemMotionMath.GrowingX(left, width, 4, 4, 5, 1));
        var mid = SystemMotionMath.GrowingX(left, width, 4, 4, 5, 0.5);
        Assert.True(mid > 110f && mid < 135f);
        // single old sample: it stays at the left; the second point enters from the right.
        Assert.Equal(10f, SystemMotionMath.GrowingX(left, width, 0, 1, 2, 0.5));
        Assert.Equal(210f, SystemMotionMath.GrowingX(left, width, 1, 1, 2, 0));
        Assert.Equal(110f, SystemMotionMath.GrowingX(left, width, 1, 1, 2, 1));
    }

    [Fact]
    public void Sanitize_ClampsAndDropsNonFiniteValues()
    {
        var v = SystemMotionMath.Sanitize(new[] { -5.0, 42.0, double.NaN, 140.0, double.PositiveInfinity, 7.5 });
        Assert.Equal(new[] { 0.0, 42.0, 100.0, 7.5 }, v);
        Assert.Empty(SystemMotionMath.Sanitize(null));
        Assert.Empty(SystemMotionMath.Sanitize(Array.Empty<double>()));
    }

    [Fact]
    public void Classify_DetectsAppendSlideAndReplacement()
    {
        var full = new[] { 10.0, 20.0, 30.0, 40.0, 50.0 };
        // full window: one sample dropped, one appended -> slide.
        Assert.Equal(SystemHistoryMotionKind.Slide, SystemMotionMath.Classify(full, new[] { 20.0, 30.0, 40.0, 50.0, 60.0 }, 5));
        // growing window: same prefix plus one sample -> rise.
        Assert.Equal(SystemHistoryMotionKind.Rise, SystemMotionMath.Classify(new[] { 10.0, 20.0 }, new[] { 10.0, 20.0, 30.0 }, 5));
        // identical -> nothing to do.
        Assert.Equal(SystemHistoryMotionKind.None, SystemMotionMath.Classify(full, full, 5));
        // replacement / reorder / reset -> snap, never a misleading slide.
        Assert.Equal(SystemHistoryMotionKind.Snap, SystemMotionMath.Classify(full, new[] { 90.0, 80.0, 70.0, 60.0, 50.0 }, 5));
        Assert.Equal(SystemHistoryMotionKind.Snap, SystemMotionMath.Classify(new[] { 1.0, 2.0, 3.0 }, new[] { 2.0, 3.0 }, 5));
        Assert.Equal(SystemHistoryMotionKind.Snap, SystemMotionMath.Classify(full, new[] { 20.0, 30.0, 40.0, 50.0, 60.0 }, 4)); // over capacity
        Assert.Equal(SystemHistoryMotionKind.Snap, SystemMotionMath.Classify(null, full, 5));
        Assert.Equal(SystemHistoryMotionKind.None, SystemMotionMath.Classify(null, Array.Empty<double>(), 5));
        Assert.Equal(SystemHistoryMotionKind.Snap, SystemMotionMath.Classify(full, Array.Empty<double>(), 5));
        // a changed value inside a growing window is not an append.
        Assert.Equal(SystemHistoryMotionKind.Snap, SystemMotionMath.Classify(new[] { 10.0, 20.0 }, new[] { 10.0, 25.0, 30.0 }, 5));
    }

    [Fact]
    public void GraphMotion_FullWindow_SlidesByFractionalOffset_ThenSettlesExactlyOnTarget()
    {
        var motion = new SystemGraphMotion(5);
        motion.SetTarget(new[] { 10.0, 20.0, 30.0, 40.0, 50.0 }, animate: false);
        Assert.Equal(SystemHistoryMotionKind.Snap, motion.Kind);
        Assert.False(motion.IsAnimating);
        motion.SetTarget(new[] { 20.0, 30.0, 40.0, 50.0, 60.0 }, animate: true);
        Assert.Equal(SystemHistoryMotionKind.Slide, motion.Kind);
        Assert.True(motion.IsAnimating);
        Assert.Equal(new[] { 10.0, 20.0, 30.0, 40.0, 50.0, 60.0 }, motion.FrameValues); // old window + incoming sample
        Assert.Equal(new[] { 20.0, 30.0, 40.0, 50.0, 60.0 }, motion.Target);
        Assert.Equal(0.0, motion.Phase, 10);
        Assert.True(motion.Advance(SystemMotionMath.DurationSeconds / 2.0));
        Assert.InRange(motion.Progress, 0.49, 0.51);
        Assert.InRange(motion.Phase, 0.49, 0.51); // symmetric ease at the midpoint
        Assert.Equal(SystemHistoryMotionKind.Slide, motion.Kind);
        Assert.False(motion.Advance(1.0));
        Assert.Equal(SystemHistoryMotionKind.None, motion.Kind);
        Assert.Equal(new[] { 20.0, 30.0, 40.0, 50.0, 60.0 }, motion.FrameValues);
        Assert.Equal(motion.Target, motion.FrameValues);
        Assert.True(motion.Phase >= 1.0);
    }

    [Fact]
    public void GraphMotion_GrowingWindow_RisesNewestPointFromPreviousValue()
    {
        var motion = new SystemGraphMotion(5);
        motion.SetTarget(new[] { 10.0, 20.0 }, animate: false);
        motion.SetTarget(new[] { 10.0, 20.0, 60.0 }, animate: true);
        Assert.Equal(SystemHistoryMotionKind.Rise, motion.Kind);
        Assert.Equal(new[] { 10.0, 20.0, 20.0 }, motion.FrameValues); // newest starts at the previous sample's height
        motion.Advance(0.18);
        Assert.True(motion.FrameValues[2] > 20.0 && motion.FrameValues[2] < 60.0);
        Assert.Equal(10.0, motion.FrameValues[0]);
        Assert.Equal(20.0, motion.FrameValues[1]);
        motion.Advance(1.0);
        Assert.Equal(new[] { 10.0, 20.0, 60.0 }, motion.FrameValues);
        Assert.False(motion.IsAnimating);
    }

    [Fact]
    public void GraphMotion_SnapAndReset_NeverLeaveIntermediateFrame()
    {
        var motion = new SystemGraphMotion(5);
        motion.SetTarget(new[] { 10.0, 20.0, 30.0 }, animate: true);
        Assert.Equal(SystemHistoryMotionKind.Snap, motion.Kind); // no previous target -> instant
        motion.SetTarget(new[] { 90.0, 80.0, 70.0 }, animate: true); // replacement -> instant
        Assert.False(motion.IsAnimating);
        Assert.Equal(new[] { 90.0, 80.0, 70.0 }, motion.FrameValues);
        motion.SetTarget(new[] { 1.0, 2.0, 3.0 }, animate: true); // another replacement
        Assert.False(motion.IsAnimating);
        motion.SetTarget(new[] { 1.0, 2.0, 3.0, 4.0 }, animate: true); // now an append
        Assert.True(motion.IsAnimating);
        motion.Snap();
        Assert.False(motion.IsAnimating);
        Assert.Equal(new[] { 1.0, 2.0, 3.0, 4.0 }, motion.FrameValues);
    }

    [Fact]
    public void SparklineMotion_FullHistory_Slides_AndGrowingHistory_Rises()
    {
        var motion = new SystemSparklineMotion();
        motion.SetTarget(new[] { 1.0, 2.0 }, animate: true); // initial history is instant
        Assert.False(motion.IsAnimating);
        motion.SetTarget(new[] { 1.0, 2.0, 3.0 }, animate: true);
        Assert.Equal(SystemHistoryMotionKind.Rise, motion.Kind);
        Assert.Equal(2, motion.OldCount);
        Assert.Equal(new[] { 1.0, 2.0, 2.0 }, motion.FrameValues);
        motion.Advance(1.0);
        Assert.Equal(new[] { 1.0, 2.0, 3.0 }, motion.FrameValues);
        // grow the history to its full 5-sample window, then append once more -> slide.
        for (var i = 4; i <= 5; i++) { motion.SetTarget(Enumerable.Range(1, i).Select(x => (double)x).ToArray(), animate: true); motion.Advance(1.0); }
        Assert.Equal(SystemHistoryMotionKind.None, motion.Kind);
        motion.SetTarget(new[] { 2.0, 3.0, 4.0, 5.0, 6.0 }, animate: true);
        Assert.Equal(SystemHistoryMotionKind.Slide, motion.Kind);
        Assert.Equal(new[] { 1.0, 2.0, 3.0, 4.0, 5.0, 6.0 }, motion.FrameValues);
        Assert.Equal(5, motion.Target.Count);
        Assert.True(motion.IsAnimating);
        motion.Snap();
        Assert.Equal(new[] { 2.0, 3.0, 4.0, 5.0, 6.0 }, motion.FrameValues);
        Assert.False(motion.IsAnimating);
    }

    [Fact]
    public void SparklineMotion_DisabledAnimationSnaps_AndIdenticalHistoryIsNone()
    {
        var motion = new SystemSparklineMotion();
        motion.SetTarget(new[] { 1.0, 2.0 }, animate: false);
        motion.SetTarget(new[] { 1.0, 2.0, 3.0 }, animate: false);
        Assert.False(motion.IsAnimating);
        Assert.Equal(new[] { 1.0, 2.0, 3.0 }, motion.FrameValues);
        motion.SetTarget(new[] { 1.0, 2.0, 3.0 }, animate: true);
        Assert.Equal(SystemHistoryMotionKind.None, motion.Kind);
        Assert.False(motion.IsAnimating);
    }

    [Fact]
    public void Duration_StaysInsideTheRequestedEaseWindow()
    {
        Assert.InRange(SystemMotionMath.DurationSeconds, 0.25, 0.40);
    }
}
