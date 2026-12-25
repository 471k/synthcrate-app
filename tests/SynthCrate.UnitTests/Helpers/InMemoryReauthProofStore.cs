using SynthCrate.Domain.Interfaces;

namespace SynthCrate.UnitTests.Helpers;

/// <summary>
/// The Redis proof store's behaviour (D51) on a dictionary and the test's clock: every entry has an expiry, a nonce and
/// a link are used once, a counter's window starts at its first count. Production uses
/// <c>RedisReauthProofStore</c>, which the integration tests run against a real Redis.
/// </summary>
public sealed class InMemoryReauthProofStore(TimeProvider clock) : IReauthProofStore
{
    private readonly Dictionary<string, (long Value, DateTimeOffset ExpiresAt)> _entries = [];

    public IReadOnlyCollection<string> Keys => _entries.Keys;

    private bool Alive(string key) =>
        _entries.TryGetValue(key, out (long Value, DateTimeOffset ExpiresAt) entry) && entry.ExpiresAt > clock.GetUtcNow();

    private TimeSpan? Remaining(string key) => Alive(key) ? _entries[key].ExpiresAt - clock.GetUtcNow() : null;

    public Task SaveNonceAsync(Guid userId, string action, string nonce, TimeSpan ttl, CancellationToken ct)
    {
        _entries[$"nonce:{userId:N}:{action}:{nonce}"] = (1, clock.GetUtcNow() + ttl);
        return Task.CompletedTask;
    }

    public Task<bool> TryConsumeNonceAsync(Guid userId, string action, string nonce, CancellationToken ct)
    {
        string key = $"nonce:{userId:N}:{action}:{nonce}";
        bool alive = Alive(key);
        _entries.Remove(key);
        return Task.FromResult(alive);
    }

    public Task<bool> TryConsumeLinkAsync(Guid tokenId, TimeSpan ttl, CancellationToken ct)
    {
        string key = $"link:{tokenId:N}";
        if (Alive(key)) return Task.FromResult(false);
        _entries[key] = (1, clock.GetUtcNow() + ttl);
        return Task.FromResult(true);
    }

    public Task<long> IncrementAsync(string counter, Guid userId, TimeSpan window, CancellationToken ct) =>
        IncrementAsync(counter, userId.ToString("N"), window, ct);

    public Task<long> IncrementAsync(string counter, string subject, TimeSpan window, CancellationToken ct)
    {
        string key = $"{counter}:{subject}";
        (long Value, DateTimeOffset ExpiresAt) next = Alive(key)
            ? (_entries[key].Value + 1, _entries[key].ExpiresAt)
            : (1, clock.GetUtcNow() + window);
        _entries[key] = next;
        return Task.FromResult(next.Value);
    }

    public Task DecrementAsync(string counter, string subject, CancellationToken ct)
    {
        string key = $"{counter}:{subject}";
        if (Alive(key)) _entries[key] = (_entries[key].Value - 1, _entries[key].ExpiresAt);
        return Task.CompletedTask;
    }

    public Task<long> CountAsync(string counter, string subject, CancellationToken ct)
    {
        string key = $"{counter}:{subject}";
        return Task.FromResult(Alive(key) ? _entries[key].Value : 0);
    }

    public Task ResetAsync(string counter, Guid userId, CancellationToken ct) => ResetAsync(counter, userId.ToString("N"), ct);

    public Task ResetAsync(string counter, string subject, CancellationToken ct)
    {
        _entries.Remove($"{counter}:{subject}");
        return Task.CompletedTask;
    }

    public Task<TimeSpan?> WindowRemainingAsync(string counter, Guid userId, CancellationToken ct) =>
        WindowRemainingAsync(counter, userId.ToString("N"), ct);

    public Task<TimeSpan?> WindowRemainingAsync(string counter, string subject, CancellationToken ct) =>
        Task.FromResult(Remaining($"{counter}:{subject}"));

    public Task LockOutAsync(Guid userId, TimeSpan duration, CancellationToken ct)
    {
        _entries[$"lockout:{userId:N}"] = (1, clock.GetUtcNow() + duration);
        return Task.CompletedTask;
    }

    public Task<TimeSpan?> LockoutRemainingAsync(Guid userId, CancellationToken ct) =>
        Task.FromResult(Remaining($"lockout:{userId:N}"));
}
