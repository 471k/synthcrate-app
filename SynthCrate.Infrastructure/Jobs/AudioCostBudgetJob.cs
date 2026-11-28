using System.Diagnostics.Metrics;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Application.AudioCost;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.Infrastructure.Jobs;

/// <summary>
/// The audio cost gauge (risk-areas P7.4): <c>synthcrate_audio_cost_estimate_usd</c>, the latest month-to-date estimate,
/// exported through the existing Prometheus endpoint. The value is what the budget job last computed on this process
/// (Hangfire runs it on one replica; the others report 0 until they run it).
/// </summary>
public sealed class AudioCostMetrics : IDisposable
{
    public const string MeterName = "SynthCrate.AudioCost";
    public const string GaugeName = "synthcrate_audio_cost_estimate_usd";

    private readonly Meter _meter = new(MeterName);
    private double _latest;

    public AudioCostMetrics() =>
        _meter.CreateObservableGauge(GaugeName, () => Volatile.Read(ref _latest), description: "Month-to-date audio cost estimate in USD (an estimate).");

    public double Latest => Volatile.Read(ref _latest);

    public void Set(decimal usd) => Volatile.Write(ref _latest, (double)usd);

    public void Dispose() => _meter.Dispose();
}

/// <summary>
/// Daily guardrail (risk-areas P7.4): the month-to-date audio cost estimate against <c>AudioCost:MonthlyBudgetUsd</c>
/// (unset by default, F6). It sets the gauge, stores the result for the admin banner, and logs one line. With a budget
/// set and <c>AudioCost:AlertThresholdPercent</c> crossed, the banner shows. **It never pauses uploads or plays.**
/// </summary>
[DisableConcurrentExecution(timeoutInSeconds: 600)]
public class AudioCostBudgetJob(
    IAppDbContext db, IDistributedCache cache, AudioCostMetrics metrics, IOptions<AudioCostOptions> options, TimeProvider clock,
    ILogger<AudioCostBudgetJob> logger)
{
    public async Task RunAsync(CancellationToken ct = default)
    {
        AudioCostOptions o = options.Value;
        DateTime now = clock.GetUtcNow().UtcDateTime;
        DateTime monthStart = new(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        DateOnly monthStartDay = DateOnly.FromDateTime(monthStart);

        long stored = await db.Tracks.AsNoTracking().SumAsync(t => (t.OriginalBytes ?? 0) + (t.RenditionBytes ?? 0) + (t.PreviewBytes ?? 0), ct);
        long plays = await db.TrackPlayDailyAggregates.AsNoTracking().Where(a => a.Date >= monthStartDay).SumAsync(a => (long)a.QualifiedPlays, ct);
        long uploads = await db.UploadStarts.AsNoTracking().LongCountAsync(u => u.StartedAt >= monthStart, ct);

        decimal estimate = AudioCostEstimator.MonthToDate(stored, plays, uploads, o, now);
        bool alert = o.MonthlyBudgetUsd is decimal budget && budget > 0 && estimate >= budget * o.AlertThresholdPercent / 100m;
        metrics.Set(estimate);
        await AudioCostStatusStore.SaveAsync(cache, new AudioCostStatusResponse(estimate, o.MonthlyBudgetUsd, o.AlertThresholdPercent, alert, now), ct);

        logger.LogInformation("AudioCostBudgetJob: month-to-date estimate {EstimateUsd} USD, budget {BudgetUsd}, alert {Alert}",
            estimate, o.MonthlyBudgetUsd?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unset", alert);
    }
}
