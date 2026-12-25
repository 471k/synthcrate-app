namespace SynthCrate.Domain.Interfaces;

/// <summary>
/// D68 (SE4): which sessions ended so recently that one of their access tokens may still be unexpired. Kept in Redis,
/// each mark for as long as an access token lives. When Redis can't be reached both methods log a Warning and go on:
/// the token has at most those minutes left, and an outage must not sign everybody out.
/// </summary>
public interface IEndedSessionMarks
{
    Task MarkAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken ct);

    Task<bool> IsEndedAsync(Guid sessionId, CancellationToken ct);
}
