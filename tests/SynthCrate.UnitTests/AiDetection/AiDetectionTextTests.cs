using FluentAssertions;
using SynthCrate.Application.AiDetection;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.AiDetection;

namespace SynthCrate.UnitTests.AiDetection;

/// <summary>AI detection P3.1: every public-state branch, the verdict wording and the backlog arithmetic.</summary>
public class AiDetectionTextTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);
    private static readonly AiDetectionOptions Options = new();

    private static TrackAiScan Scan(decimal? confidence = 92, int aiWindows = 9, int windows = 12, decimal? duration = 200, decimal? analyzed = null,
        AiScanPrediction? prediction = AiScanPrediction.PureAi, decimal? vocals = 88.6m, decimal? instrumental = null)
    {
        TrackAiScan scan = new(Guid.NewGuid(), AiScanTrigger.Upload, "ShLabs", Now);
        scan.Start(Now);
        List<AiDetectionWindow> w = Enumerable.Range(0, windows).Select(i => new AiDetectionWindow(i * 10, i < aiWindows ? 90 : 10, 5)).ToList();
        scan.Complete(new AiDetectionResult("v4.3", "full", duration, analyzed, 97, confidence, prediction, "Suno", vocals, instrumental, w, "{}"), 50, Now);
        return scan;
    }

    [Fact]
    public void NoCompletedScan_IsNotScanned_WithNoNumbers()
    {
        PublicAiDetectionResponse r = AiDetectionText.ToPublic(null, null, Options);
        r.State.Should().Be(AiDetectionStates.NotScanned);
        r.AiInvolvementPercent.Should().BeNull();
        r.ScannedAt.Should().BeNull();

        TrackAiScan pending = new(Guid.NewGuid(), AiScanTrigger.Upload, "ShLabs", Now);
        AiDetectionText.ToPublic(pending, null, Options).State.Should().Be(AiDetectionStates.NotScanned);
    }

    [Fact]
    public void AHiddenScore_IsHidden_WithNoNumbersAtAll()
    {
        PublicAiDetectionResponse r = AiDetectionText.ToPublic(Scan(), "Under review after a dispute", Options);
        r.Should().Be(new PublicAiDetectionResponse(AiDetectionStates.Hidden, null, null, null, null, null, false, null, null, null));
    }

    [Theory]
    [InlineData(59.99)]
    [InlineData(null)]
    public void LowOrMissingConfidence_IsInconclusive_WithNoNumbers(double? confidence)
    {
        PublicAiDetectionResponse r = AiDetectionText.ToPublic(Scan(confidence: (decimal?)confidence), null, Options);
        r.State.Should().Be(AiDetectionStates.Inconclusive);
        r.AiInvolvementPercent.Should().BeNull();
        r.Verdict.Should().BeNull();
        r.VocalsAiPercent.Should().BeNull();
        r.ScannedAt.Should().Be(Now);
    }

    [Fact]
    public void NoWindows_IsInconclusive()
    {
        AiDetectionText.ToPublic(Scan(windows: 0, aiWindows: 0), null, Options).State.Should().Be(AiDetectionStates.Inconclusive);
    }

    [Fact]
    public void AConfidentScan_IsScored_WithTheInvolvementVerdictGeneratorAndStems()
    {
        PublicAiDetectionResponse r = AiDetectionText.ToPublic(Scan(confidence: 60), null, Options);
        r.State.Should().Be(AiDetectionStates.Scored);
        r.AiInvolvementPercent.Should().Be(75);
        r.Verdict.Should().Be("Fully AI-generated");
        r.LikelyGenerator.Should().Be("Suno");
        r.VocalsAiPercent.Should().Be(89);
        r.InstrumentalAiPercent.Should().BeNull();
        r.PartialAnalysis.Should().BeFalse();
        r.AnalyzedSeconds.Should().BeNull();
        r.ScannedAt.Should().Be(Now);
        r.DetectorVersion.Should().Be("v4.3");
    }

    [Fact]
    public void ALongTrack_IsMarkedAsPartlyAnalysed_WithTheAnalysedLength()
    {
        PublicAiDetectionResponse r = AiDetectionText.ToPublic(Scan(duration: 412.5m, analyzed: 300), null, Options);
        r.PartialAnalysis.Should().BeTrue();
        r.AnalyzedSeconds.Should().Be(300);
    }

    [Theory]
    [InlineData(AiScanPrediction.HumanMade, "Human-made")]
    [InlineData(AiScanPrediction.PureAi, "Fully AI-generated")]
    [InlineData(AiScanPrediction.ProcessedAi, "AI-generated, processed")]
    [InlineData(null, null)]
    public void Verdicts_UseThePublicWording(AiScanPrediction? prediction, string? wording) =>
        AiDetectionText.Verdict(prediction).Should().Be(wording);

    // ── PD67: what a listener sees when the detector says human-made ─────────────

    private static readonly PublicAiDetectionResponse Empty = new("x", null, null, null, null, null, false, null, null, null);

    [Theory]
    [InlineData(AiScanPrediction.HumanMade)]
    [InlineData(AiScanPrediction.PureAi)]
    public void AnOpenHumanFlag_IsUnderReview_WithNoNumbersAndNoVerdict_WhateverTheLatestScanSays(AiScanPrediction prediction)
    {
        PublicAiDetectionResponse r = AiDetectionText.ForListener(Scan(prediction: prediction), null, HumanScanReview.Open, Options);
        r.Should().Be(Empty with { State = AiDetectionStates.UnderReview });
    }

    [Fact]
    public void AResolvedHumanFlag_WithAHumanLatestScan_IsReviewed_WithNoNumbersAndNoVerdict()
    {
        PublicAiDetectionResponse r = AiDetectionText.ForListener(Scan(prediction: AiScanPrediction.HumanMade), null, HumanScanReview.Resolved, Options);
        r.Should().Be(Empty with { State = AiDetectionStates.Reviewed });
    }

    [Fact]
    public void AResolvedHumanFlag_WithAnAiLatestScan_ShowsTheScoreAsToday()
    {
        PublicAiDetectionResponse r = AiDetectionText.ForListener(Scan(prediction: AiScanPrediction.ProcessedAi), null, HumanScanReview.Resolved, Options);
        r.State.Should().Be(AiDetectionStates.Scored);
        r.AiInvolvementPercent.Should().Be(75);
        r.Verdict.Should().Be("AI-generated, processed");
    }

    [Fact]
    public void AHumanScanWithNoFlag_KeepsTheScore_ButNeverTheHumanMadeVerdict()
    {
        PublicAiDetectionResponse r = AiDetectionText.ForListener(Scan(prediction: AiScanPrediction.HumanMade), null, HumanScanReview.None, Options);
        r.State.Should().Be(AiDetectionStates.Scored);
        r.AiInvolvementPercent.Should().Be(75);
        r.LikelyGenerator.Should().Be("Suno");
        r.Verdict.Should().BeNull();
    }

    [Fact]
    public void NotScannedAndHidden_ComeFirst_EvenWithAnOpenFlag()
    {
        AiDetectionText.ForListener(null, null, HumanScanReview.Open, Options).State.Should().Be(AiDetectionStates.NotScanned);
        AiDetectionText.ForListener(Scan(prediction: AiScanPrediction.HumanMade), "Disputed", HumanScanReview.Open, Options)
            .Should().Be(Empty with { State = AiDetectionStates.Hidden });
    }

    [Theory]
    [InlineData(HumanScanReview.None)]
    [InlineData(HumanScanReview.Open)]
    [InlineData(HumanScanReview.Resolved)]
    public void TheListenerNeverGetsHumanMade_InAnyState(HumanScanReview review)
    {
        foreach (decimal? confidence in new decimal?[] { 30, 60, 95, null })
            AiDetectionText.ForListener(Scan(confidence: confidence, prediction: AiScanPrediction.HumanMade), null, review, Options)
                .Verdict.Should().NotBe("Human-made");
    }

    [Fact]
    public void TheCreatorsView_KeepsTheFullFigures_IncludingTheHumanMadeVerdict()
    {
        AiDetectionText.ToPublic(Scan(prediction: AiScanPrediction.HumanMade), null, Options).Verdict.Should().Be("Human-made");
    }

    [Fact]
    public void TheBacklog_FitsWhenTheDailyAndMonthlyNeedAreWithinTheLimits()
    {
        // 9,000 tracks / 30 days = 300 a day, + 50 uploads = 350 ≤ 500; monthly 9,000 + 1,500 = 10,500 > 10,000.
        AiDetectionText.Backlog(9_000, 30, 50, 500, 10_000).Fits.Should().BeFalse("the monthly limit is exceeded");
        AiDetectionText.Backlog(9_000, 30, 10, 500, 10_000).Fits.Should().BeTrue();
        AiDetectionText.Backlog(20_000, 30, 0, 500, 100_000).Fits.Should().BeFalse("667 a day is over the daily limit");
    }

    [Fact]
    public void TheFullRescanTime_IsTheTracksOverTheSpareDailyCapacity()
    {
        AiDetectionText.Backlog(20_000, 30, 100, 500, 100_000).FullRescanDays.Should().Be(50);
        AiDetectionText.Backlog(10, 30, 600, 500, 100_000).FullRescanDays.Should().BeNull("uploads alone use the whole limit");
    }
}
