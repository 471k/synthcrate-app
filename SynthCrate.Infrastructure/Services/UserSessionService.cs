using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services;

/// <summary>
/// D68 (SE1 to SE5): sessions in <c>user_sessions</c>. A renewal is one conditional update on the stored hash, so of two
/// requests with the same token only one can replace it; the other then finds its token one step behind and renews
/// within the grace period. Log lines carry the user id only.
/// </summary>
public class UserSessionService(
    IAppDbContext db,
    IEndedSessionMarks marks,
    IClientDevice device,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<UserSessionService> logger) : IUserSessionService
{
    /// <summary>SE3: a new sign-in over this many live sessions ends the oldest.</summary>
    public const int MaxLiveSessions = 20;

    /// <summary>SE2: how long a replaced token still renews (an answer that got lost, two tabs).</summary>
    public static readonly TimeSpan ReplacedTokenGrace = TimeSpan.FromSeconds(60);

    private const int SecretBytes = 32;

    /// <summary>A losing request reads again and tries as the previous token; one more round covers a third request.</summary>
    private const int RenewAttempts = 3;

    /// <summary>A token this app issued is 80 characters; anything far longer never was one.</summary>
    private const int MaxTokenLength = 200;

    private TimeSpan Lifetime => TimeSpan.FromDays(configuration.GetValue<int?>("Jwt:RefreshTokenExpiryDays") ?? 30);

    public async Task<StartedSession> StartAsync(Guid userId, CancellationToken ct)
    {
        DateTime now = Now();
        Guid sessionId = Guid.NewGuid();
        string token = NewToken(sessionId);
        db.UserSessions.Add(UserSession.Start(sessionId, userId, Hash(token), device.Label, now, Lifetime));
        await db.SaveChangesAsync(ct);

        List<Guid> overLimit = await db.UserSessions
            .Where(s => s.UserId == userId && s.EndedAt == null && s.ExpiresAt > now)
            .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id == sessionId)
            .Skip(MaxLiveSessions)
            .Select(s => s.Id)
            .ToListAsync(ct);
        foreach (Guid oldest in overLimit) await EndAsync(userId, oldest, SessionEndReason.TooManySessions, ct);

        return new StartedSession(sessionId, token);
    }

    public async Task<RenewedSession?> RenewAsync(string refreshToken, CancellationToken ct)
    {
        if (!TryReadSessionId(refreshToken, out Guid sessionId)) return null;
        string presented = Hash(refreshToken);

        for (int attempt = 0; attempt < RenewAttempts; attempt++)
        {
            DateTime now = Now();
            UserSession? session = await db.UserSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sessionId, ct);
            if (session is null || !session.IsLive(now)) return null;

            if (!SameHash(session.TokenHash, presented))
            {
                // Any other wrong secret ends nothing: ids are not secret, so a guess must not sign anybody out.
                if (session.PreviousTokenHash is null || !SameHash(session.PreviousTokenHash, presented)) return null;
                if (now - session.RotatedAt > ReplacedTokenGrace)
                {
                    logger.LogWarning("A replaced refresh token was used again: that session of user {UserId} was ended", session.UserId);
                    await EndAsync(session.UserId, sessionId, SessionEndReason.TokenReused, ct);
                    return null;
                }
            }

            string token = NewToken(sessionId);
            string tokenHash = Hash(token);
            string replacedHash = session.TokenHash;
            DateTime expiresAt = now + Lifetime;
            int replaced = await db.UserSessions
                .Where(s => s.Id == sessionId && s.TokenHash == replacedHash && s.EndedAt == null)
                .ExecuteUpdateAsync(set => set
                    .SetProperty(s => s.PreviousTokenHash, replacedHash)
                    .SetProperty(s => s.TokenHash, tokenHash)
                    .SetProperty(s => s.RotatedAt, now)
                    .SetProperty(s => s.LastUsedAt, now)
                    .SetProperty(s => s.ExpiresAt, expiresAt), ct);
            if (replaced == 1) return new RenewedSession(sessionId, session.UserId, token);
        }

        return null;
    }

    public async Task SignOutAsync(string refreshToken, CancellationToken ct)
    {
        if (!TryReadSessionId(refreshToken, out Guid sessionId)) return;
        UserSession? session = await db.UserSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sessionId, ct);
        if (session is null) return;

        string presented = Hash(refreshToken);
        bool theirs = SameHash(session.TokenHash, presented)
            || (session.PreviousTokenHash is not null && SameHash(session.PreviousTokenHash, presented));
        if (theirs) await EndAsync(session.UserId, sessionId, SessionEndReason.SignedOut, ct);
    }

    public async Task<bool> EndAsync(Guid userId, Guid sessionId, SessionEndReason reason, CancellationToken ct)
    {
        DateTime now = Now();
        int ended = await db.UserSessions
            .Where(s => s.Id == sessionId && s.UserId == userId && s.EndedAt == null)
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.EndedAt, now)
                .SetProperty(s => s.EndReason, reason), ct);
        if (ended == 0) return false;
        await marks.MarkAsync([sessionId], ct);
        return true;
    }

    public async Task EndAllAsync(Guid userId, SessionEndReason reason, Guid? exceptSessionId, CancellationToken ct)
    {
        IReadOnlyList<Guid> ended = await EndAllInTransactionAsync(userId, reason, exceptSessionId, ct);
        await StopAccessTokensAsync(ended, ct);
    }

    public async Task<IReadOnlyList<Guid>> EndAllInTransactionAsync(
        Guid userId, SessionEndReason reason, Guid? exceptSessionId, CancellationToken ct)
    {
        DateTime now = Now();
        IQueryable<UserSession> others = db.UserSessions.Where(s => s.UserId == userId && s.Id != exceptSessionId);
        await others.Where(s => s.EndedAt == null)
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.EndedAt, now)
                .SetProperty(s => s.EndReason, reason), ct);
        // Read back after the update, not before it, so a sign-in in between is ended and stopped too.
        return await others.Where(s => s.EndedAt >= now).Select(s => s.Id).ToListAsync(ct);
    }

    public Task StopAccessTokensAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken ct) =>
        sessionIds.Count == 0 ? Task.CompletedTask : marks.MarkAsync(sessionIds, ct);

    /// <summary>To the millisecond, so a time written to the database reads back equal.</summary>
    private DateTime Now()
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        return new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);
    }

    private static string NewToken(Guid sessionId) =>
        $"{sessionId}.{Convert.ToBase64String(RandomNumberGenerator.GetBytes(SecretBytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_')}";

    private static bool TryReadSessionId(string token, out Guid sessionId)
    {
        sessionId = Guid.Empty;
        if (string.IsNullOrEmpty(token) || token.Length > MaxTokenLength) return false;
        int dot = token.IndexOf('.');
        return dot > 0 && Guid.TryParseExact(token[..dot], "D", out sessionId);
    }

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static bool SameHash(string stored, string presented) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(stored), Encoding.ASCII.GetBytes(presented));
}
