using FluentAssertions;
using Microsoft.Extensions.Options;
using SynthCrate.Application.AudioCost;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.UnitTests.AudioCost;

/// <summary>Risk-areas P7.2: the cost model against hand-computed fixtures (formulas in docs/specs/audio-cost-model.md).</summary>
public class AudioCostEstimatorTests
{
    private static readonly AudioCostRates R2 = new();

    // 1,000 tracks × 50 MB originals; renditions 128 + 320 kbps over 200 s = 3.2 + 8.0 = 11.2 MB per track.
    private static AudioCostScenario Base(long plays = 1_000_000, decimal cacheHit = 0m, int segmentSeconds = 0, decimal ia = 0m) =>
        new(1_000, 50m, [128, 320], 200m, plays, 0.5m, cacheHit, segmentSeconds, ia, 100, 0m, 0.1m);

    private static AudioCostLineResponse Line(AudioCostEstimateResponse e, string item) => e.Lines.Single(l => l.Item == item);

    [Fact]
    public void TheBaseFixture_MatchesTheHandComputedFigures()
    {
        AudioCostEstimateResponse e = AudioCostEstimator.Estimate(Base(), R2);

        // Standard: 50 GB originals + 11.2 GB renditions = 61.2 GB; 10 GB free → 51.2 × $0.015 = $0.768.
        Line(e, "Standard storage").Should().BeEquivalentTo(new { Quantity = 61.2m, BillableQuantity = 51.2m, CostUsd = 0.768m });
        // Class A: 100 new tracks × (1 + 2 renditions) = 300, inside the 1M free.
        Line(e, "Class A operations").Should().BeEquivalentTo(new { Quantity = 300m, BillableQuantity = 0m, CostUsd = 0m });
        // Class B: 1M plays × 1 read × (1 − 0) = 1M, inside the 10M free.
        Line(e, "Class B operations").Should().BeEquivalentTo(new { Quantity = 1_000_000m, BillableQuantity = 0m, CostUsd = 0m });
        // Egress: 1M × 0.5 × 3.2 MB = 1,600 GB, free on R2.
        Line(e, "Egress").Should().BeEquivalentTo(new { Quantity = 1_600m, CostUsd = 0m });
        e.TotalUsd.Should().Be(0.768m);
        // 100 tracks × 200/60 min × 2 renditions × 0.1 = 66.67 minutes (an assumption).
        e.TranscodingMinutes.Should().Be(66.67m);
        e.TranscodingNote.Should().Contain("Measure in staging");
        e.Inputs["renditionMbPerTrack"].Should().Be(11.2m);
        e.Inputs["monthlyPlays"].Should().Be(1_000_000m);
    }

    [Fact]
    public void ReadsAboveTheFreeTier_AreBilled()
    {
        AudioCostEstimateResponse e = AudioCostEstimator.Estimate(Base(plays: 20_000_000), R2);
        // 20M reads − 10M free = 10M × $0.36 per million = $3.60.
        Line(e, "Class B operations").Should().BeEquivalentTo(new { BillableQuantity = 10_000_000m, CostUsd = 3.6m });
        e.TotalUsd.Should().Be(0.768m + 3.6m);
    }

    [Fact]
    public void AFullCacheHit_RemovesReadsAndEgress_AndZeroPlaysCostNothingToServe()
    {
        AudioCostEstimateResponse cached = AudioCostEstimator.Estimate(Base(plays: 50_000_000, cacheHit: 1m), R2);
        Line(cached, "Class B operations").Quantity.Should().Be(0m);
        Line(cached, "Egress").Quantity.Should().Be(0m);

        AudioCostEstimateResponse idle = AudioCostEstimator.Estimate(Base(plays: 0), R2);
        Line(idle, "Class B operations").Quantity.Should().Be(0m);
        Line(idle, "Egress").Quantity.Should().Be(0m);
        idle.TotalUsd.Should().Be(0.768m);
    }

    [Fact]
    public void SegmentedDelivery_MultipliesReadsPerPlay()
    {
        // 200 s × 0.5 listened = 100 s over 10 s segments = 10 reads per play; 2M plays → 20M reads, 10M billable.
        AudioCostEstimateResponse e = AudioCostEstimator.Estimate(Base(plays: 2_000_000, segmentSeconds: 10), R2);
        e.Inputs["segmentsPerPlay"].Should().Be(10m);
        Line(e, "Class B operations").Should().BeEquivalentTo(new { Quantity = 20_000_000m, CostUsd = 3.6m });
    }

    [Fact]
    public void MovingOriginalsToInfrequentAccess_ShiftsStorage()
    {
        AudioCostEstimateResponse e = AudioCostEstimator.Estimate(Base(ia: 1m), R2);
        Line(e, "Infrequent Access storage").Should().BeEquivalentTo(new { Quantity = 50m, CostUsd = 0.5m });
        // Only renditions stay in Standard: 11.2 GB − 10 free = 1.2 × $0.015 = $0.018.
        Line(e, "Standard storage").Should().BeEquivalentTo(new { Quantity = 11.2m, CostUsd = 0.018m });
    }

    [Fact]
    public async Task RatesComeFromConfiguration_NotCode()
    {
        AudioCostOptions options = new() { Rates = new AudioCostRates { EgressUsdPerGb = 0.05m, StorageUsdPerGbMonth = 0.02m, RatesVerifiedOn = "2027-01-01" } };
        AudioCostEstimateResponse e = await new GetAudioCostEstimateHandler(Options.Create(options)).Handle(new GetAudioCostEstimateQuery(Base()), default);
        Line(e, "Egress").CostUsd.Should().Be(80m);          // 1,600 GB × $0.05
        Line(e, "Standard storage").CostUsd.Should().Be(1.024m); // 51.2 × $0.02
        e.Rates.RatesVerifiedOn.Should().Be("2027-01-01");
    }

    [Fact]
    public void TheDefaultRateCard_IsR2sPublishedPricing_WithItsSource()
    {
        R2.StorageUsdPerGbMonth.Should().Be(0.015m);
        R2.InfrequentAccessUsdPerGbMonth.Should().Be(0.01m);
        R2.ClassAUsdPerMillion.Should().Be(4.50m);
        R2.ClassBUsdPerMillion.Should().Be(0.36m);
        R2.EgressUsdPerGb.Should().Be(0m);
        (R2.FreeStorageGbMonth, R2.FreeClassA, R2.FreeClassB).Should().Be((10m, 1_000_000L, 10_000_000L));
        R2.RatesSource.Should().Be("https://developers.cloudflare.com/r2/pricing");
    }

    [Fact]
    public void MonthToDate_ProratesStorage_AndBillsOnlyAboveFreeTiers()
    {
        AudioCostOptions o = new();
        // 20 GB stored, day 15 of a 30-day month: (20 − 10) × $0.015 × 15/30 = $0.075; no plays, no uploads.
        AudioCostEstimator.MonthToDate(20_000_000_000, 0, 0, o, new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc)).Should().Be(0.075m);
        AudioCostEstimator.MonthToDate(0, 0, 0, o, new DateTime(2026, 11, 15, 0, 0, 0, DateTimeKind.Utc)).Should().Be(0m);
    }

    [Fact]
    public void TheValidator_RejectsOutOfRangeInputs()
    {
        GetAudioCostEstimateValidator v = new();
        v.Validate(new GetAudioCostEstimateQuery(Base() with { AverageListenFraction = 1.5m })).IsValid.Should().BeFalse();
        v.Validate(new GetAudioCostEstimateQuery(Base() with { RenditionKbps = [0] })).IsValid.Should().BeFalse();
        v.Validate(new GetAudioCostEstimateQuery(Base())).IsValid.Should().BeTrue();
    }
}
