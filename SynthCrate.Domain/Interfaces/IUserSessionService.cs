using SynthCrate.Domain.Enums;

namespace SynthCrate.Domain.Interfaces;

/// <summary>A session that has just started, with the only copy of its refresh token.</summary>
public sealed record StartedSession(Guid SessionId, string RefreshToken);

/// <summary>A session that has just been renewed, with the only copy of its new refresh token.</summary>
public sealed record RenewedSession(Guid SessionId, Guid UserId, string RefreshToken);

/// <summary>
/// D68 (SE1 to SE5): one session per sign-in, in the database. A refresh token is
/// <c>{session id}.{32 random bytes, base64url}</c>, is stored only as a hash, and is replaced at every renewal.
/// Ending a session also stops its access token, through <see cref="IEndedSessionMarks"/>.
/// Nothing here logs a session id, a token, a hash or a device label.
/// </summary>
public interface IUserSessionService
{
    /// <summary>Starts a session for this sign-in and names the device it comes from. Over 20 live ones, the oldest end (SE3).</summary>
    Task<StartedSession> StartAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Replaces the token (SE2). Null when it is refused: unknown, ended, expired, or a replaced one used after its
    /// 60 seconds. Only that last case ends the session; a made-up secret ends nothing, because session ids are not secret.
    /// </summary>
    Task<RenewedSession?> RenewAsync(string refreshToken, CancellationToken ct);

    /// <summary>
    /// Ends the session this refresh token belongs to (sign-out). The token it replaced counts too, whatever its age:
    /// whoever holds it can only end the session with it. Anything else is ignored.
    /// </summary>
    Task SignOutAsync(string refreshToken, CancellationToken ct);

    /// <summary>Ends one session of this user. False when there is no such live session.</summary>
    Task<bool> EndAsync(Guid userId, Guid sessionId, SessionEndReason reason, CancellationToken ct);

    /// <summary>Ends every session of this user, except <paramref name="exceptSessionId"/> when given.</summary>
    Task EndAllAsync(Guid userId, SessionEndReason reason, Guid? exceptSessionId, CancellationToken ct);

    /// <summary>
    /// <see cref="EndAllAsync"/> for a caller inside a database transaction: ends the rows only and returns their ids.
    /// The caller passes them to <see cref="StopAccessTokensAsync"/> once the transaction has committed, so a rolled-back
    /// change never stops a session that is still alive.
    /// </summary>
    Task<IReadOnlyList<Guid>> EndAllInTransactionAsync(
        Guid userId, SessionEndReason reason, Guid? exceptSessionId, CancellationToken ct);

    /// <summary>Refuses the access tokens of these ended sessions from now on (SE4).</summary>
    Task StopAccessTokensAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken ct);
}
