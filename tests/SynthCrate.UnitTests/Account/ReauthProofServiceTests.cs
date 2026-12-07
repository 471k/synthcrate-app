using System.Security.Cryptography;
using FluentAssertions;
using SynthCrate.Application.Account;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Account;

/// <summary>
/// D51 (AS3, AS4, AS10): the life of a re-sign-in nonce and of an emailed link (single use, expiry, the action and
/// the user they are bound to, tampering), the link allowance, and the lockout.
/// </summary>
public class ReauthProofServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private readonly MutableTimeProvider _clock = new(Start);
    private readonly InMemoryReauthProofStore _store;
    private readonly ReauthProofService _sut;
    private readonly Guid _user = Guid.NewGuid();
    private readonly Guid _otherUser = Guid.NewGuid();

    public ReauthProofServiceTests()
    {
        _store = new InMemoryReauthProofStore(_clock);
        _sut = new ReauthProofService(_store, new AccountActionLinkKey(RandomNumberGenerator.GetBytes(32), Ephemeral: false), _clock);
    }

    // ── Nonces (AS3) ────────────────────────────────────────────────────────────

    [Fact]
    public async Task IssueNonce_Is32RandomBytesInBase64Url_AndExpiresIn5Minutes()
    {
        (string nonce, DateTime expiresAt) = await _sut.IssueNonceAsync(_user, AccountActions.DeleteAccount, default);
        (string second, _) = await _sut.IssueNonceAsync(_user, AccountActions.DeleteAccount, default);

        nonce.Should().MatchRegex("^[A-Za-z0-9_-]{43}$", "32 bytes are 43 base64url characters without padding");
        second.Should().NotBe(nonce);
        expiresAt.Should().Be(Start.UtcDateTime.AddMinutes(5));
    }

    [Fact]
    public async Task ANonce_IsAcceptedOnce()
    {
        (string nonce, _) = await _sut.IssueNonceAsync(_user, AccountActions.DeleteAccount, default);

        (await _sut.ConsumeNonceAsync(_user, AccountActions.DeleteAccount, nonce, default)).Should().BeTrue();
        (await _sut.ConsumeNonceAsync(_user, AccountActions.DeleteAccount, nonce, default)).Should().BeFalse();
    }

    [Theory]
    [InlineData(299, true)]
    [InlineData(300, false)]
    [InlineData(3600, false)]
    public async Task ANonce_WorksForUnder5Minutes(int secondsLater, bool accepted)
    {
        (string nonce, _) = await _sut.IssueNonceAsync(_user, AccountActions.DeleteAccount, default);

        _clock.Advance(TimeSpan.FromSeconds(secondsLater));

        (await _sut.ConsumeNonceAsync(_user, AccountActions.DeleteAccount, nonce, default)).Should().Be(accepted);
    }

    [Fact]
    public async Task ANonce_ForAnotherAction_IsRefused_AndStaysUsableForItsOwn()
    {
        (string nonce, _) = await _sut.IssueNonceAsync(_user, AccountActions.ChangeEmail, default);

        (await _sut.ConsumeNonceAsync(_user, AccountActions.DeleteAccount, nonce, default)).Should().BeFalse();
        (await _sut.ConsumeNonceAsync(_user, AccountActions.ChangeEmail, nonce, default)).Should().BeTrue();
    }

    [Fact]
    public async Task ANonce_IssuedToAnotherUser_IsRefused_AndStaysUsableForThem()
    {
        (string nonce, _) = await _sut.IssueNonceAsync(_otherUser, AccountActions.DeleteAccount, default);

        (await _sut.ConsumeNonceAsync(_user, AccountActions.DeleteAccount, nonce, default)).Should().BeFalse();
        (await _sut.ConsumeNonceAsync(_otherUser, AccountActions.DeleteAccount, nonce, default)).Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("never-issued")]
    public async Task ANonce_NobodyIssued_IsRefused(string nonce) =>
        (await _sut.ConsumeNonceAsync(_user, AccountActions.DeleteAccount, nonce, default)).Should().BeFalse();

    [Fact]
    public async Task AnOverlongNonce_IsRefused_WithoutReachingTheStore()
    {
        string huge = new('n', 257);
        await _store.SaveNonceAsync(_user, AccountActions.DeleteAccount, huge, TimeSpan.FromMinutes(5), default);

        (await _sut.ConsumeNonceAsync(_user, AccountActions.DeleteAccount, huge, default)).Should().BeFalse();
    }

    [Fact]
    public async Task IssueNonce_RefusesAnUnknownAction()
    {
        Func<Task> act = () => _sut.IssueNonceAsync(_user, "transfer-account", default);

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    // ── Emailed links (AS4) ─────────────────────────────────────────────────────

    [Fact]
    public async Task ALink_ConfirmsOnce_ThenIsInvalid()
    {
        string token = await _sut.IssueActionLinkAsync(_user, AccountActions.DeleteAccount, default);

        (await _sut.ConsumeActionLinkAsync(_user, AccountActions.DeleteAccount, token, default)).Should().Be(ActionLinkOutcome.Confirmed);
        (await _sut.ConsumeActionLinkAsync(_user, AccountActions.DeleteAccount, token, default)).Should().Be(ActionLinkOutcome.Invalid);
    }

    [Theory]
    [InlineData(29, ActionLinkOutcome.Confirmed)]
    [InlineData(31, ActionLinkOutcome.Invalid)]
    public async Task ALink_WorksFor30Minutes(int minutesLater, ActionLinkOutcome expected)
    {
        string token = await _sut.IssueActionLinkAsync(_user, AccountActions.DeleteAccount, default);

        _clock.Advance(TimeSpan.FromMinutes(minutesLater));

        (await _sut.ConsumeActionLinkAsync(_user, AccountActions.DeleteAccount, token, default)).Should().Be(expected);
    }

    [Fact]
    public async Task AUsedLink_StaysUsed_UntilItWouldHaveExpiredAnyway()
    {
        string token = await _sut.IssueActionLinkAsync(_user, AccountActions.DeleteAccount, default);
        (await _sut.ConsumeActionLinkAsync(_user, AccountActions.DeleteAccount, token, default)).Should().Be(ActionLinkOutcome.Confirmed);

        // At every point of the link's life after its use, and after it: never accepted again.
        foreach (int minutes in new[] { 1, 15, 14, 1 })
        {
            _clock.Advance(TimeSpan.FromMinutes(minutes));
            (await _sut.ConsumeActionLinkAsync(_user, AccountActions.DeleteAccount, token, default)).Should().Be(ActionLinkOutcome.Invalid);
        }
    }

    [Fact]
    public async Task ALink_ForAnotherAction_IsInvalid_AndStaysUsableForItsOwn()
    {
        string token = await _sut.IssueActionLinkAsync(_user, AccountActions.SetPassword, default);

        (await _sut.ConsumeActionLinkAsync(_user, AccountActions.DeleteAccount, token, default)).Should().Be(ActionLinkOutcome.Invalid);
        (await _sut.ConsumeActionLinkAsync(_user, AccountActions.SetPassword, token, default)).Should().Be(ActionLinkOutcome.Confirmed);
    }

    [Fact]
    public async Task AnotherUsersLink_IsReportedAsTheirs_AndIsNotUsedUp()
    {
        string token = await _sut.IssueActionLinkAsync(_otherUser, AccountActions.DeleteAccount, default);

        (await _sut.ConsumeActionLinkAsync(_user, AccountActions.DeleteAccount, token, default)).Should().Be(ActionLinkOutcome.OtherUser);
        (await _sut.ConsumeActionLinkAsync(_otherUser, AccountActions.DeleteAccount, token, default)).Should().Be(ActionLinkOutcome.Confirmed);
    }

    [Fact]
    public async Task AnotherUsersExpiredLink_IsInvalid_NotTheirs()
    {
        string token = await _sut.IssueActionLinkAsync(_otherUser, AccountActions.DeleteAccount, default);
        _clock.Advance(TimeSpan.FromMinutes(31));

        (await _sut.ConsumeActionLinkAsync(_user, AccountActions.DeleteAccount, token, default)).Should().Be(ActionLinkOutcome.Invalid);
    }

    [Theory]
    [InlineData("signature")]
    [InlineData("payload")]
    [InlineData("garbage")]
    [InlineData("empty")]
    public async Task ATamperedLink_IsInvalid(string what)
    {
        string token = await _sut.IssueActionLinkAsync(_user, AccountActions.DeleteAccount, default);
        string[] parts = token.Split('.');
        string tampered = what switch
        {
            "signature" => $"{parts[0]}.{(parts[1][0] == 'A' ? 'B' : 'A')}{parts[1][1..]}",
            "payload" => $"{(parts[0][0] == 'A' ? 'B' : 'A')}{parts[0][1..]}.{parts[1]}",
            "garbage" => "not-a-token",
            _ => string.Empty,
        };

        (await _sut.ConsumeActionLinkAsync(_user, AccountActions.DeleteAccount, tampered, default)).Should().Be(ActionLinkOutcome.Invalid);
    }

    [Fact]
    public async Task ALinkSignedWithAnotherKey_IsInvalid()
    {
        ReauthProofService other = new(_store, new AccountActionLinkKey(RandomNumberGenerator.GetBytes(32), Ephemeral: true), _clock);
        string token = await other.IssueActionLinkAsync(_user, AccountActions.DeleteAccount, default);

        (await _sut.ConsumeActionLinkAsync(_user, AccountActions.DeleteAccount, token, default)).Should().Be(ActionLinkOutcome.Invalid);
    }

    // ── The link allowance (AS4): 3 per user per hour ───────────────────────────

    [Fact]
    public async Task LinkRequests_ThreeAnHourPerUser_ThenRefusedUntilTheHourEnds()
    {
        for (int i = 0; i < 3; i++)
            (await _sut.CountLinkRequestAsync(_user, default)).Should().BeNull();
        _clock.Advance(TimeSpan.FromMinutes(20));

        TimeSpan? retryAfter = await _sut.CountLinkRequestAsync(_user, default);

        retryAfter.Should().Be(TimeSpan.FromMinutes(40));
        (await _sut.CountLinkRequestAsync(_otherUser, default)).Should().BeNull("the allowance is per user");

        _clock.Advance(TimeSpan.FromMinutes(40));
        (await _sut.CountLinkRequestAsync(_user, default)).Should().BeNull("a new hour started");
    }

    // ── Failures and the lockout (AS10) ─────────────────────────────────────────

    [Fact]
    public async Task FourFailures_DoNotLockOut_TheFifthDoes_For15Minutes()
    {
        for (int i = 0; i < 4; i++) await _sut.RecordFailureAsync(_user, default);
        (await _sut.LockoutRemainingAsync(_user, default)).Should().BeNull();

        await _sut.RecordFailureAsync(_user, default);

        (await _sut.LockoutRemainingAsync(_user, default)).Should().Be(TimeSpan.FromMinutes(15));
        (await _sut.LockoutRemainingAsync(_otherUser, default)).Should().BeNull("the lockout is per user");

        _clock.Advance(TimeSpan.FromMinutes(14));
        (await _sut.LockoutRemainingAsync(_user, default)).Should().Be(TimeSpan.FromMinutes(1));
        _clock.Advance(TimeSpan.FromMinutes(1));
        (await _sut.LockoutRemainingAsync(_user, default)).Should().BeNull();
    }

    [Fact]
    public async Task FailuresSpreadOverMoreThan15Minutes_DoNotLockOut()
    {
        for (int i = 0; i < 4; i++) await _sut.RecordFailureAsync(_user, default);
        _clock.Advance(TimeSpan.FromMinutes(15));

        await _sut.RecordFailureAsync(_user, default);

        (await _sut.LockoutRemainingAsync(_user, default)).Should().BeNull("the first four fell out of the window");
    }

    [Fact]
    public async Task ClearFailures_StartsTheCountAgain()
    {
        for (int i = 0; i < 4; i++) await _sut.RecordFailureAsync(_user, default);
        await _sut.ClearFailuresAsync(_user, default);

        for (int i = 0; i < 4; i++) await _sut.RecordFailureAsync(_user, default);

        (await _sut.LockoutRemainingAsync(_user, default)).Should().BeNull();
    }

    [Fact]
    public async Task AfterALockoutEnds_ItTakesFiveNewFailuresToLockOutAgain()
    {
        for (int i = 0; i < 5; i++) await _sut.RecordFailureAsync(_user, default);
        _clock.Advance(TimeSpan.FromMinutes(15));

        for (int i = 0; i < 4; i++) await _sut.RecordFailureAsync(_user, default);
        (await _sut.LockoutRemainingAsync(_user, default)).Should().BeNull();

        await _sut.RecordFailureAsync(_user, default);
        (await _sut.LockoutRemainingAsync(_user, default)).Should().NotBeNull();
    }
}
