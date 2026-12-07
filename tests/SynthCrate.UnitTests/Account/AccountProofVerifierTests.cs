using System.Security.Cryptography;
using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Account;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Account;

/// <summary>
/// D51 (AS3, AS4, AS10): what confirms an account action for an account without a password. Each check of the Google
/// re-sign-in proof, on its own, refuses; every refusal reads the same and counts toward the lockout; nothing but the
/// user id, the action and the method name is logged.
/// </summary>
public class AccountProofVerifierTests
{
    private const string AccountEmail = "gia@example.com";
    private const string Sub = "google-account-1";
    private const string Action = AccountActions.DeleteAccount;
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private readonly MutableTimeProvider _clock = new(Now);
    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();
    private readonly IOAuthTokenValidator _validator = Substitute.For<IOAuthTokenValidator>();
    private readonly CapturingLogger<AccountProofVerifier> _logs = new();
    private readonly ReauthProofService _proofs;
    private readonly Guid _user = Guid.NewGuid();

    public AccountProofVerifierTests()
    {
        _proofs = new ReauthProofService(
            new InMemoryReauthProofStore(_clock), new AccountActionLinkKey(RandomNumberGenerator.GetBytes(32), Ephemeral: false), _clock);
        _identity.GetLoginMatchAsync(_user, "google", Sub, Arg.Any<CancellationToken>()).Returns(ExternalLoginMatch.Same);
    }

    private AccountProofVerifier CreateSut() => new(_identity, _validator, _proofs, _clock, _logs);

    private Task VerifyAsync(AccountProof proof, string action = Action) =>
        CreateSut().VerifyPasswordlessAsync(_user, AccountEmail, action, proof, default);

    private static AccountProof Google(string idToken) => new(null, idToken, null);

    private static AccountProof Link(string token) => new(null, null, token);

    /// <summary>Registers what Google's token says and returns the token. The defaults are a token that holds.</summary>
    private string GoogleToken(
        string? nonce, string email = AccountEmail, bool verified = true, string sub = Sub, DateTime? issuedAt = null, bool noIat = false)
    {
        string token = $"id-token-{Guid.NewGuid():N}";
        _validator.ValidateGoogleTokenAsync(token, Arg.Any<CancellationToken>())
            .Returns(new OAuthUserInfo(email, sub, "Gia", verified, noIat ? null : issuedAt ?? Now.UtcDateTime, nonce));
        return token;
    }

    private async Task<string> NonceAsync(string action = Action, Guid? user = null) =>
        (await _proofs.IssueNonceAsync(user ?? _user, action, default)).Nonce;

    private async Task ShouldBeRefusedAsync(Func<Task> act) =>
        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(AccountProofVerifier.FailureMessage);

    // ── Google re-sign-in (AS3) ─────────────────────────────────────────────────

    [Fact]
    public async Task AFreshGoogleToken_WithThisUsersNonce_Holds()
    {
        string token = GoogleToken(await NonceAsync());

        await VerifyAsync(Google(token));
    }

    [Fact]
    public async Task TheSameGoogleToken_IsRefusedTheSecondTime()
    {
        string token = GoogleToken(await NonceAsync());
        await VerifyAsync(Google(token));

        await ShouldBeRefusedAsync(() => VerifyAsync(Google(token)));
    }

    [Fact]
    public async Task AnInvalidGoogleToken_IsRefused()
    {
        _validator.ValidateGoogleTokenAsync("forged", Arg.Any<CancellationToken>())
            .Returns<Task<OAuthUserInfo>>(_ => throw new InvalidOperationException("Invalid Google ID token."));

        await ShouldBeRefusedAsync(() => VerifyAsync(Google("forged")));
    }

    [Fact]
    public async Task AnUnverifiedEmail_IsRefused() =>
        await ShouldBeRefusedAsync(async () => await VerifyAsync(Google(GoogleToken(await NonceAsync(), verified: false))));

    [Fact]
    public async Task AnotherEmail_IsRefused() =>
        await ShouldBeRefusedAsync(async () => await VerifyAsync(Google(GoogleToken(await NonceAsync(), email: "someone-else@example.com"))));

    [Fact]
    public async Task TheAccountsEmail_InAnotherCase_Holds() =>
        await VerifyAsync(Google(GoogleToken(await NonceAsync(), email: "GIA@Example.com")));

    [Fact]
    public async Task AnotherGoogleAccountThanTheStoredOne_IsRefused_EvenWithTheSameEmail()
    {
        _identity.GetLoginMatchAsync(_user, "google", "google-account-2", Arg.Any<CancellationToken>()).Returns(ExternalLoginMatch.Different);

        await ShouldBeRefusedAsync(async () => await VerifyAsync(Google(GoogleToken(await NonceAsync(), sub: "google-account-2"))));
    }

    [Fact]
    public async Task AnAccountWithNoStoredGoogleLogin_IsConfirmedByItsVerifiedEmail()
    {
        _identity.GetLoginMatchAsync(_user, "google", "google-account-3", Arg.Any<CancellationToken>()).Returns(ExternalLoginMatch.None);
        _identity.AddLoginAsync(_user, "google", "google-account-3", Arg.Any<CancellationToken>()).Returns(true);

        await VerifyAsync(Google(GoogleToken(await NonceAsync(), sub: "google-account-3")));

        // AC3: the Google account that just proved it owns the account's email becomes the account's Google login.
        await _identity.Received(1).AddLoginAsync(_user, "google", "google-account-3", Arg.Any<CancellationToken>());
        _logs.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task ARefusedToken_NeverStoresALogin()
    {
        _identity.GetLoginMatchAsync(_user, "google", "google-account-3", Arg.Any<CancellationToken>()).Returns(ExternalLoginMatch.None);

        // Everything holds but the nonce: nothing may be linked.
        await ShouldBeRefusedAsync(() => VerifyAsync(Google(GoogleToken("a-nonce-nobody-issued", sub: "google-account-3"))));
        await ShouldBeRefusedAsync(async () => await VerifyAsync(Google(GoogleToken(await NonceAsync(), sub: "google-account-3", email: "someone-else@example.com"))));

        await _identity.DidNotReceiveWithAnyArgs().AddLoginAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task AnAccountWhoseGoogleLoginIsAlreadyStored_GainsNoSecondOne()
    {
        await VerifyAsync(Google(GoogleToken(await NonceAsync())));

        await _identity.DidNotReceiveWithAnyArgs().AddLoginAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task ALinkProof_NeverStoresALogin()
    {
        await VerifyAsync(Link(await _proofs.IssueActionLinkAsync(_user, Action, default)));

        await _identity.DidNotReceiveWithAnyArgs().AddLoginAsync(default, default!, default!, default);
    }

    [Theory]
    [InlineData(-299, true)]   // issued 4:59 ago
    [InlineData(-300, true)]   // exactly 5 minutes ago
    [InlineData(-301, false)]  // older
    [InlineData(-3600, false)]
    [InlineData(60, true)]     // Google's clock a minute ahead of ours
    [InlineData(61, false)]
    public async Task TheTokensAge_IsBounded(int issuedSecondsFromNow, bool holds)
    {
        string token = GoogleToken(await NonceAsync(), issuedAt: Now.UtcDateTime.AddSeconds(issuedSecondsFromNow));

        Func<Task> act = () => VerifyAsync(Google(token));

        if (holds) await act.Should().NotThrowAsync();
        else await ShouldBeRefusedAsync(act);
    }

    [Fact]
    public async Task ATokenWithoutAnIssueTime_IsRefused() =>
        await ShouldBeRefusedAsync(async () => await VerifyAsync(Google(GoogleToken(await NonceAsync(), noIat: true))));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a-nonce-nobody-issued")]
    public async Task AMissingOrUnknownNonce_IsRefused(string? nonce) =>
        await ShouldBeRefusedAsync(() => VerifyAsync(Google(GoogleToken(nonce))));

    [Fact]
    public async Task ANonceIssuedForAnotherAction_IsRefused() =>
        await ShouldBeRefusedAsync(async () => await VerifyAsync(Google(GoogleToken(await NonceAsync(AccountActions.ChangeEmail)))));

    [Fact]
    public async Task ANonceIssuedToAnotherUser_IsRefused() =>
        await ShouldBeRefusedAsync(async () => await VerifyAsync(Google(GoogleToken(await NonceAsync(user: Guid.NewGuid())))));

    [Fact]
    public async Task AnExpiredNonce_IsRefused()
    {
        string nonce = await NonceAsync();
        _clock.Advance(TimeSpan.FromMinutes(5));

        // The token itself is fresh (issued now): only the nonce is too old.
        await ShouldBeRefusedAsync(() => VerifyAsync(Google(GoogleToken(nonce, issuedAt: _clock.GetUtcNow().UtcDateTime))));
    }

    [Fact]
    public async Task ARefusedToken_DoesNotUseUpItsNonce()
    {
        string nonce = await NonceAsync();
        await ShouldBeRefusedAsync(() => VerifyAsync(Google(GoogleToken(nonce, email: "someone-else@example.com"))));

        await VerifyAsync(Google(GoogleToken(nonce)));
    }

    // ── The emailed link (AS4) ──────────────────────────────────────────────────

    [Fact]
    public async Task ALinkForThisUserAndAction_HoldsOnce()
    {
        string token = await _proofs.IssueActionLinkAsync(_user, Action, default);

        await VerifyAsync(Link(token));

        await ShouldBeRefusedAsync(() => VerifyAsync(Link(token)));
    }

    [Fact]
    public async Task AnExpiredLink_IsRefused()
    {
        string token = await _proofs.IssueActionLinkAsync(_user, Action, default);
        _clock.Advance(TimeSpan.FromMinutes(31));

        await ShouldBeRefusedAsync(() => VerifyAsync(Link(token)));
    }

    [Fact]
    public async Task ALinkForAnotherAction_IsRefused()
    {
        string token = await _proofs.IssueActionLinkAsync(_user, AccountActions.SetPassword, default);

        await ShouldBeRefusedAsync(() => VerifyAsync(Link(token)));
    }

    [Fact]
    public async Task AnotherUsersLink_Is404_AndTheirLinkStillWorksForThem()
    {
        Guid owner = Guid.NewGuid();
        string token = await _proofs.IssueActionLinkAsync(owner, Action, default);

        Func<Task> act = () => VerifyAsync(Link(token));

        await act.Should().ThrowAsync<NotFoundException>();
        (await _proofs.ConsumeActionLinkAsync(owner, Action, token, default)).Should().Be(ActionLinkOutcome.Confirmed);
    }

    // ── A password can't confirm for an account that has none ───────────────────

    [Fact]
    public async Task APassword_IsRefused() =>
        await ShouldBeRefusedAsync(() => VerifyAsync(new AccountProof("Password1!", null, null)));

    [Fact]
    public async Task NoProofAtAll_IsRefused() =>
        await ShouldBeRefusedAsync(() => VerifyAsync(new AccountProof(null, null, null)));

    // ── The lockout (AS10) ──────────────────────────────────────────────────────

    [Fact]
    public async Task FiveRefusals_LockTheUserOut_AndEvenAProofThatHoldsIsThen429()
    {
        for (int i = 0; i < 5; i++)
            await ShouldBeRefusedAsync(() => VerifyAsync(Link("not-a-token")));
        string goodLink = await _proofs.IssueActionLinkAsync(_user, Action, default);

        Func<Task> act = () => VerifyAsync(Link(goodLink));

        TooManyAttemptsException locked = (await act.Should().ThrowAsync<TooManyAttemptsException>()).Which;
        locked.Message.Should().Be(AccountProofVerifier.LockedOutMessage);
        locked.RetryAfter.Should().Be(TimeSpan.FromMinutes(15));

        // The lockout covers the three actions, and didn't use up the good link.
        Func<Task> otherAction = () => VerifyAsync(Link(goodLink), AccountActions.SetPassword);
        await otherAction.Should().ThrowAsync<TooManyAttemptsException>();
        _clock.Advance(TimeSpan.FromMinutes(15));
        await VerifyAsync(Link(goodLink));
    }

    [Fact]
    public async Task AProofThatHolds_ClearsTheFailuresBeforeIt()
    {
        for (int i = 0; i < 4; i++)
            await ShouldBeRefusedAsync(() => VerifyAsync(Link("not-a-token")));
        await VerifyAsync(Link(await _proofs.IssueActionLinkAsync(_user, Action, default)));

        for (int i = 0; i < 4; i++)
            await ShouldBeRefusedAsync(() => VerifyAsync(Link("not-a-token")));

        (await _proofs.LockoutRemainingAsync(_user, default)).Should().BeNull();
    }

    [Fact]
    public async Task AnotherUsersLink_CountsAsAFailure_ForWhoeverPresentedIt()
    {
        string theirs = await _proofs.IssueActionLinkAsync(Guid.NewGuid(), Action, default);
        for (int i = 0; i < 5; i++)
        {
            Func<Task> act = () => VerifyAsync(Link(theirs));
            await act.Should().ThrowAsync<NotFoundException>();
        }

        (await _proofs.LockoutRemainingAsync(_user, default)).Should().NotBeNull();
    }

    // ── Logs (AS9) ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task ARefusal_LogsTheUserIdTheActionAndTheMethod_AndNothingElse()
    {
        string nonce = await NonceAsync();
        string idToken = GoogleToken(nonce, email: "someone-else@example.com");
        string link = await _proofs.IssueActionLinkAsync(_user, AccountActions.SetPassword, default);

        await ShouldBeRefusedAsync(() => VerifyAsync(Google(idToken)));
        await ShouldBeRefusedAsync(() => VerifyAsync(Link(link)));

        _logs.Entries.Should().HaveCount(2);
        _logs.Entries.Should().OnlyContain(e => e.Message.Contains(_user.ToString()) && e.Message.Contains(Action));
        _logs.Entries.Select(e => e.Message).Should().Contain(m => m.Contains("google")).And.Contain(m => m.Contains("email-link"));
        foreach (string secret in new[] { AccountEmail, "someone-else@example.com", Sub, nonce, idToken, link })
            _logs.Entries.Should().NotContain(e => e.Message.Contains(secret));
    }

    [Fact]
    public async Task AProofThatHolds_LogsNothing()
    {
        await VerifyAsync(Google(GoogleToken(await NonceAsync())));

        _logs.Entries.Should().BeEmpty();
    }

    // ── AccountProof ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("pw", null, null, 1, "password")]
    [InlineData(null, "tok", null, 1, "google")]
    [InlineData(null, null, "link", 1, "email-link")]
    [InlineData("pw", "tok", null, 2, "password")]
    [InlineData("pw", "tok", "link", 3, "password")]
    [InlineData(null, null, null, 0, "email-link")]
    [InlineData("", "", "", 0, "email-link")]
    public void AccountProof_CountsWhatWasSent_AndNamesTheMethod(string? password, string? google, string? link, int count, string method)
    {
        AccountProof proof = new(password, google, link);

        proof.Count.Should().Be(count);
        proof.Method.Should().Be(method);
    }
}
