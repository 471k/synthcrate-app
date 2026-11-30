using FluentAssertions;
using SynthCrate.Application.AiDetection;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Moderation;
using SynthCrate.Domain.Provenance;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.AiDetection;

/// <summary>AI detection P2: the requester's one-open-scan rule, the mismatch flag rules and the retry backoff.</summary>
public class AiScanRulesTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);
    private static readonly AiDetectionOptions Options = new();

    private static TrackAiScan Completed(AiScanPrediction prediction, decimal confidence, decimal? vocals)
    {
        TrackAiScan scan = new(Guid.NewGuid(), AiScanTrigger.Upload, "ShLabs", Now);
        scan.Start(Now);
        scan.Complete(new AiDetectionResult("v4.3", "full", 120, null, 50, confidence, prediction, null, vocals, null,
            [new AiDetectionWindow(0, 90, 80)], "{}"), 50, Now);
        return scan;
    }

    // ── Requester ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheRequester_KeepsOneOpenScanPerTrack_AndAddsANewOneOnceTheLastIsDone()
    {
        FakeDbContext db = FakeDbContext.Create();
        AiScanRequester requester = new(db);
        Guid track = Guid.NewGuid();

        TrackAiScan first = await requester.RequestAsync(track, AiScanTrigger.Upload, Now, default);
        TrackAiScan again = await requester.RequestAsync(track, AiScanTrigger.Rescan, Now, default);
        again.Should().BeSameAs(first, "an unsaved request in the same unit of work counts as open");
        await db.SaveChangesAsync();

        (await requester.RequestAsync(track, AiScanTrigger.AdminRequest, Now, default)).Id.Should().Be(first.Id);
        db.TrackAiScans.Should().ContainSingle();

        first.Start(Now);
        first.FailPermanent(AiScanFailureCodes.UnusableAudio, Now);
        await db.SaveChangesAsync();
        TrackAiScan next = await requester.RequestAsync(track, AiScanTrigger.AdminRequest, Now, default);
        next.Id.Should().NotBe(first.Id);
        next.Priority.Should().Be(0);
    }

    // ── Flag rules ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(80, true)]     // boundary: the threshold itself flags
    [InlineData(79.99, false)]
    public void AHumanMadeVerdict_AtTheConfidenceThreshold_RaisesAiScanScoresHuman(decimal confidence, bool flags)
    {
        TrackAiScan scan = Completed(AiScanPrediction.HumanMade, confidence, null);
        List<ModerationFlag> raised = AiScanFlagRules.Evaluate(scan, null, [], Options, Now);
        raised.Any(f => f.Type == ModerationFlagType.AiScanScoresHuman).Should().Be(flags);
        if (flags)
        {
            ModerationFlag f = raised.Single();
            f.TargetType.Should().Be(ModerationTargetType.Track);
            f.TargetId.Should().Be(scan.TrackId);
            f.Detail.Should().Contain(scan.Id.ToString()).And.Contain($"{confidence:0.##}% confidence");
        }
    }

    [Fact]
    public void AnAiVerdict_NeverRaisesTheHumanFlag() =>
        AiScanFlagRules.Evaluate(Completed(AiScanPrediction.PureAi, 99, null), null, [], Options, Now).Should().BeEmpty();

    [Theory]
    [InlineData(VocalsMode.HumanVocals, 85, true)]
    [InlineData(VocalsMode.HumanVocals, 84.99, false)]
    [InlineData(VocalsMode.SyntheticVocals, 15, true)]
    [InlineData(VocalsMode.SyntheticVocals, 15.01, false)]
    [InlineData(VocalsMode.Instrumental, 99, false)]
    [InlineData(VocalsMode.MixedVocals, 99, false)]
    public void AVocalsScore_ThatContradictsTheDeclaration_RaisesAiVocalsDeclarationMismatch(VocalsMode declared, decimal vocals, bool flags)
    {
        TrackAiScan scan = Completed(AiScanPrediction.PureAi, 95, vocals);
        List<ModerationFlag> raised = AiScanFlagRules.Evaluate(scan, declared, [], Options, Now);
        raised.Any(f => f.Type == ModerationFlagType.AiVocalsDeclarationMismatch).Should().Be(flags);
        if (flags) raised.Single().Detail.Should().Contain(declared.ToString()).And.Contain(scan.Id.ToString());
    }

    [Fact]
    public void NoVocalsScore_OrNoDeclaration_RaisesNoVocalsFlag()
    {
        AiScanFlagRules.Evaluate(Completed(AiScanPrediction.PureAi, 95, null), VocalsMode.HumanVocals, [], Options, Now).Should().BeEmpty();
        AiScanFlagRules.Evaluate(Completed(AiScanPrediction.PureAi, 95, 99), null, [], Options, Now).Should().BeEmpty();
    }

    [Fact]
    public void AnOpenFlagOfTheSameType_SuppressesANewOne()
    {
        TrackAiScan scan = Completed(AiScanPrediction.HumanMade, 99, 99);
        AiScanFlagRules.Evaluate(scan, VocalsMode.SyntheticVocals, [ModerationFlagType.AiScanScoresHuman], Options, Now)
            .Select(f => f.Type).Should().BeEmpty("human-made is suppressed, and 99% AI vocals match a synthetic declaration");
        AiScanFlagRules.Evaluate(Completed(AiScanPrediction.HumanMade, 99, 99), VocalsMode.HumanVocals,
                [ModerationFlagType.AiVocalsDeclarationMismatch], Options, Now)
            .Select(f => f.Type).Should().Equal(ModerationFlagType.AiScanScoresHuman);
    }

    [Fact]
    public void AScanThatIsNotCompleted_RaisesNothing()
    {
        TrackAiScan pending = new(Guid.NewGuid(), AiScanTrigger.Upload, "ShLabs", Now);
        AiScanFlagRules.Evaluate(pending, VocalsMode.HumanVocals, [], Options, Now).Should().BeEmpty();
    }

    [Fact]
    public void FlagDetail_HoldsIdsAndSystemWordingOnly()
    {
        TrackAiScan scan = Completed(AiScanPrediction.HumanMade, 90, 95);
        foreach (ModerationFlag f in AiScanFlagRules.Evaluate(scan, VocalsMode.HumanVocals, [], Options, Now))
            f.Detail.Should().NotContain("@").And.NotContainAny("http", "Seed", "email");
    }

    // ── Backoff ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    [InlineData(3, 8)]
    public void Backoff_Is2ToTheAttemptsMinutes_WithoutAVendorWait(int attempts, int minutes) =>
        AiDetectionBackoff.NextAttempt(Now, attempts, null).Should().Be(Now.AddMinutes(minutes));

    [Fact]
    public void Backoff_UsesTheVendorsWait_WhenGiven() =>
        AiDetectionBackoff.NextAttempt(Now, 3, TimeSpan.FromSeconds(42)).Should().Be(Now.AddSeconds(42));
}
