using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.AiDetection;

namespace SynthCrate.Application.AiDetection;

/// <summary>
/// The vendor's request limits, held in Redis (AI detection P1.9): per-minute, per-day and per-month counters (UTC)
/// and a pause set by a 429. The counters are the source of truth for throttling; the vendor's own usage figures are
/// stored beside them for the admin page.
/// </summary>
public interface IAiDetectionQuota
{
    /// <summary>Reserves one request, or returns false when a limit is reached or a pause is active.</summary>
    Task<bool> TryReserveAsync(AiDetectionLimits limits, DateTime now, CancellationToken ct);

    /// <summary>Stops all calls until <paramref name="until"/> (after a 429).</summary>
    Task PauseUntilAsync(DateTime until, DateTime now, CancellationToken ct);

    Task RecordVendorUsageAsync(int? remainingDaily, int? remainingMonthly, CancellationToken ct);

    Task<AiDetectionQuotaSnapshot> GetSnapshotAsync(DateTime now, CancellationToken ct);
}

public sealed record AiDetectionQuotaSnapshot(
    int UsedThisMinute, int UsedToday, int UsedThisMonth, DateTime? PausedUntil, int? VendorRemainingDaily, int? VendorRemainingMonthly);

/// <summary>Adds a scan request for a track, keeping at most one open (pending or running) scan per track.</summary>
public interface IAiScanRequester
{
    /// <summary>
    /// Returns the track's open scan if it has one; otherwise adds a <c>Pending</c> scan to the context (the caller
    /// saves, so the request lands in the caller's own <c>SaveChangesAsync</c>).
    /// </summary>
    Task<TrackAiScan> RequestAsync(Guid trackId, AiScanTrigger trigger, DateTime now, CancellationToken ct);
}

public class AiScanRequester(IAppDbContext db) : IAiScanRequester
{
    /// <summary>The vendor named on new scans. A second vendor would make this a setting (AD1).</summary>
    public const string DefaultVendor = "ShLabs";

    public async Task<TrackAiScan> RequestAsync(Guid trackId, AiScanTrigger trigger, DateTime now, CancellationToken ct)
    {
        // A request added earlier in the same unit of work counts as open too.
        TrackAiScan? open = db.TrackAiScans.Local.FirstOrDefault(s => s.TrackId == trackId && s.IsOpen)
            ?? await db.TrackAiScans.FirstOrDefaultAsync(
                s => s.TrackId == trackId && (s.Status == AiScanStatus.Pending || s.Status == AiScanStatus.Running), ct);
        if (open is not null) return open;

        TrackAiScan scan = new(trackId, trigger, DefaultVendor, now);
        db.TrackAiScans.Add(scan);
        return scan;
    }
}
