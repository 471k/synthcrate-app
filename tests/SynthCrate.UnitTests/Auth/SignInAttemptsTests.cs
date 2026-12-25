using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.Application.Auth.SignIn;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Auth;

/// <summary>D68 (SE10): the windows of the sign-in limit, on a clock the test moves. The rest runs on Redis in the integration tests.</summary>
public class SignInAttemptsTests
{
    private const string Email = "lena@example.com";

    private readonly TestClock _clock = new();
    private readonly IClientAddress _client = Substitute.For<IClientAddress>();
    private readonly SignInAttempts _sut;

    public SignInAttemptsTests()
    {
        _client.Hash.Returns("address-1");
        _sut = new SignInAttempts(
            new InMemoryReauthProofStore(_clock), _client, Options.Create(new SignInAttemptOptions()), NullLogger<SignInAttempts>.Instance);
    }

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 24, 10, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Move(TimeSpan by) => _now += by;
    }

    /// <summary>One wrong password. True when the owner is to be told.</summary>
    private async Task<bool> WrongAsync(string address)
    {
        _client.Hash.Returns(address);
        (await _sut.BeginAsync(Email, default)).Should().BeNull();
        return await _sut.FailedAsync(Email, default);
    }

    private Task<TimeSpan?> BeginAsync(string address)
    {
        _client.Hash.Returns(address);
        return _sut.BeginAsync(Email, default);
    }

    [Fact]
    public async Task OneAddress_IsBlockedUntil15MinutesAfterItsFirstTry()
    {
        await WrongAsync("a");
        _clock.Move(TimeSpan.FromMinutes(10));
        for (int i = 0; i < 4; i++) await WrongAsync("a");

        (await BeginAsync("a")).Should().Be(TimeSpan.FromMinutes(5));
        (await BeginAsync("b")).Should().BeNull();

        _clock.Move(TimeSpan.FromMinutes(5));
        (await BeginAsync("a")).Should().BeNull();
    }

    [Fact]
    public async Task TheAccount_IsBlockedEverywhereUntilAnHourAfterTheFirstTry_AndTheOwnerIsToldOnceADay()
    {
        List<bool> told = [];
        for (int i = 0; i < 20; i++) told.Add(await WrongAsync($"a{i}"));

        told.Should().Equal(Enumerable.Repeat(false, 19).Append(true));
        (await BeginAsync("new")).Should().Be(TimeSpan.FromHours(1));

        // An hour later it may start again. The second notice waits until a day has passed.
        _clock.Move(TimeSpan.FromHours(1));
        told.Clear();
        for (int i = 0; i < 20; i++) told.Add(await WrongAsync($"b{i}"));
        told.Should().NotContain(true);

        _clock.Move(TimeSpan.FromHours(24));
        told.Clear();
        for (int i = 0; i < 20; i++) told.Add(await WrongAsync($"c{i}"));
        told[^1].Should().BeTrue();
    }

    [Fact]
    public async Task TwoWaysToWriteTheSameLetter_AreOneAccount()
    {
        // One character, and a letter with a combining accent: Identity reads both as the same address.
        const string composed = "l\u00e9na@example.com";
        const string combining = "le\u0301na@example.com";
        for (int i = 0; i < 5; i++) (await _sut.BeginAsync(composed, default)).Should().BeNull();

        (await _sut.BeginAsync(combining, default)).Should().NotBeNull();
    }

    [Fact]
    public async Task RightPasswords_NeverUseUpTheAccountsLimit()
    {
        for (int i = 0; i < 50; i++)
        {
            (await BeginAsync($"a{i}")).Should().BeNull();
            await _sut.SucceededAsync(Email, default);
        }
    }

    [Fact]
    public async Task AReset_ClearsEveryAddressAndTheAccount()
    {
        foreach (string address in new[] { "a", "b", "c", "d" })
            for (int i = 0; i < 5; i++) await WrongAsync(address);
        (await BeginAsync("a")).Should().NotBeNull();
        (await BeginAsync("e")).Should().NotBeNull();

        await _sut.ClearAsync(Email, default);

        foreach (string address in new[] { "a", "b", "c", "d", "e" }) (await BeginAsync(address)).Should().BeNull();
    }
}
