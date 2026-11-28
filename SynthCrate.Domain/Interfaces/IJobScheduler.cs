namespace SynthCrate.Domain.Interfaces;

/// <summary>
/// Schedules background jobs. The template's appointment reminders, design-revision timeouts, manual
/// reminders, chat emails, campaign sends, industry reports and deposit/payment-reconciliation jobs were
/// removed with the tattoo domain in the extraction (2026-11-25); the artist-invite and webhook-delivery jobs
/// went with the studio features (Phi, 2026-11-25).
/// </summary>
public interface IJobScheduler
{
    void ScheduleTrialExpiryWarning(Guid studioId, DateTimeOffset enqueueAt);
    void ScheduleTrialExpiry(Guid studioId, DateTimeOffset enqueueAt);
    void ScheduleGracePeriodEnd(Guid studioId, DateTimeOffset enqueueAt);


    /// <summary>Hashes a track's stored original and applies the duplicate-file rules (risk-areas P3.2).</summary>
    void EnqueueHashOriginal(Guid trackId);

    /// <summary>Recomputes the charts that rank a track once it is no longer visible (risk-areas P4.6).</summary>
    void EnqueueChartRebuildForTrack(Guid trackId);

    /// <summary>Regenerates the sitemap shards of these types (risk-areas P6.5), e.g. after a takedown.</summary>
    void EnqueueSitemapRegeneration(string[] types);

    void CancelJob(string jobId);
}
