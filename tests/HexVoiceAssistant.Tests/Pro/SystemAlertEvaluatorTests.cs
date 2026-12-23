using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests.Pro;

/// <summary>
/// Deterministic coverage of the alert state machine: threshold direction, cooldown re-alerts, the 5-point
/// recovery band, re-arming, disabled resets, settings changes, and independent per-kind state. No clock or
/// machine access: timestamps come from the sample.
/// </summary>
public sealed class SystemAlertEvaluatorTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
    private static readonly SystemAlertSettings On = TestAlerts.Enabled();

    private static SystemAlertSample Sample(double cpu = 50, double memory = 50, double disk = 50, int seconds = 0) =>
        new(cpu, memory, disk, T0.AddSeconds(seconds));

    [Fact]
    public void FirstCpuBreach_FiresOneEventWithValueThresholdMessageAndTimestamp()
    {
        var evaluator = new SystemAlertEvaluator();

        var alert = Assert.Single(evaluator.Evaluate(On, Sample(cpu: 93, seconds: 10)));

        Assert.Equal(ProAlertKind.Cpu, alert.Kind);
        Assert.Equal("cpu", alert.KindKey);
        Assert.Equal("High CPU usage", alert.Title);
        Assert.Equal(93, alert.CurrentValue);
        Assert.Equal(90, alert.Threshold);
        Assert.Equal(T0.AddSeconds(10), alert.Timestamp);
        Assert.Contains("93%", alert.Message);
        Assert.Contains("90%", alert.Message);
    }

    [Fact]
    public void ThresholdComparison_IsAtOrAboveForCpuAndMemory_AndAtOrBelowForDisk()
    {
        Assert.Single(new SystemAlertEvaluator().Evaluate(On, Sample(cpu: 90)));
        Assert.Empty(new SystemAlertEvaluator().Evaluate(On, Sample(cpu: 89.9)));
        Assert.Single(new SystemAlertEvaluator().Evaluate(On, Sample(memory: 90)));
        Assert.Empty(new SystemAlertEvaluator().Evaluate(On, Sample(memory: 89.9)));
        Assert.Single(new SystemAlertEvaluator().Evaluate(On, Sample(disk: 10)));
        Assert.Empty(new SystemAlertEvaluator().Evaluate(On, Sample(disk: 10.1)));
        Assert.Single(new SystemAlertEvaluator().Evaluate(On, Sample(disk: 0)));
    }

    [Fact]
    public void SustainedBreach_IsSuppressedBetweenCooldowns_AndReAlertsAtTheExactBoundary()
    {
        var evaluator = new SystemAlertEvaluator();

        var first = Assert.Single(evaluator.Evaluate(On, Sample(cpu: 95, seconds: 0)));
        Assert.Equal(T0, first.Timestamp);
        Assert.Empty(evaluator.Evaluate(On, Sample(cpu: 95, seconds: 1)));
        Assert.Empty(evaluator.Evaluate(On, Sample(cpu: 96, seconds: 899)));

        var second = Assert.Single(evaluator.Evaluate(On, Sample(cpu: 96, seconds: 900))); // 15 minutes exactly
        Assert.Equal(96, second.CurrentValue);
        Assert.Equal(T0.AddSeconds(900), second.Timestamp);
        Assert.Empty(evaluator.Evaluate(On, Sample(cpu: 97, seconds: 901)));
        Assert.Empty(evaluator.Evaluate(On, Sample(cpu: 97, seconds: 1799)));

        var third = Assert.Single(evaluator.Evaluate(On, Sample(cpu: 99, seconds: 1800)));
        Assert.Equal(99, third.CurrentValue);
    }

    [Fact]
    public void RecoveredThenNewBreach_FiresImmediately_BeforeTheOldCooldownHasElapsed()
    {
        var evaluator = new SystemAlertEvaluator();

        Assert.Single(evaluator.Evaluate(On, Sample(cpu: 95, seconds: 0)));
        Assert.Empty(evaluator.Evaluate(On, Sample(cpu: 84, seconds: 60))); // 5+ points below the 90 threshold: re-armed
        var fresh = Assert.Single(evaluator.Evaluate(On, Sample(cpu: 92, seconds: 120)));
        Assert.Equal(92, fresh.CurrentValue);
    }

    [Fact]
    public void ReadingInsideTheHysteresisBand_DoesNotReArm_AndReAlertsOnlyAfterTheCooldown()
    {
        var evaluator = new SystemAlertEvaluator();

        Assert.Single(evaluator.Evaluate(On, Sample(cpu: 95, seconds: 0)));
        Assert.Empty(evaluator.Evaluate(On, Sample(cpu: 88, seconds: 60))); // below threshold, but inside 85-90 band: still latched
        Assert.Empty(evaluator.Evaluate(On, Sample(cpu: 91, seconds: 120))); // wobble back: latched and cooldown not elapsed
        Assert.Empty(evaluator.Evaluate(On, Sample(cpu: 89, seconds: 899)));

        var reAlert = Assert.Single(evaluator.Evaluate(On, Sample(cpu: 91, seconds: 900)));
        Assert.Equal(91, reAlert.CurrentValue);
        Assert.Equal(T0.AddSeconds(900), reAlert.Timestamp);
    }

    [Fact]
    public void HysteresisBoundary_ReArmsAtFivePointsBelow_ButNotAtFour()
    {
        var atBoundary = new SystemAlertEvaluator();
        Assert.Single(atBoundary.Evaluate(On, Sample(cpu: 95, seconds: 0)));
        Assert.Empty(atBoundary.Evaluate(On, Sample(cpu: 85, seconds: 1))); // exactly 5 points below: re-armed
        Assert.Single(atBoundary.Evaluate(On, Sample(cpu: 90, seconds: 2))); // new episode fires immediately

        var insideBand = new SystemAlertEvaluator();
        Assert.Single(insideBand.Evaluate(On, Sample(cpu: 95, seconds: 0)));
        Assert.Empty(insideBand.Evaluate(On, Sample(cpu: 86, seconds: 1))); // only 4 points below: still latched
        Assert.Empty(insideBand.Evaluate(On, Sample(cpu: 91, seconds: 2))); // so the old cooldown still suppresses
    }

    [Fact]
    public void Disk_UsesFreeSpaceDirection_WithItsOwnFivePointRecoveryBand()
    {
        var evaluator = new SystemAlertEvaluator();

        var low = Assert.Single(evaluator.Evaluate(On, Sample(disk: 8, seconds: 0)));
        Assert.Equal(ProAlertKind.Disk, low.Kind);
        Assert.Equal("disk", low.KindKey);
        Assert.Contains("8%", low.Message);
        Assert.Contains("10%", low.Message);

        Assert.Empty(evaluator.Evaluate(On, Sample(disk: 14, seconds: 60))); // inside 10-15 band: still latched
        Assert.Empty(evaluator.Evaluate(On, Sample(disk: 9, seconds: 120))); // back below threshold, cooldown not elapsed
        Assert.Empty(evaluator.Evaluate(On, Sample(disk: 15, seconds: 900))); // recovered (15 = threshold + 5): re-armed
        var fresh = Assert.Single(evaluator.Evaluate(On, Sample(disk: 10, seconds: 901))); // new breach at the threshold
        Assert.Equal(10, fresh.CurrentValue);
    }

    [Fact]
    public void Disabled_ReturnsNothing_AndResetsLatchedAndCooldownState()
    {
        var evaluator = new SystemAlertEvaluator();
        var off = On with { Enabled = false };

        Assert.Single(evaluator.Evaluate(On, Sample(cpu: 95, seconds: 0)));
        Assert.Empty(evaluator.Evaluate(off, Sample(cpu: 95, seconds: 1)));
        Assert.Empty(evaluator.Evaluate(off, Sample(cpu: 95, seconds: 2)));
        var afterReenable = Assert.Single(evaluator.Evaluate(On, Sample(cpu: 95, seconds: 3)));
        Assert.Equal(95, afterReenable.CurrentValue);
    }

    [Fact]
    public void MultipleKinds_FireTogetherInOrder_AndKeepIndependentLatchAndCooldownState()
    {
        var evaluator = new SystemAlertEvaluator();

        var all = evaluator.Evaluate(On, Sample(cpu: 95, memory: 92, disk: 5, seconds: 0));
        Assert.Equal(new[] { ProAlertKind.Cpu, ProAlertKind.Memory, ProAlertKind.Disk }, all.Select(a => a.Kind));
        Assert.Equal(new[] { 95.0, 92.0, 5.0 }, all.Select(a => a.CurrentValue));
        Assert.Equal(new[] { 90, 90, 10 }, all.Select(a => a.Threshold));
        Assert.Equal(new[] { "High CPU usage", "High memory usage", "Low disk space" }, all.Select(a => a.Title));
        Assert.All(all, alert => Assert.Equal(T0, alert.Timestamp));

        // CPU is in the hysteresis band (88), memory and disk remain breached: nothing re-fires inside the cooldown.
        Assert.Empty(evaluator.Evaluate(On, Sample(cpu: 88, memory: 92, disk: 5, seconds: 60)));
        Assert.Empty(evaluator.Evaluate(On, Sample(cpu: 95, memory: 92, disk: 5, seconds: 120)));

        // At the cooldown boundary every still-breached kind re-alerts, once each.
        var reAlerts = evaluator.Evaluate(On, Sample(cpu: 95, memory: 92, disk: 5, seconds: 900));
        Assert.Equal(new[] { ProAlertKind.Cpu, ProAlertKind.Memory, ProAlertKind.Disk }, reAlerts.Select(a => a.Kind));

        // CPU stays latched; memory and disk recover beyond their bands and re-arm, so their next breach is immediate.
        Assert.Empty(evaluator.Evaluate(On, Sample(cpu: 95, memory: 70, disk: 20, seconds: 960)));
        var next = evaluator.Evaluate(On, Sample(cpu: 95, memory: 90, disk: 10, seconds: 961));
        Assert.Equal(new[] { ProAlertKind.Memory, ProAlertKind.Disk }, next.Select(a => a.Kind));
    }

    [Fact]
    public void ChangedSettings_ResetState_AndApplyTheNewThresholdsImmediately()
    {
        var evaluator = new SystemAlertEvaluator();
        Assert.Single(evaluator.Evaluate(On, Sample(cpu: 95, seconds: 0)));

        var stricter = On with { CpuPercent = 50 };
        var alert = Assert.Single(evaluator.Evaluate(stricter, Sample(cpu: 60, seconds: 1)));

        Assert.Equal(50, alert.Threshold);
        Assert.Contains("50%", alert.Message);
    }

    [Fact]
    public void Reset_ClearsLatchAndCooldownState_SoTheNextBreachFiresImmediately()
    {
        var evaluator = new SystemAlertEvaluator();
        Assert.Single(evaluator.Evaluate(On, Sample(cpu: 95, seconds: 0)));

        evaluator.Reset();

        var alert = Assert.Single(evaluator.Evaluate(On, Sample(cpu: 95, seconds: 1)));
        Assert.Equal(95, alert.CurrentValue);
    }

    [Fact]
    public void Evaluate_RejectsNullAndOutOfRangeSettings()
    {
        var evaluator = new SystemAlertEvaluator();

        Assert.Throws<ArgumentNullException>(() => evaluator.Evaluate(null!, Sample(cpu: 95)));
        Assert.Throws<ArgumentException>(() => evaluator.Evaluate(On with { CpuPercent = 0 }, Sample(cpu: 95)));
        Assert.Throws<ArgumentException>(() => evaluator.Evaluate(On with { CooldownMinutes = 0 }, Sample(cpu: 95)));
    }
}
