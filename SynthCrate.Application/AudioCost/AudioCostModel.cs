using System.Text.Json;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.Application.AudioCost;

/// <summary>
/// Audio cost model settings (configuration section <c>AudioCost</c>, risk-areas P7). Estimates only: Finance decides.
/// The rates are Cloudflare R2's published prices, verified on <see cref="AudioCostRates.RatesVerifiedOn"/>; a different
/// storage or CDN changes these values, nothing in code.
/// </summary>
public class AudioCostOptions
{
    public const string SectionName = "AudioCost";

    public AudioCostRates Rates { get; set; } = new();

    /// <summary>Unset by default (F6): no budget, no alert. Nothing ever pauses uploads or plays.</summary>
    public decimal? MonthlyBudgetUsd { get; set; }

    public int AlertThresholdPercent { get; set; } = 80;

    /// <summary>
    /// Assumed bytes of a full-track streaming rendition (128 kbps × 3.5 min). Kept separate from previews: no full track is
    /// served today (F12), so this feeds no served figure.
    /// </summary>
    public long AverageRenditionBytes { get; set; } = 3_360_000;

    /// <summary>
    /// Bytes of one preview clip (PD140: 120 s at 128 kbps = 1,920,000). Previews are what plays stream today, so the
    /// served estimate and the month-to-date egress use this.
    /// </summary>
    public long AveragePreviewBytes { get; set; } = 1_920_000;

    /// <summary>Share of a preview clip a play listens to, on average (assumption, Finance).</summary>
    public decimal AverageListenFraction { get; set; } = 0.6m;

    /// <summary>No CDN in front of storage yet, so every read reaches it.</summary>
    public decimal AssumedCacheHitRatio { get; set; }

    /// <summary>Writes per upload besides the original in the month-to-date estimate (assumption: the preview, and a future rendition).</summary>
    public int RenditionsPerTrack { get; set; } = 2;
}

public class AudioCostRates
{
    public decimal StorageUsdPerGbMonth { get; set; } = 0.015m;
    public decimal InfrequentAccessUsdPerGbMonth { get; set; } = 0.01m;
    public decimal InfrequentAccessRetrievalUsdPerGb { get; set; } = 0.01m;
    public decimal ClassAUsdPerMillion { get; set; } = 4.50m;
    public decimal ClassBUsdPerMillion { get; set; } = 0.36m;
    public decimal EgressUsdPerGb { get; set; }
    public decimal FreeStorageGbMonth { get; set; } = 10m;
    public long FreeClassA { get; set; } = 1_000_000;
    public long FreeClassB { get; set; } = 10_000_000;
    public string RatesVerifiedOn { get; set; } = "2026-11-24";
    public string RatesSource { get; set; } = "https://developers.cloudflare.com/r2/pricing";

    public AudioCostRateCardResponse ToResponse() =>
        new(StorageUsdPerGbMonth, InfrequentAccessUsdPerGbMonth, InfrequentAccessRetrievalUsdPerGb, ClassAUsdPerMillion,
            ClassBUsdPerMillion, EgressUsdPerGb, FreeStorageGbMonth, FreeClassA, FreeClassB, RatesVerifiedOn, RatesSource);
}

/// <summary>One scenario's inputs (risk-areas P7.2). GB are decimal (1 GB = 1,000 MB), as R2 bills.</summary>
public record AudioCostScenario(
    int TrackCount,
    decimal AverageOriginalMb,
    IReadOnlyList<int> RenditionKbps,
    decimal AverageTrackSeconds,
    long MonthlyPlays,
    decimal AverageListenFraction,
    decimal CacheHitRatio,
    int SegmentSeconds,
    decimal InfrequentAccessShare,
    int NewTracksPerMonth,
    decimal InfrequentAccessRetrievalGb,
    decimal TranscodeRealtimeFactor);

/// <summary>
/// The parameterised monthly cost model (risk-areas P7.2), pure and unit-tested; formulas are in
/// docs/specs/audio-cost-model.md. Egress is free on R2, but every read is a billed Class B operation unless a CDN cache
/// absorbs it, so requests are counted as well as gigabytes. Free tiers are subtracted per line.
/// </summary>
public static class AudioCostEstimator
{
    public const string TranscodingNote = "Assumption: the transcoder's real-time factor is not measured. Measure in staging.";

    public static AudioCostEstimateResponse Estimate(AudioCostScenario s, AudioCostRates r)
    {
        decimal renditionMbPerTrack = s.RenditionKbps.Sum(k => k * s.AverageTrackSeconds / 8m / 1000m);
        decimal streamingMb = s.RenditionKbps.Count > 0 ? s.RenditionKbps[0] * s.AverageTrackSeconds / 8m / 1000m : 0m;
        decimal originalsGb = s.TrackCount * s.AverageOriginalMb / 1000m;
        decimal renditionsGb = s.TrackCount * renditionMbPerTrack / 1000m;
        decimal iaGb = originalsGb * s.InfrequentAccessShare;
        decimal standardGb = originalsGb - iaGb + renditionsGb;

        decimal classA = s.NewTracksPerMonth * (1m + s.RenditionKbps.Count);
        decimal segmentsPerPlay = s.SegmentSeconds > 0
            ? Math.Ceiling(s.AverageTrackSeconds * s.AverageListenFraction / s.SegmentSeconds)
            : 1m;
        decimal originShare = 1m - s.CacheHitRatio;
        decimal classB = s.MonthlyPlays * segmentsPerPlay * originShare;
        decimal egressGb = s.MonthlyPlays * s.AverageListenFraction * streamingMb / 1000m * originShare;

        List<AudioCostLineResponse> lines =
        [
            Line("Standard storage", standardGb, "GB-month", Billable(standardGb, r.FreeStorageGbMonth), r.StorageUsdPerGbMonth,
                "(originals × (1 − IA share) + renditions) GB; first FreeStorageGbMonth free"),
            Line("Infrequent Access storage", iaGb, "GB-month", iaGb, r.InfrequentAccessUsdPerGbMonth,
                "originals × IA share; 30-day minimum storage duration"),
            Line("Infrequent Access retrieval", s.InfrequentAccessRetrievalGb, "GB", s.InfrequentAccessRetrievalGb, r.InfrequentAccessRetrievalUsdPerGb,
                "GB read back from Infrequent Access"),
            Line("Class A operations", classA, "operations", Billable(classA, r.FreeClassA), r.ClassAUsdPerMillion / 1_000_000m,
                "new tracks × (1 original + one write per rendition); first FreeClassA free"),
            Line("Class B operations", classB, "operations", Billable(classB, r.FreeClassB), r.ClassBUsdPerMillion / 1_000_000m,
                "plays × segments per play × (1 − cache-hit ratio); first FreeClassB free"),
            Line("Egress", egressGb, "GB", egressGb, r.EgressUsdPerGb,
                "plays × listen fraction × streaming rendition GB × (1 − cache-hit ratio); free on R2"),
        ];
        decimal transcodeMinutesRaw = s.NewTracksPerMonth * s.AverageTrackSeconds / 60m * s.RenditionKbps.Count * s.TranscodeRealtimeFactor;
        decimal transcodingMinutes = Math.Round(transcodeMinutesRaw, 2);

        Dictionary<string, decimal> inputs = new()
        {
            ["trackCount"] = s.TrackCount,
            ["averageOriginalMb"] = s.AverageOriginalMb,
            ["renditionCount"] = s.RenditionKbps.Count,
            ["renditionMbPerTrack"] = Math.Round(renditionMbPerTrack, 4),
            ["averageTrackSeconds"] = s.AverageTrackSeconds,
            ["monthlyPlays"] = s.MonthlyPlays,
            ["averageListenFraction"] = s.AverageListenFraction,
            ["cacheHitRatio"] = s.CacheHitRatio,
            ["segmentSeconds"] = s.SegmentSeconds,
            ["segmentsPerPlay"] = segmentsPerPlay,
            ["infrequentAccessShare"] = s.InfrequentAccessShare,
            ["newTracksPerMonth"] = s.NewTracksPerMonth,
            ["infrequentAccessRetrievalGb"] = s.InfrequentAccessRetrievalGb,
            ["transcodeRealtimeFactor"] = s.TranscodeRealtimeFactor,
        };
        return new AudioCostEstimateResponse(inputs, lines, lines.Sum(l => l.CostUsd), transcodingMinutes, TranscodingNote, r.ToResponse());
    }

    /// <summary>
    /// The guardrail's month-to-date figure (risk-areas P7.4) from real rows: stored bytes (storage prorated to the day
    /// of the month), qualified plays (Class B and egress through the configured averages) and uploads started (Class A).
    /// </summary>
    public static decimal MonthToDate(long storedBytes, long qualifiedPlays, long uploads, AudioCostOptions o, DateTime now)
    {
        AudioCostRates r = o.Rates;
        int days = DateTime.DaysInMonth(now.Year, now.Month);
        decimal storedGb = storedBytes / 1_000_000_000m;
        decimal storage = Billable(storedGb, r.FreeStorageGbMonth) * r.StorageUsdPerGbMonth * now.Day / days;
        decimal originShare = 1m - o.AssumedCacheHitRatio;
        decimal classB = Billable(qualifiedPlays * originShare, r.FreeClassB) * r.ClassBUsdPerMillion / 1_000_000m;
        decimal classA = Billable(uploads * (1m + o.RenditionsPerTrack), r.FreeClassA) * r.ClassAUsdPerMillion / 1_000_000m;
        decimal egress = qualifiedPlays * o.AverageListenFraction * o.AveragePreviewBytes / 1_000_000_000m * originShare * r.EgressUsdPerGb;
        return Math.Round(storage + classB + classA + egress, 4);
    }

    private static decimal Billable(decimal quantity, decimal free) => Math.Max(0m, quantity - free);

    private static AudioCostLineResponse Line(string item, decimal quantity, string unit, decimal billable, decimal unitPrice, string formula) =>
        new(item, Math.Round(quantity, 4), unit, Math.Round(billable, 4), Math.Round(billable * unitPrice, 4), formula);
}

// ── Queries ──────────────────────────────────────────────────────────────────

/// <summary>Admin: estimate one scenario against the configured rate card.</summary>
public record GetAudioCostEstimateQuery(AudioCostScenario Scenario) : IRequest<AudioCostEstimateResponse>;

public class GetAudioCostEstimateHandler(IOptions<AudioCostOptions> options) : IRequestHandler<GetAudioCostEstimateQuery, AudioCostEstimateResponse>
{
    public Task<AudioCostEstimateResponse> Handle(GetAudioCostEstimateQuery q, CancellationToken ct) =>
        Task.FromResult(AudioCostEstimator.Estimate(q.Scenario, options.Value.Rates));
}

public class GetAudioCostEstimateValidator : AbstractValidator<GetAudioCostEstimateQuery>
{
    public GetAudioCostEstimateValidator()
    {
        RuleFor(x => x.Scenario.TrackCount).InclusiveBetween(0, 100_000_000);
        RuleFor(x => x.Scenario.AverageOriginalMb).InclusiveBetween(0, 5_000);
        RuleFor(x => x.Scenario.RenditionKbps).Must(k => k.Count <= 10 && k.All(v => v is > 0 and <= 5_000)).WithMessage("Up to 10 renditions, each 1 to 5,000 kbps.");
        RuleFor(x => x.Scenario.AverageTrackSeconds).InclusiveBetween(0, 7_200);
        RuleFor(x => x.Scenario.MonthlyPlays).InclusiveBetween(0, 100_000_000_000);
        RuleFor(x => x.Scenario.AverageListenFraction).InclusiveBetween(0, 1);
        RuleFor(x => x.Scenario.CacheHitRatio).InclusiveBetween(0, 1);
        RuleFor(x => x.Scenario.SegmentSeconds).InclusiveBetween(0, 600);
        RuleFor(x => x.Scenario.InfrequentAccessShare).InclusiveBetween(0, 1);
        RuleFor(x => x.Scenario.NewTracksPerMonth).InclusiveBetween(0, 100_000_000);
        RuleFor(x => x.Scenario.InfrequentAccessRetrievalGb).InclusiveBetween(0, 100_000_000);
        RuleFor(x => x.Scenario.TranscodeRealtimeFactor).InclusiveBetween(0, 100);
    }
}

/// <summary>
/// Admin: stored audio bytes from real rows (originals, renditions, previews; renditions stay null until a full-track
/// worker exists, F12; previews are filled by the preview worker, PD140), the top creators by storage, and this month's
/// bytes served: previews only (the one thing streamed today), an estimate from qualified plays × the configured preview
/// bytes × the listen fraction. The full-track assumption is reported beside it, separately.
/// </summary>
public record GetAudioCostMeteringQuery : IRequest<AudioCostMeteringResponse>;

public class GetAudioCostMeteringHandler(IAppDbContext db, IOptions<AudioCostOptions> options, TimeProvider clock)
    : IRequestHandler<GetAudioCostMeteringQuery, AudioCostMeteringResponse>
{
    public async Task<AudioCostMeteringResponse> Handle(GetAudioCostMeteringQuery q, CancellationToken ct)
    {
        var tracks = db.Tracks.AsNoTracking().Where(t => t.OriginalBytes != null || t.RenditionBytes != null || t.PreviewBytes != null);
        long originals = await tracks.SumAsync(t => t.OriginalBytes ?? 0, ct);
        long renditions = await tracks.SumAsync(t => t.RenditionBytes ?? 0, ct);
        long previews = await tracks.SumAsync(t => t.PreviewBytes ?? 0, ct);
        int count = await tracks.CountAsync(ct);
        int withPreview = await tracks.CountAsync(t => t.PreviewObjectKey != null && t.PreviewBytes > 0, ct);
        var top = await tracks.GroupBy(t => t.ArtistId)
            .Select(g => new { ArtistId = g.Key, Bytes = g.Sum(t => (t.OriginalBytes ?? 0) + (t.RenditionBytes ?? 0) + (t.PreviewBytes ?? 0)), Tracks = g.Count() })
            .OrderByDescending(x => x.Bytes).Take(10).ToListAsync(ct);
        List<Guid> ids = top.Select(t => t.ArtistId).ToList();
        Dictionary<Guid, string> names = (await db.Artists.AsNoTracking().Where(a => ids.Contains(a.Id))
            .Select(a => new { a.Id, a.FirstName, a.LastName }).ToListAsync(ct)).ToDictionary(a => a.Id, a => $"{a.FirstName} {a.LastName}".Trim());

        DateTime now = clock.GetUtcNow().UtcDateTime;
        DateOnly monthStart = new(now.Year, now.Month, 1);
        long plays = await db.TrackPlayDailyAggregates.AsNoTracking().Where(a => a.Date >= monthStart).SumAsync(a => (long)a.QualifiedPlays, ct);
        AudioCostOptions o = options.Value;
        long served = (long)(plays * o.AveragePreviewBytes * o.AverageListenFraction);
        return new AudioCostMeteringResponse(originals + renditions + previews, originals, renditions, previews, count,
            top.Select(t => new CreatorStorageResponse(t.ArtistId, names.GetValueOrDefault(t.ArtistId, "(deleted)"), t.Bytes, t.Tracks)).ToList(),
            plays, served, $"Estimate: qualified plays × {o.AveragePreviewBytes:N0} bytes per preview × {o.AverageListenFraction} listen fraction.",
            withPreview, o.AveragePreviewBytes, o.AverageRenditionBytes);
    }
}

public class GetAudioCostMeteringValidator : AbstractValidator<GetAudioCostMeteringQuery>;

/// <summary>Where the budget job keeps its last result (Redis), for the admin banner.</summary>
public static class AudioCostStatusStore
{
    public const string CacheKey = "audio-cost:status";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Task SaveAsync(IDistributedCache cache, AudioCostStatusResponse status, CancellationToken ct) =>
        cache.SetStringAsync(CacheKey, JsonSerializer.Serialize(status, Json), new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(3) }, ct);

    public static async Task<AudioCostStatusResponse?> ReadAsync(IDistributedCache cache, CancellationToken ct)
    {
        string? json = await cache.GetStringAsync(CacheKey, ct);
        return string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<AudioCostStatusResponse>(json, Json);
    }
}

/// <summary>Admin: the budget guardrail's last result. Without a budget (the default) there is never an alert.</summary>
public record GetAudioCostStatusQuery : IRequest<AudioCostStatusResponse>;

public class GetAudioCostStatusHandler(IDistributedCache cache, IOptions<AudioCostOptions> options) : IRequestHandler<GetAudioCostStatusQuery, AudioCostStatusResponse>
{
    public async Task<AudioCostStatusResponse> Handle(GetAudioCostStatusQuery q, CancellationToken ct) =>
        await AudioCostStatusStore.ReadAsync(cache, ct)
        ?? new AudioCostStatusResponse(null, options.Value.MonthlyBudgetUsd, options.Value.AlertThresholdPercent, false, null);
}

public class GetAudioCostStatusValidator : AbstractValidator<GetAudioCostStatusQuery>;
