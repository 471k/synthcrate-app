namespace SynthCrate.Domain.Interfaces;

/// <summary>
/// D51 (AS3, AS4, AS10): the short-lived state behind account confirmations, in Redis and never in memory: re-sign-in
/// nonces, the single use of emailed action links, and the per-user counters and lockout. Keys hold the user id, the
/// action and hashes only: never an email, a token or a nonce in clear.
/// </summary>
public interface IReauthProofStore
{
    /// <summary>Remembers a nonce for this user and action until <paramref name="ttl"/> passes.</summary>
    Task SaveNonceAsync(Guid userId, string action, string nonce, TimeSpan ttl, CancellationToken ct);

    /// <summary>True exactly once for a nonce saved for this user and action that hasn't expired (one atomic delete).</summary>
    Task<bool> TryConsumeNonceAsync(Guid userId, string action, string nonce, CancellationToken ct);

    /// <summary>True the first time a link's token id is seen; false for every reuse (<c>SET NX</c> with the link's remaining life).</summary>
    Task<bool> TryConsumeLinkAsync(Guid tokenId, TimeSpan ttl, CancellationToken ct);

    /// <summary>
    /// Counts one more event for the user in a fixed window that starts at the first event, and returns the count so far.
    /// </summary>
    Task<long> IncrementAsync(string counter, Guid userId, TimeSpan window, CancellationToken ct);

    /// <summary>Forgets a counter (a successful confirmation clears the failures before it).</summary>
    Task ResetAsync(string counter, Guid userId, CancellationToken ct);

    /// <summary>How long until the counter's window ends, or null when it isn't counting.</summary>
    Task<TimeSpan?> WindowRemainingAsync(string counter, Guid userId, CancellationToken ct);

    // D68 (SE10): the same counters for a key that isn't a user id. The caller hashes whatever is personal in it.

    /// <summary>Counts one more event for <paramref name="key"/>, as <see cref="IncrementAsync(string, Guid, TimeSpan, CancellationToken)"/> does.</summary>
    Task<long> IncrementAsync(string counter, string key, TimeSpan window, CancellationToken ct);

    /// <summary>Takes one event back. A counter whose window has ended stays gone.</summary>
    Task DecrementAsync(string counter, string key, CancellationToken ct);

    /// <summary>The count so far; 0 when the counter isn't counting.</summary>
    Task<long> CountAsync(string counter, string key, CancellationToken ct);

    /// <summary>Forgets a counter.</summary>
    Task ResetAsync(string counter, string key, CancellationToken ct);

    /// <summary>How long until the counter's window ends, or null when it isn't counting.</summary>
    Task<TimeSpan?> WindowRemainingAsync(string counter, string key, CancellationToken ct);

    /// <summary>Locks the user's account actions for <paramref name="duration"/>.</summary>
    Task LockOutAsync(Guid userId, TimeSpan duration, CancellationToken ct);

    /// <summary>How much of a lockout is left, or null when the user isn't locked out.</summary>
    Task<TimeSpan?> LockoutRemainingAsync(Guid userId, CancellationToken ct);
}
