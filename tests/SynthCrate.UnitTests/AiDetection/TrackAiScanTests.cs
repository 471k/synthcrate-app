using FluentAssertions;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Exceptions;

namespace SynthCrate.UnitTests.AiDetection;

/// <summary>AI detection P1.1: the scan entity's AD5 computation, state machine and stored-response cap.</summary>
public class TrackAiScanTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);

    private static AiDetectionResult Result(params decimal[] windowScores) => new(
        "v4.3", "full", 200, null, 97.5m, 92m, AiScanPrediction.PureAi, "Suno", 88m, 70m,
        windowScores.Select((ai, i) => new AiDetectionWindow(i * 10, ai, ai / 2)).ToList(), "{\"result\":{}}", 400, 9000);

    private static TrackAiScan Running(AiScanTrigger trigger = AiScanTrigger.Upload)
    {
        TrackAiScan scan = new(Guid.NewGuid(), trigger, "ShLabs", Now);
        scan.Start(Now);
        return scan;
    }

    [Fact]
    public void Complete_ComputesTheShareOfWindowsAtOrAboveTheThreshold_AsAWholePercent()
    {
        TrackAiScan scan = Running();
        // 50 counts (the boundary), 49.99 does not: 2 of 3 windows → 66.67 → 67.
        scan.Complete(Result(50m, 49.99m, 100m), chunkThreshold: 50, Now);

        scan.Status.Should().Be(AiScanStatus.Completed);
        scan.WindowCount.Should().Be(3);
        scan.AiWindowCount.Should().Be(2);
        scan.AiInvolvementPercent.Should().Be(67);
        scan.MeanWindowAiScore.Should().Be(66.66m);
        scan.ChunkThresholdUsed.Should().Be(50);
        scan.ProbabilityAi.Should().Be(97.5m);
        scan.Confidence.Should().Be(92m);
        scan.MostLikelyGenerator.Should().Be("Suno");
        scan.VocalsAiProbability.Should().Be(88m);
        scan.CompletedAt.Should().Be(Now);
    }

    [Fact]
    public void Complete_WithNoWindows_LeavesTheInvolvementNull()
    {
        TrackAiScan scan = Running();
        scan.Complete(Result(), 50, Now);
        scan.WindowCount.Should().Be(0);
        scan.AiInvolvementPercent.Should().BeNull();
        scan.MeanWindowAiScore.Should().BeNull();
    }

    [Theory]
    [InlineData(1, 8, 13)]    // 12.5 rounds away from zero
    [InlineData(1, 3, 33)]
    [InlineData(2, 3, 67)]
    [InlineData(0, 5, 0)]
    [InlineData(5, 5, 100)]
    public void InvolvementPercent_RoundsHalvesAwayFromZero(int ai, int total, int expected) =>
        TrackAiScan.InvolvementPercent(ai, total).Should().Be(expected);

    [Fact]
    public void Start_CountsAnAttempt_AndOnlyFromPending()
    {
        TrackAiScan scan = Running();
        scan.Attempts.Should().Be(1);
        scan.Status.Should().Be(AiScanStatus.Running);
        scan.Invoking(s => s.Start(Now)).Should().Throw<BusinessRuleViolationException>();
    }

    [Fact]
    public void FailRetryable_ReturnsToPending_UntilAttemptsAreUsedUp_ThenFails()
    {
        TrackAiScan scan = Running();
        scan.FailRetryable(AiScanFailureCodes.VendorError, Now.AddMinutes(2), maxAttempts: 2, Now);
        scan.Status.Should().Be(AiScanStatus.Pending);
        scan.NextAttemptAt.Should().Be(Now.AddMinutes(2));

        scan.Start(Now.AddMinutes(2));
        scan.FailRetryable(AiScanFailureCodes.VendorError, Now.AddMinutes(6), maxAttempts: 2, Now.AddMinutes(2));
        scan.Status.Should().Be(AiScanStatus.Failed);
        scan.FailureCode.Should().Be(AiScanFailureCodes.VendorError);
        scan.NextAttemptAt.Should().BeNull();
        scan.CompletedAt.Should().Be(Now.AddMinutes(2));
    }

    [Fact]
    public void IllegalTransitions_Throw()
    {
        TrackAiScan pending = new(Guid.NewGuid(), AiScanTrigger.Rescan, "ShLabs", Now);
        pending.Invoking(s => s.Complete(Result(90m), 50, Now)).Should().Throw<BusinessRuleViolationException>();
        pending.Invoking(s => s.FailPermanent(AiScanFailureCodes.UnusableAudio, Now)).Should().Throw<BusinessRuleViolationException>();
        pending.Invoking(s => s.FailRetryable(AiScanFailureCodes.VendorError, Now, 3, Now)).Should().Throw<BusinessRuleViolationException>();

        TrackAiScan done = Running();
        done.Complete(Result(90m), 50, Now);
        done.Invoking(s => s.Start(Now)).Should().Throw<BusinessRuleViolationException>();
        done.Invoking(s => s.Skip(AiScanFailureCodes.OriginalMissing, Now)).Should().Throw<BusinessRuleViolationException>();
    }

    [Fact]
    public void Skip_WorksFromPendingOrRunning()
    {
        TrackAiScan pending = new(Guid.NewGuid(), AiScanTrigger.Upload, "ShLabs", Now);
        pending.Skip(AiScanFailureCodes.OriginalMissing, Now);
        pending.Status.Should().Be(AiScanStatus.Skipped);

        TrackAiScan running = Running();
        running.Skip(AiScanFailureCodes.OriginalMissing, Now);
        running.Status.Should().Be(AiScanStatus.Skipped);
    }

    [Fact]
    public void RecoverStuck_ReturnsToPending_OrFailsWithTimeoutAtMaxAttempts()
    {
        TrackAiScan scan = Running();
        scan.RecoverStuck(maxAttempts: 3, Now);
        scan.Status.Should().Be(AiScanStatus.Pending);
        scan.FailureCode.Should().Be(AiScanFailureCodes.Timeout);

        TrackAiScan last = Running();
        last.RecoverStuck(maxAttempts: 1, Now);
        last.Status.Should().Be(AiScanStatus.Failed);
    }

    [Theory]
    [InlineData(AiScanTrigger.Upload, 0)]
    [InlineData(AiScanTrigger.AdminRequest, 0)]
    [InlineData(AiScanTrigger.CreatorReviewRequest, 1)]
    [InlineData(AiScanTrigger.Rescan, 2)]
    public void Priority_FollowsTheTrigger(AiScanTrigger trigger, int priority) =>
        new TrackAiScan(Guid.NewGuid(), trigger, "ShLabs", Now).Priority.Should().Be(priority);

    [Fact]
    public void TheStoredResponse_IsCappedAt64KiB_WithAMarker()
    {
        string big = new('x', TrackAiScan.MaxVendorResponseLength + 500);
        string stored = TrackAiScan.TruncateResponse(big)!;
        stored.Length.Should().Be(TrackAiScan.MaxVendorResponseLength);
        stored.Should().EndWith(TrackAiScan.TruncatedMarker);

        TrackAiScan.TruncateResponse("{\"small\":1}").Should().Be("{\"small\":1}");
        TrackAiScan.TruncateResponse(null).Should().BeNull();
    }
}
