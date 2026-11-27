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

    public void CancelJob(string jobId) => backgroundJobs.Delete(jobId);
}
