using Hangfire;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Jobs;

namespace SynthCrate.Infrastructure.Services;

public class JobScheduler(IBackgroundJobClient backgroundJobs) : IJobScheduler
{
    public void ScheduleTrialExpiryWarning(Guid studioId, DateTimeOffset enqueueAt) =>
        backgroundJobs.Schedule<TrialExpiryWarningJob>(
            j => j.ExecuteAsync(studioId, default), enqueueAt);

    public void ScheduleTrialExpiry(Guid studioId, DateTimeOffset enqueueAt) =>
        backgroundJobs.Schedule<TrialExpiryJob>(
            j => j.ExecuteAsync(studioId, default), enqueueAt);

    public void ScheduleGracePeriodEnd(Guid studioId, DateTimeOffset enqueueAt) =>
        backgroundJobs.Schedule<GracePeriodEndJob>(
            j => j.ExecuteAsync(studioId, default), enqueueAt);

    public void EnqueueHashOriginal(Guid trackId) =>
        backgroundJobs.Enqueue<HashOriginalJob>(j => j.RunAsync(trackId, default));

    public void EnqueueChartRebuildForTrack(Guid trackId) =>
        backgroundJobs.Enqueue<ChartSnapshotRebuildJob>(j => j.RunAsync(trackId, default));

    public void EnqueueSitemapRegeneration(string[] types) =>
        backgroundJobs.Enqueue<SitemapRegenerationJob>(j => j.RunAsync(types, default));

    public void EnqueuePreviewRender(Guid trackId) =>
        backgroundJobs.Enqueue<PreviewRenderJob>(j => j.RunAsync(trackId, default));

    public void EnqueuePreviewSync(Guid[] trackIds) =>
        backgroundJobs.Enqueue<PreviewSyncJob>(j => j.RunAsync(trackIds, default));

    public void CancelJob(string jobId) => backgroundJobs.Delete(jobId);
}
