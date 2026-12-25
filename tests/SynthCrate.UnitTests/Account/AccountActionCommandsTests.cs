using System.Security.Cryptography;
using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SynthCrate.Application.Account;
using SynthCrate.Application.Account.Commands;
using SynthCrate.Application.Account.Queries;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Account;

/// <summary>
/// D51 P2: the account info query (AS7), the re-sign-in nonce (AS3) and the emailed confirmation link (AS4). Each
/// works on the current user only; none logs or returns an email, a token, a nonce or a provider account id.
/// </summary>
public class AccountActionCommandsTests
{
    private const string Email = "gia@test.local";
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private readonly MutableTimeProvider _clock = new(Now);
    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();
    private readonly IEmailRenderer _renderer = Substitute.For<IEmailRenderer>();
    private readonly INotificationService _notifications = Substitute.For<INotificationService>();
    private readonly IAppSettings _settings = Substitute.For<IAppSettings>();
    private readonly CapturingLogger<RequestAccountActionLinkHandler> _logs = new();
    private readonly FakeCurrentUser _user = FakeCurrentUser.Client();
    private readonly ReauthProofService _proofs;

    public AccountActionCommandsTests()
    {
        _proofs = new ReauthProofService(
            new InMemoryReauthProofStore(_clock), new AccountActionLinkKey(RandomNumberGenerator.GetBytes(32), Ephemeral: false), _clock);
        _identity.GetUserEmailAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns(Email);
        _identity.HasPasswordAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns(false);
        _identity.GetLoginProvidersAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns(new[] { "google" });
        _settings.BaseUrl.Returns("https://synthcrate.test");
        _renderer.RenderAccountActionLink(Arg.Any<string>(), Arg.Any<string>()).Returns(call => $"BODY {call.ArgAt<string>(0)} {call.ArgAt<string>(1)}");
    }

    // ── GET account/me (AS7) ────────────────────────────────────────────────────

    [Theory]
    [InlineData(true, new string[0], new[] { "password" })]
    [InlineData(false, new[] { "google" }, new[] { "google" })]
    [InlineData(true, new[] { "google" }, new[] { "password", "google" })]
    [InlineData(false, new[] { "apple", "google" }, new[] { "google", "apple" })]
    [InlineData(false, new string[0], new string[0])]                        // signed up with Google before D51, not signed in since
    [InlineData(false, new[] { "github" }, new string[0])]                  // a provider the app doesn't sign in with is never listed
    public async Task GetMyAccount_ListsHowTheAccountSignsIn(bool hasPassword, string[] providers, string[] expected)
    {
        _identity.HasPasswordAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns(hasPassword);
        _identity.GetLoginProvidersAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns(providers);

        MyAccountResponse response = await new GetMyAccountHandler(_user, _identity).Handle(new GetMyAccountQuery(), default);

        response.Email.Should().Be(Email);
        response.HasPassword.Should().Be(hasPassword);
        response.SignInMethods.Should().Equal(expected);
    }

    [Fact]
    public async Task GetMyAccount_ForAMissingUser_Is404()
    {
        _identity.GetUserEmailAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns((string?)null);

        Func<Task> act = () => new GetMyAccountHandler(_user, _identity).Handle(new GetMyAccountQuery(), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public void MyAccountResponse_HasNoFieldForAProviderAccountId()
    {
        typeof(MyAccountResponse).GetProperties().Select(p => p.Name).Should().BeEquivalentTo("Email", "HasPassword", "SignInMethods", "EmailConfirmed");
        new GetMyAccountValidator().ShouldBeValid(new GetMyAccountQuery());
    }

    // ── POST account/reauth/nonce (AS3) ─────────────────────────────────────────

    [Fact]
    public async Task IssueNonce_GivesTheCurrentUserANonceForThatAction()
    {
        ReauthNonceResponse response = await new IssueReauthNonceHandler(_user, _proofs).Handle(new IssueReauthNonceCommand("change-email"), default);

        response.ExpiresAt.Should().Be(Now.UtcDateTime.AddMinutes(5));
        (await _proofs.ConsumeNonceAsync(Guid.NewGuid(), "change-email", response.Nonce, default)).Should().BeFalse();
        (await _proofs.ConsumeNonceAsync(_user.UserId, "delete-account", response.Nonce, default)).Should().BeFalse();
        (await _proofs.ConsumeNonceAsync(_user.UserId, "change-email", response.Nonce, default)).Should().BeTrue();
    }

    [Theory]
    [InlineData("delete-account")]
    [InlineData("change-email")]
    [InlineData("set-password")]
    public void TheValidators_AcceptTheThreeActions(string action)
    {
        new IssueReauthNonceValidator().ShouldBeValid(new IssueReauthNonceCommand(action));
        new RequestAccountActionLinkValidator().ShouldBeValid(new RequestAccountActionLinkCommand(action));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Delete-Account")]
    [InlineData("delete-account ")]
    [InlineData("transfer-account")]
    public void TheValidators_RefuseAnythingElse(string action)
    {
        new IssueReauthNonceValidator().ShouldFailOn(new IssueReauthNonceCommand(action), "Action")
            .Errors.Should().Contain(e => e.ErrorMessage == AccountActions.UnknownActionMessage);
        new RequestAccountActionLinkValidator().ShouldFailOn(new RequestAccountActionLinkCommand(action), "Action");
    }

    // ── POST account/action-links (AS4) ─────────────────────────────────────────

    private RequestAccountActionLinkHandler LinkHandler() => new(_user, _identity, _proofs, _renderer, _notifications, _settings, _logs);

    private string SentUrl() =>
        (string)_renderer.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IEmailRenderer.RenderAccountActionLink)).GetArguments()[1]!;

    [Theory]
    [InlineData("delete-account", "/account/delete", "Confirm deleting your SynthCrate account")]
    [InlineData("change-email", "/account/change-email", "Confirm changing your SynthCrate email")]
    [InlineData("set-password", "/account/set-password", "Confirm setting a SynthCrate password")]
    public async Task ALink_GoesToTheAccountsCurrentAddress_AndOpensTheActionsPage(string action, string path, string subject)
    {
        await LinkHandler().Handle(new RequestAccountActionLinkCommand(action), default);

        await _notifications.Received(1).SendEmailAsync(Email, subject, Arg.Any<string>(), Arg.Any<CancellationToken>());
        string url = SentUrl();
        url.Should().StartWith($"https://synthcrate.test{path}?confirm=");
        string token = Uri.UnescapeDataString(url[(url.IndexOf("?confirm=", StringComparison.Ordinal) + 9)..]);

        // The token in the mail is the one that confirms this action for this user, once.
        (await _proofs.ConsumeActionLinkAsync(_user.UserId, action, token, default)).Should().Be(ActionLinkOutcome.Confirmed);
        (await _proofs.ConsumeActionLinkAsync(_user.UserId, action, token, default)).Should().Be(ActionLinkOutcome.Invalid);
        _logs.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task AnAccountWithAPassword_GetsNoMail_AndTheSameAnswer()
    {
        _identity.HasPasswordAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns(true);

        await LinkHandler().Handle(new RequestAccountActionLinkCommand("delete-account"), default);

        await _notifications.DidNotReceiveWithAnyArgs().SendEmailAsync(default!, default!, default!, default);
        _logs.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task TheFourthRequestInAnHour_Is429_WithTheTimeLeft_AndSendsNothing()
    {
        for (int i = 0; i < 3; i++) await LinkHandler().Handle(new RequestAccountActionLinkCommand("delete-account"), default);
        _clock.Advance(TimeSpan.FromMinutes(10));
        _notifications.ClearReceivedCalls();

        Func<Task> act = () => LinkHandler().Handle(new RequestAccountActionLinkCommand("change-email"), default);

        TooManyAttemptsException refused = (await act.Should().ThrowAsync<TooManyAttemptsException>()).Which;
        refused.Message.Should().Be(RequestAccountActionLinkHandler.TooManyLinksMessage);
        refused.RetryAfter.Should().Be(TimeSpan.FromMinutes(50));
        await _notifications.DidNotReceiveWithAnyArgs().SendEmailAsync(default!, default!, default!, default);

        _clock.Advance(TimeSpan.FromMinutes(50));
        await LinkHandler().Handle(new RequestAccountActionLinkCommand("change-email"), default);
        await _notifications.Received(1).SendEmailAsync(Email, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RequestsFromAnAccountWithAPassword_CountTowardTheAllowanceToo()
    {
        _identity.HasPasswordAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns(true);
        for (int i = 0; i < 3; i++) await LinkHandler().Handle(new RequestAccountActionLinkCommand("delete-account"), default);

        Func<Task> act = () => LinkHandler().Handle(new RequestAccountActionLinkCommand("delete-account"), default);

        await act.Should().ThrowAsync<TooManyAttemptsException>();
    }

    [Fact]
    public async Task AFailedSend_AnswersTheSame_AndLogsTheUserIdAndTheErrorsTypeOnly()
    {
        _notifications.SendEmailAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException($"550 mailbox {Email} unavailable"));

        await LinkHandler().Handle(new RequestAccountActionLinkCommand("delete-account"), default);

        (Microsoft.Extensions.Logging.LogLevel level, string message) = _logs.Entries.Single();
        level.Should().Be(Microsoft.Extensions.Logging.LogLevel.Warning);
        message.Should().Contain(_user.UserId.ToString()).And.Contain("delete-account").And.Contain(nameof(InvalidOperationException));
        message.Should().NotContain(Email).And.NotContain("550");
        string token = Uri.UnescapeDataString(SentUrl().Split("?confirm=")[1]);
        message.Should().NotContain(token);
    }

    [Fact]
    public async Task AMissingUser_GetsTheSameAnswer_AndNoMail()
    {
        _identity.GetUserEmailAsync(_user.UserId, Arg.Any<CancellationToken>()).Returns((string?)null);

        await LinkHandler().Handle(new RequestAccountActionLinkCommand("delete-account"), default);

        await _notifications.DidNotReceiveWithAnyArgs().SendEmailAsync(default!, default!, default!, default);
    }

    // ── AccountActions ──────────────────────────────────────────────────────────

    [Fact]
    public void TheThreeActions_AndTheirPages()
    {
        AccountActions.All.Should().BeEquivalentTo("delete-account", "change-email", "set-password");
        AccountActions.PagePath("delete-account").Should().Be("/account/delete");
        AccountActions.PagePath("change-email").Should().Be("/account/change-email");
        AccountActions.PagePath("set-password").Should().Be("/account/set-password");
    }
}
