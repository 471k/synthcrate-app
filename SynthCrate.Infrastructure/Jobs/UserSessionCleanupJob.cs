using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Auth.Sessions;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Infrastructure.Jobs;

/// <summary>
/// D68: deletes the rows of sessions that ended or expired more than <c>Sessions:KeepEndedDays</c> (30) days ago, daily
/// at 05:15 UTC. One Information line per run, counts only.
/// </summary>
public class UserSessionCleanupJob(
    IAppDbContext db, IOptions<SessionOptions> options, TimeProvider clock, ILogger<UserSessionCleanupJob> logger)
{
    private const int BatchSize = 1000;

    public async Task RunAsync(CancellationToken ct = default)
    {
        int keepDays = options.Value.KeepEndedDays;
        DateTime cutoff = clock.GetUtcNow().UtcDateTime.AddDays(-keepDays);

        int deleted = 0;
        while (true)
        {
            List<UserSession> batch = await db.UserSessions
                .Where(s => s.EndedAt < cutoff || s.ExpiresAt < cutoff)
                .OrderBy(s => s.ExpiresAt).Take(BatchSize).ToListAsync(ct);
            if (batch.Count == 0) break;
            db.UserSessions.RemoveRange(batch);
            await db.SaveChangesAsync(ct);
            deleted += batch.Count;
        }

        logger.LogInformation(
            "UserSessionCleanupJob: {Deleted} sessions deleted that ended or expired more than {KeepDays} days ago", deleted, keepDays);
    }
}
