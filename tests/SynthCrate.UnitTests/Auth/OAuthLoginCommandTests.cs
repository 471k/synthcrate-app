using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SynthCrate.Application.Account;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.UnitTests.Auth;

public class OAuthLoginCommandTests
{
    private const string Email = "user@example.com";
    private const string Sub = "provider-account-1";

    private readonly IOAuthTokenValidator _validator = Substitute.For<IOAuthTokenValidator>();
    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();
    private readonly IUserSessionService _sessions = Substitute.For<IUserSessionService>();
    private readonly IEmailRenderer _renderer = Substitute.For<IEmailRenderer>();
    private readonly INotificationService _notifications = Substitute.For<INotificationService>();
    private readonly ILogger<OAuthLoginHandler> _logger = Substitute.For<ILogger<OAuthLoginHandler>>();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _sessionId = Guid.NewGuid();

    private OAuthLoginHandler CreateSut() => new(
        _validator, _identity, _sessions, new AccountNotices(_renderer, _notifications, NullLogger<AccountNotices>.Instance), _logger);

    private static OAuthUserInfo Info(string email = Email, bool verified = true, string? firstName = "Rui") =>
        new(email, Sub, firstName, verified, DateTime.UtcNow, null);

    private void GoogleTokenIs(OAuthUserInfo info) =>
        _validator.ValidateGoogleTokenAsync("google-token", Arg.Any<CancellationToken>()).Returns(info);

    /// <summary>The account exists, its email is confirmed and it may sign in.</summary>
    private void AccountExists()
    {
        _identity.IsEmailConfirmedAsync(_userId, Arg.Any<CancellationToken>()).Returns(true);
        _identity.CanSignInAsync(_userId, Arg.Any<CancellationToken>()).Returns(true);
        _sessions.StartAsync(_userId, Arg.Any<CancellationToken>()).Returns(new StartedSession(_sessionId, "refresh-token"));
        _identity.CreateAccessTokenAsync(_userId, _sessionId, Arg.Any<CancellationToken>()).Returns("access-token");
        _identity.AddLoginAsync(_userId, Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    private Task<AuthResponse> SignInWithGoogleAsync() =>
        CreateSut().Handle(new OAuthLoginCommand(new OAuthLoginRequest("google", "google-token")), default);

    [Fact]
    public async Task Handle_GoogleHappyPath_ReturnsAuthResponse()
    {
        GoogleTokenIs(Info());
        _identity.GetUserIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(_userId);
        AccountExists();

        AuthResponse response = await SignInWithGoogleAsync();

        response.AccessToken.Should().Be("access-token");
        response.RefreshToken.Should().Be("refresh-token");
    }

    [Fact]
    public async Task Handle_AppleHappyPath_ReturnsAuthResponse_AndStoresTheAppleLogin()
    {
        _validator.ValidateAppleTokenAsync("apple-token", Arg.Any<CancellationToken>()).Returns(Info());
        _identity.GetUserIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(_userId);
        AccountExists();

        AuthResponse response = await CreateSut().Handle(
            new OAuthLoginCommand(new OAuthLoginRequest("apple", "apple-token")), default);

        response.AccessToken.Should().Be("access-token");
        await _identity.Received(1).AddLoginAsync(_userId, "apple", Sub, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_UnknownProvider_ThrowsBusinessRuleViolationException()
    {
        Func<Task> act = () => CreateSut().Handle(
            new OAuthLoginCommand(new OAuthLoginRequest("facebook", "token")), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>();
    }

    [Fact]
    public async Task Handle_NoAccountFound_ThrowsBusinessRuleViolationException()
    {
        GoogleTokenIs(Info("nobody@example.com", firstName: null));

        Func<Task> act = SignInWithGoogleAsync;

        await act.Should().ThrowAsync<NoOAuthAccountException>()
            .WithMessage("*No account found*");
    }

    // D53 (A2): a token the validator refuses is the generic 422, not a 500.
    [Theory]
    [InlineData("google")]
    [InlineData("apple")]
    public async Task Handle_InvalidIdToken_IsTheGeneric422(string provider)
    {
        _validator.ValidateGoogleTokenAsync("bad-token", Arg.Any<CancellationToken>())
            .Returns<Task<OAuthUserInfo>>(_ => throw new InvalidOperationException("Invalid Google ID token."));
        _validator.ValidateAppleTokenAsync("bad-token", Arg.Any<CancellationToken>())
            .Returns<Task<OAuthUserInfo>>(_ => throw new InvalidOperationException("Invalid Apple ID token."));

        Func<Task> act = () => CreateSut().Handle(
            new OAuthLoginCommand(new OAuthLoginRequest(provider, "bad-token")), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(OAuthLoginHandler.GenericFailureMessage);
        await _identity.DidNotReceiveWithAnyArgs().FindUserIdByLoginAsync(default!, default!, default);
    }

    // ── D51 (AS1): the email is trusted only when the provider verified it ──────

    [Fact]
    public async Task Handle_UnverifiedEmail_IsRefused_BeforeAnyAccountIsLookedUp()
    {
        GoogleTokenIs(Info(verified: false));
        _identity.GetUserIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(_userId);
        AccountExists();

        Func<Task> act = SignInWithGoogleAsync;

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(OAuthLoginHandler.GenericFailureMessage);
        await _identity.DidNotReceiveWithAnyArgs().FindUserIdByLoginAsync(default!, default!, default);
        await _identity.DidNotReceiveWithAnyArgs().GetUserIdByEmailAsync(default!, default);
        await _sessions.DidNotReceiveWithAnyArgs().StartAsync(default, default);
    }

    // ── D51 (PD112, AC3): the provider's account id first, then the verified email ──

    [Fact]
    public async Task Handle_FirstSignInOfAnEmailAccount_StoresTheLogin()
    {
        GoogleTokenIs(Info());
        _identity.GetUserIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(_userId);
        _identity.GetLoginMatchAsync(_userId, "google", Sub, Arg.Any<CancellationToken>()).Returns(ExternalLoginMatch.None);
        AccountExists();

        await SignInWithGoogleAsync();

        await _identity.Received(1).AddLoginAsync(_userId, "google", Sub, Arg.Any<CancellationToken>());
    }

    // ── D68 (SE7, SE8): an unconfirmed account is taken over, a confirmed one only linked ──

    [Fact]
    public async Task Handle_FirstSignInOnAnUnconfirmedAccount_TakesItOver_AndTellsTheOwner()
    {
        GoogleTokenIs(Info());
        _identity.GetUserIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(_userId);
        AccountExists();
        _identity.IsEmailConfirmedAsync(_userId, Arg.Any<CancellationToken>()).Returns(false);
        _identity.TakeOverUnconfirmedAccountAsync(_userId, "google", Sub, Arg.Any<CancellationToken>()).Returns(true);

        await SignInWithGoogleAsync();

        await _identity.DidNotReceiveWithAnyArgs().AddLoginAsync(default, default!, default!, default);
        await _notifications.Received(1).SendEmailAsync(Email, AccountNotices.TakenOverSubject, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ATakeOverThatChangedNothing_IsRefused_AndStartsNoSession()
    {
        GoogleTokenIs(Info());
        _identity.GetUserIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(_userId);
        AccountExists();
        _identity.IsEmailConfirmedAsync(_userId, Arg.Any<CancellationToken>()).Returns(false);

        Func<Task> act = SignInWithGoogleAsync;

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(OAuthLoginHandler.GenericFailureMessage);
        await _sessions.DidNotReceiveWithAnyArgs().StartAsync(default, default);
        await _notifications.DidNotReceiveWithAnyArgs().SendEmailAsync(default!, default!, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ANoticeThatCannotBeSent_NeverStopsTheSignIn()
    {
        GoogleTokenIs(Info());
        _identity.GetUserIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(_userId);
        AccountExists();
        _notifications.SendEmailAsync(default!, default!, default!, Arg.Any<CancellationToken>())
            .ReturnsForAnyArgs<Task>(_ => throw new InvalidOperationException("The mail server is down."));

        (await SignInWithGoogleAsync()).AccessToken.Should().Be("access-token");
        await _identity.Received(1).AddLoginAsync(_userId, "google", Sub, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_AccountFoundByItsStoredLogin_SignsIn_WhateverEmailTheTokenHas()
    {
        GoogleTokenIs(Info("old-address@example.com"));
        _identity.FindUserIdByLoginAsync("google", Sub, Arg.Any<CancellationToken>()).Returns(_userId);
        AccountExists();

        AuthResponse response = await SignInWithGoogleAsync();

        response.AccessToken.Should().Be("access-token");
        await _sessions.Received(1).StartAsync(_userId, Arg.Any<CancellationToken>());
        await _identity.DidNotReceiveWithAnyArgs().GetUserIdByEmailAsync(default!, default);
        await _identity.DidNotReceiveWithAnyArgs().AddLoginAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task Handle_AccountLinkedToAnotherProviderAccount_IsRefused_AndGainsNoLogin()
    {
        GoogleTokenIs(Info());
        _identity.GetUserIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(_userId);
        _identity.GetLoginMatchAsync(_userId, "google", Sub, Arg.Any<CancellationToken>()).Returns(ExternalLoginMatch.Different);
        AccountExists();

        Func<Task> act = SignInWithGoogleAsync;

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(OAuthLoginHandler.GenericFailureMessage);
        await _sessions.DidNotReceiveWithAnyArgs().StartAsync(default, default);
        await _identity.DidNotReceiveWithAnyArgs().AddLoginAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task Handle_ALockedOutAccount_IsRefused_AndGainsNoLogin()
    {
        GoogleTokenIs(Info());
        _identity.GetUserIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(_userId);
        _identity.CanSignInAsync(_userId, Arg.Any<CancellationToken>()).Returns(false);

        Func<Task> act = SignInWithGoogleAsync;

        // D68 (SE13): the same sentence, but never the kind that makes the page offer a second account.
        await act.Should().ThrowExactlyAsync<BusinessRuleViolationException>().WithMessage("*No account found*");
        await _identity.DidNotReceiveWithAnyArgs().AddLoginAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task Handle_ARefusal_LogsTheUserIdOnly_NeverTheEmailOrTheProviderAccountId()
    {
        GoogleTokenIs(Info());
        _identity.GetUserIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(_userId);
        _identity.GetLoginMatchAsync(_userId, "google", Sub, Arg.Any<CancellationToken>()).Returns(ExternalLoginMatch.Different);

        Func<Task> act = SignInWithGoogleAsync;
        await act.Should().ThrowAsync<BusinessRuleViolationException>();

        List<string> logged = _logger.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(ILogger.Log))
            .Select(c => c.GetArguments()[2]?.ToString() ?? string.Empty)
            .ToList();
        logged.Should().ContainSingle().Which.Should().Contain(_userId.ToString());
        logged.Should().NotContain(l => l.Contains(Email) || l.Contains(Sub));
    }
}
