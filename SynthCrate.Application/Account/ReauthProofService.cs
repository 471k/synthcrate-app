using System.Security.Cryptography;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Account;

/// <summary>What became of an emailed link presented by the signed-in user (AS4).</summary>
public enum ActionLinkOutcome
{
    /// <summary>Signed by this app, in time, for this user and action, and not used before: it is now used up.</summary>
    Confirmed,

    /// <summary>Tampered, expired, for another action, or used before.</summary>
    Invalid,

    /// <summary>A genuine, unexpired link that belongs to another account. It is not used up: its owner can still use it.</summary>
    OtherUser,
}

/// <summary>
/// D51 (AS3, AS4, AS10): the proofs a passwordless account confirms an account action with, and the abuse limits
/// around them. Nothing here is logged: nonces and link tokens never reach a log line.
/// </summary>
public interface IReauthProofService
{
    /// <summary>A new re-sign-in nonce for this user and action: 32 random bytes, base64url, 5 minutes, single use (AS3).</summary>
    Task<(string Nonce, DateTime ExpiresAtUtc)> IssueNonceAsync(Guid userId, string action, CancellationToken ct);

    /// <summary>True exactly once for an unexpired nonce issued to this user for this action.</summary>
    Task<bool> ConsumeNonceAsync(Guid userId, string action, string nonce, CancellationToken ct);

    /// <summary>A new emailed-link token for this user and action: HMAC-signed, 30 minutes, single use (AS4).</summary>
    Task<string> IssueActionLinkAsync(Guid userId, string action, CancellationToken ct);

    /// <summary>Checks a link token presented by <paramref name="userId"/> for <paramref name="action"/>, and uses it up when it holds.</summary>
    Task<ActionLinkOutcome> ConsumeActionLinkAsync(Guid userId, string action, string token, CancellationToken ct);

    /// <summary>
    /// Counts one more link request for the user. Null while within 3 an hour (AS4); otherwise how long until the hour
    /// that started with the first request ends.
    /// </summary>
    Task<TimeSpan?> CountLinkRequestAsync(Guid userId, CancellationToken ct);

    /// <summary>How much of the user's lockout is left (AS10), or null when there is none.</summary>
    Task<TimeSpan?> LockoutRemainingAsync(Guid userId, CancellationToken ct);

    /// <summary>Counts a failed confirmation. The fifth within 15 minutes locks the user's account actions for 15 minutes (AS10).</summary>
    Task RecordFailureAsync(Guid userId, CancellationToken ct);

    /// <summary>A confirmation that held clears the failures counted before it.</summary>
    Task ClearFailuresAsync(Guid userId, CancellationToken ct);
}

public class ReauthProofService(IReauthProofStore store, AccountActionLinkKey key, TimeProvider clock) : IReauthProofService
{
    /// <summary>A nonce works for 5 minutes (AS3).</summary>
    public static readonly TimeSpan NonceTtl = TimeSpan.FromMinutes(5);

    /// <summary>AS4: at most 3 links per user per hour.</summary>
    public const int MaxLinkRequests = 3;
    public static readonly TimeSpan LinkRequestWindow = TimeSpan.FromHours(1);

    /// <summary>AS10: 5 failed confirmations in 15 minutes lock the three actions for 15 minutes.</summary>
    public const int MaxFailures = 5;
    public static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private const int NonceBytes = 32;
    private const string LinkRequestCounter = "link-requests";
    private const string FailureCounter = "failures";

    public async Task<(string Nonce, DateTime ExpiresAtUtc)> IssueNonceAsync(Guid userId, string action, CancellationToken ct)
    {
        EnsureKnown(action);
        string nonce = Base64Url(RandomNumberGenerator.GetBytes(NonceBytes));
        await store.SaveNonceAsync(userId, action, nonce, NonceTtl, ct);
        return (nonce, clock.GetUtcNow().UtcDateTime.Add(NonceTtl));
    }

    public async Task<bool> ConsumeNonceAsync(Guid userId, string action, string nonce, CancellationToken ct)
    {
        // A nonce this app issued is 43 characters; anything far longer never was one, and is not sent to Redis.
        if (!AccountActions.IsKnown(action) || string.IsNullOrEmpty(nonce) || nonce.Length > 256) return false;
        return await store.TryConsumeNonceAsync(userId, action, nonce, ct);
    }

    public Task<string> IssueActionLinkAsync(Guid userId, string action, CancellationToken ct)
    {
        EnsureKnown(action);
        AccountActionLinkClaims claims = new(userId, action, clock.GetUtcNow().UtcDateTime, Guid.NewGuid());
        return Task.FromResult(AccountActionLinkTokens.Issue(claims, key.Bytes));
    }

    public async Task<ActionLinkOutcome> ConsumeActionLinkAsync(Guid userId, string action, string token, CancellationToken ct)
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        AccountActionLinkClaims? claims = AccountActionLinkTokens.Verify(token, key.Bytes, now);
        if (claims is null) return ActionLinkOutcome.Invalid;
        // Another account's link: refused before it is used up, so a forwarded or stolen link still works for its
        // owner and never acts on the account of whoever opened it.
        if (claims.UserId != userId) return ActionLinkOutcome.OtherUser;
        if (claims.Action != action) return ActionLinkOutcome.Invalid;

        TimeSpan remaining = claims.IssuedAtUtc.Add(AccountActionLinkTokens.Ttl) - now;
        if (remaining <= TimeSpan.Zero) return ActionLinkOutcome.Invalid;
        // Kept a little past the link's own end, so the single-use mark can't lapse before the link does.
        bool firstUse = await store.TryConsumeLinkAsync(claims.TokenId, remaining + AccountActionLinkTokens.MaxClockSkew, ct);
        return firstUse ? ActionLinkOutcome.Confirmed : ActionLinkOutcome.Invalid;
    }

    public async Task<TimeSpan?> CountLinkRequestAsync(Guid userId, CancellationToken ct)
    {
        long count = await store.IncrementAsync(LinkRequestCounter, userId, LinkRequestWindow, ct);
        if (count <= MaxLinkRequests) return null;
        return await store.WindowRemainingAsync(LinkRequestCounter, userId, ct) ?? LinkRequestWindow;
    }

    public Task<TimeSpan?> LockoutRemainingAsync(Guid userId, CancellationToken ct) => store.LockoutRemainingAsync(userId, ct);

    public async Task RecordFailureAsync(Guid userId, CancellationToken ct)
    {
        long failures = await store.IncrementAsync(FailureCounter, userId, FailureWindow, ct);
        if (failures < MaxFailures) return;
        await store.LockOutAsync(userId, LockoutDuration, ct);
        await store.ResetAsync(FailureCounter, userId, ct);
    }

    public Task ClearFailuresAsync(Guid userId, CancellationToken ct) => store.ResetAsync(FailureCounter, userId, ct);

    private static void EnsureKnown(string action)
    {
        if (!AccountActions.IsKnown(action))
            throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown account action.");
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
