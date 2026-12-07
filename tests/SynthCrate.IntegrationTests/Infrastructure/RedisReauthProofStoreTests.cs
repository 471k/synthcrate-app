using FluentAssertions;
using StackExchange.Redis;
using SynthCrate.Infrastructure.Services;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// D51 (AS3, AS4, AS10): <see cref="RedisReauthProofStore"/> against a real Redis. The unit tests run the rules on a
/// dictionary; these prove the real server's single use (one <c>DEL</c>, <c>SET NX</c>), the expiries and the counters,
/// and that no key holds a nonce. Each test works on its own user id.
/// </summary>
public sealed class RedisReauthProofStoreTests(RedisContainerFixture fixture) : IClassFixture<RedisContainerFixture>
{
    private const string Action = "delete-account";

    private readonly RedisReauthProofStore _sut = new(fixture.Redis);
    private readonly Guid _user = Guid.NewGuid();

    private IDatabase Db => fixture.Redis.GetDatabase();

    private List<string> KeysOf(Guid user) =>
        fixture.Redis.GetServer(fixture.Redis.GetEndPoints()[0]).Keys(pattern: $"account:reauth:*{user:N}*").Select(k => k.ToString()).ToList();

    private static string NewNonce() => Convert.ToBase64String(Guid.NewGuid().ToByteArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    // ── Nonces ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ANonce_IsUsedOnce_AndOnlyByItsUserAndAction()
    {
        string nonce = NewNonce();
        await _sut.SaveNonceAsync(_user, Action, nonce, TimeSpan.FromMinutes(5), default);

        (await _sut.TryConsumeNonceAsync(Guid.NewGuid(), Action, nonce, default)).Should().BeFalse();
        (await _sut.TryConsumeNonceAsync(_user, "change-email", nonce, default)).Should().BeFalse();
        (await _sut.TryConsumeNonceAsync(_user, Action, nonce + "x", default)).Should().BeFalse();

        (await _sut.TryConsumeNonceAsync(_user, Action, nonce, default)).Should().BeTrue();
        (await _sut.TryConsumeNonceAsync(_user, Action, nonce, default)).Should().BeFalse();
        KeysOf(_user).Should().BeEmpty();
    }

    [Fact]
    public async Task ANonce_ExpiresWithItsTtl_AndItsKeyNeverHoldsTheNonce()
    {
        string nonce = NewNonce();
        await _sut.SaveNonceAsync(_user, Action, nonce, TimeSpan.FromMinutes(5), default);

        string key = KeysOf(_user).Single();
        key.Should().StartWith($"account:reauth:nonce:{_user:N}:{Action}:").And.NotContain(nonce);
        key.Split(':')[^1].Should().MatchRegex("^[0-9a-f]{64}$");
        TimeSpan? ttl = await Db.KeyTimeToLiveAsync(key);
        ttl.Should().NotBeNull();
        ttl!.Value.Should().BeGreaterThan(TimeSpan.FromMinutes(4)).And.BeLessThanOrEqualTo(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task AnExpiredNonce_IsGone()
    {
        string nonce = NewNonce();
        await _sut.SaveNonceAsync(_user, Action, nonce, TimeSpan.FromMilliseconds(150), default);

        await Task.Delay(TimeSpan.FromMilliseconds(600));

        (await _sut.TryConsumeNonceAsync(_user, Action, nonce, default)).Should().BeFalse();
    }

    [Fact]
    public async Task ANonce_UsedByManyRequestsAtOnce_IsAcceptedExactlyOnce()
    {
        string nonce = NewNonce();
        await _sut.SaveNonceAsync(_user, Action, nonce, TimeSpan.FromMinutes(5), default);

        bool[] results = await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => _sut.TryConsumeNonceAsync(_user, Action, nonce, default)));

        results.Count(accepted => accepted).Should().Be(1);
    }

    // ── Links ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ALinksTokenId_IsUsedOnce_AndStaysUsedForItsTtl()
    {
        Guid tokenId = Guid.NewGuid();

        (await _sut.TryConsumeLinkAsync(tokenId, TimeSpan.FromMinutes(30), default)).Should().BeTrue();
        (await _sut.TryConsumeLinkAsync(tokenId, TimeSpan.FromMinutes(30), default)).Should().BeFalse();

        TimeSpan? ttl = await Db.KeyTimeToLiveAsync($"account:reauth:link:{tokenId:N}");
        ttl!.Value.Should().BeGreaterThan(TimeSpan.FromMinutes(29)).And.BeLessThanOrEqualTo(TimeSpan.FromMinutes(30));
    }

    [Fact]
    public async Task ALink_UsedByManyRequestsAtOnce_IsAcceptedExactlyOnce()
    {
        Guid tokenId = Guid.NewGuid();

        bool[] results = await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => _sut.TryConsumeLinkAsync(tokenId, TimeSpan.FromMinutes(30), default)));

        results.Count(accepted => accepted).Should().Be(1);
    }

    // ── Counters and the lockout ────────────────────────────────────────────────

    [Fact]
    public async Task ACounter_CountsPerUser_InAWindowThatStartsWithTheFirstCount()
    {
        TimeSpan window = TimeSpan.FromMinutes(15);

        (await _sut.WindowRemainingAsync("failures", _user, default)).Should().BeNull();
        (await _sut.IncrementAsync("failures", _user, window, default)).Should().Be(1);
        (await _sut.IncrementAsync("failures", _user, window, default)).Should().Be(2);
        (await _sut.IncrementAsync("failures", Guid.NewGuid(), window, default)).Should().Be(1);
        (await _sut.IncrementAsync("links", _user, window, default)).Should().Be(1);

        TimeSpan? remaining = await _sut.WindowRemainingAsync("failures", _user, default);
        remaining!.Value.Should().BeGreaterThan(TimeSpan.FromMinutes(14)).And.BeLessThanOrEqualTo(window);

        await _sut.ResetAsync("failures", _user, default);
        (await _sut.IncrementAsync("failures", _user, window, default)).Should().Be(1);
    }

    [Fact]
    public async Task ACounter_ThatLostItsExpiry_GetsOneAgain_SoItNeverCountsForever()
    {
        await _sut.IncrementAsync("failures", _user, TimeSpan.FromMinutes(15), default);
        await Db.KeyPersistAsync($"account:reauth:failures:{_user:N}");

        (await _sut.IncrementAsync("failures", _user, TimeSpan.FromMinutes(15), default)).Should().Be(2);

        (await _sut.WindowRemainingAsync("failures", _user, default)).Should().NotBeNull();
    }

    [Fact]
    public async Task ManyCountsAtOnce_AreAllCounted()
    {
        long[] counts = await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => _sut.IncrementAsync("failures", _user, TimeSpan.FromMinutes(15), default)));

        counts.Should().BeEquivalentTo(Enumerable.Range(1, 25).Select(i => (long)i));
    }

    [Fact]
    public async Task ALockout_LastsItsDuration_PerUser()
    {
        (await _sut.LockoutRemainingAsync(_user, default)).Should().BeNull();

        await _sut.LockOutAsync(_user, TimeSpan.FromMinutes(15), default);

        TimeSpan? remaining = await _sut.LockoutRemainingAsync(_user, default);
        remaining!.Value.Should().BeGreaterThan(TimeSpan.FromMinutes(14)).And.BeLessThanOrEqualTo(TimeSpan.FromMinutes(15));
        (await _sut.LockoutRemainingAsync(Guid.NewGuid(), default)).Should().BeNull();
        KeysOf(_user).Should().Equal($"account:reauth:lockout:{_user:N}");
    }
}
