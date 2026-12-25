using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Auth.Sessions;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Infrastructure.Jobs;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Auth;

/// <summary>D68: the daily job deletes sessions that ended or expired more than 30 days ago, and nothing else.</summary>
public class UserSessionCleanupJobTests
{
    private static readonly DateTime Now = new(2026, 12, 25, 5, 15, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly ListLogger<UserSessionCleanupJob> _logger = new();

    private async Task<Guid> SessionAsync(DateTime startedAt, DateTime? endedAt = null)
    {
        UserSession session = UserSession.Start(Guid.NewGuid(), Guid.NewGuid(), new string('a', 64), "Firefox on Windows", startedAt, Lifetime);
        _db.UserSessions.Add(session);
        if (endedAt is not null)
        {
            _db.Entry(session).Property(s => s.EndedAt).CurrentValue = endedAt;
            _db.Entry(session).Property(s => s.EndReason).CurrentValue = SessionEndReason.SignedOut;
        }
        await _db.SaveChangesAsync();
        return session.Id;
    }

    private Task RunAsync(int keepDays = 30) => new UserSessionCleanupJob(
        _db, Options.Create(new SessionOptions { KeepEndedDays = keepDays }), new FixedTimeProvider(Now), _logger).RunAsync();

    [Fact]
    public async Task DeletesWhatEndedOrExpiredLongAgo_KeepsTheRest_AndLogsOneLineWithCounts()
    {
        await SessionAsync(Now.AddDays(-40), endedAt: Now.AddDays(-31));
        await SessionAsync(Now.AddDays(-61)); // expired 31 days ago
        Guid live = await SessionAsync(Now.AddDays(-1));
        Guid endedLately = await SessionAsync(Now.AddDays(-40), endedAt: Now.AddDays(-29));
        Guid expiredLately = await SessionAsync(Now.AddDays(-59));

        await RunAsync();

        _db.UserSessions.Select(s => s.Id).Should().BeEquivalentTo([live, endedLately, expiredLately]);
        _logger.Entries.Should().ContainSingle();
        _logger.Messages(LogLevel.Information).Single().Should().Contain("2 sessions deleted").And.NotContain(live.ToString());
    }

    [Fact]
    public async Task TheNumberOfDaysComesFromConfiguration()
    {
        await SessionAsync(Now.AddDays(-20), endedAt: Now.AddDays(-8));

        await RunAsync(keepDays: 7);

        _db.UserSessions.Should().BeEmpty();
    }
}
