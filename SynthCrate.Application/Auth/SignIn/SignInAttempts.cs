using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.SignIn;

/// <summary>
/// D68 (SE10): counts wrong passwords per account at sign-in. Only password sign-in asks: Google, Apple, a reset link and
/// open sessions keep working, and nothing here is permanent. An address nobody has an account with counts the same, so
/// the answers never tell which addresses exist.
/// </summary>
public interface ISignInAttempts
{
    /// <summary>
    /// Counts one password attempt, before the password is checked: attempts sent at the same moment can't all get in
    /// under the limit. Null while it may go ahead; otherwise how long password sign-in stays off.
    /// </summary>
    Task<TimeSpan?> BeginAsync(string email, CancellationToken ct);

    /// <summary>The password was right: this address's count starts again, and the attempt no longer counts for the account.</summary>
    Task SucceededAsync(string email, CancellationToken ct);

    /// <summary>
    /// The password was wrong. True when it was the last one the account takes this hour, and the owner hasn't been told
    /// about that in the last 24 hours.
    /// </summary>
    Task<bool> FailedAsync(string email, CancellationToken ct);

    /// <summary>The password was reset: every count for the account starts again, whatever address it came from.</summary>
    Task ClearAsync(string email, CancellationToken ct);
}

/// <summary>
/// The counters live in Redis (<see cref="IReauthProofStore"/>). Keys hold a SHA-256 of the normalised email and a
/// SHA-256 of the client address: neither is readable there. When they can't be reached, the attempt goes ahead with a
/// warning, as the request limits do: an outage of the counters must not lock everybody out.
/// </summary>
public class SignInAttempts(
    IReauthProofStore store, IClientAddress client, IOptions<SignInAttemptOptions> options, ILogger<SignInAttempts> logger)
    : ISignInAttempts
{
    private const string AddressCounter = "sign-in-address";
    private const string AccountCounter = "sign-in-account";
    private const string NoticeCounter = "sign-in-notice";
    // Part of the address counters' keys. A reset moves it on, which leaves the counts of every address behind at once,
    // without having to know the addresses. It outlives them: a day against their 15 minutes.
    private const string RoundCounter = "sign-in-round";
    private static readonly TimeSpan RoundWindow = TimeSpan.FromDays(1);

    private readonly SignInAttemptOptions _options = options.Value;

    private TimeSpan AddressWindow => TimeSpan.FromMinutes(_options.AddressWindowMinutes);
    private TimeSpan AccountWindow => TimeSpan.FromMinutes(_options.AccountWindowMinutes);

    public Task<TimeSpan?> BeginAsync(string email, CancellationToken ct) => WhenCountersAnswer(() => CountAsync(email, ct));

    private async Task<TimeSpan?> CountAsync(string email, CancellationToken ct)
    {
        string account = AccountKey(email);
        string address = await AddressKeyAsync(account, ct);
        // The address first: tries that are already blocked there never use up the account's own limit, so one machine
        // can't keep everybody else out.
        if (await store.IncrementAsync(AddressCounter, address, AddressWindow, ct) > _options.PerAddress)
            return await store.WindowRemainingAsync(AddressCounter, address, ct) ?? AddressWindow;

        if (await store.IncrementAsync(AccountCounter, account, AccountWindow, ct) <= _options.PerAccount) return null;
        // Off for the whole account: a try that wasn't checked doesn't count against this address either.
        await store.DecrementAsync(AddressCounter, address, ct);
        return await store.WindowRemainingAsync(AccountCounter, account, ct) ?? AccountWindow;
    }

    public Task SucceededAsync(string email, CancellationToken ct) => WhenCountersAnswer(async () =>
    {
        string account = AccountKey(email);
        await store.ResetAsync(AddressCounter, await AddressKeyAsync(account, ct), ct);
        await store.DecrementAsync(AccountCounter, account, ct);
        return true;
    });

    public Task<bool> FailedAsync(string email, CancellationToken ct) => WhenCountersAnswer(async () =>
    {
        string account = AccountKey(email);
        if (await store.CountAsync(AccountCounter, account, ct) < _options.PerAccount) return false;
        return await store.IncrementAsync(NoticeCounter, account, TimeSpan.FromHours(_options.NoticeHours), ct) == 1;
    });

    public Task ClearAsync(string email, CancellationToken ct) => WhenCountersAnswer(async () =>
    {
        string account = AccountKey(email);
        await store.IncrementAsync(RoundCounter, account, RoundWindow, ct);
        await store.ResetAsync(AccountCounter, account, ct);
        return true;
    });

    /// <summary>The default (not blocked, nobody to tell) when Redis can't be reached. Logs the exception's type only: its message can hold a key.</summary>
    private async Task<T?> WhenCountersAnswer<T>(Func<Task<T?>> work)
    {
        try
        {
            return await work();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Sign-in attempts can't be counted ({ExceptionType}): password sign-in goes on without the limit", ex.GetType().Name);
            return default;
        }
    }

    /// <summary>As Identity normalises an address, so every way to write one that finds the same account has the same count.</summary>
    private static string AccountKey(string email) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(email.Trim().Normalize().ToUpperInvariant())));

    private async Task<string> AddressKeyAsync(string account, CancellationToken ct) =>
        $"{account}:{await store.CountAsync(RoundCounter, account, ct)}:{client.Hash}";
}
