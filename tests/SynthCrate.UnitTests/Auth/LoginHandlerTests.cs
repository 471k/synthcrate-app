using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SynthCrate.Application.Account;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Application.Auth.SignIn;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.UnitTests.Auth;

public class LoginHandlerTests
{
    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();
    private readonly IUserSessionService _sessions = Substitute.For<IUserSessionService>();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _sessionId = Guid.NewGuid();

    private readonly ISignInAttempts _attempts = Substitute.For<ISignInAttempts>();
    private readonly INotificationService _notifications = Substitute.For<INotificationService>();

    private LoginHandler CreateSut() => new(
        _identity, _sessions, _attempts,
        new AccountNotices(Substitute.For<IEmailRenderer>(), _notifications, NullLogger<AccountNotices>.Instance));

    private Task<AuthResponse> SignInAsync(string password) =>
        CreateSut().Handle(new LoginCommand(new LoginRequest("user@example.com", password)), default);

    // ── D68 (SE10) ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(1, "Wait 1 minute, or")]
    [InlineData(61, "Wait 2 minutes, or")]
    [InlineData(900, "Wait 15 minutes, or")]
    public async Task Handle_WhileBlocked_AnswersTooManyAttempts_WithoutCheckingThePassword(int seconds, string expected)
    {
        PasswordIsRight();
        _attempts.BeginAsync("user@example.com", Arg.Any<CancellationToken>()).Returns(TimeSpan.FromSeconds(seconds));

        Func<Task> act = () => SignInAsync("password123");

        (await act.Should().ThrowAsync<TooManyAttemptsException>().WithMessage($"*{expected}*"))
            .Which.RetryAfter.Should().Be(TimeSpan.FromSeconds(seconds));
        await _identity.DidNotReceiveWithAnyArgs().LoginAsync(default!, default!);
        await _attempts.DidNotReceiveWithAnyArgs().FailedAsync(default!, default);
    }

    [Fact]
    public async Task Handle_TheRightPassword_ClearsTheCount()
    {
        PasswordIsRight();
        _identity.CreateAccessTokenAsync(_userId, _sessionId, Arg.Any<CancellationToken>()).Returns("jwt");

        await SignInAsync("password123");

        await _attempts.Received(1).SucceededAsync("user@example.com", Arg.Any<CancellationToken>());
        await _attempts.DidNotReceiveWithAnyArgs().FailedAsync(default!, default);
    }

    [Theory]
    [InlineData(true, true, true, 1)]
    [InlineData(true, true, false, 0)]   // blocked by an admin or erased
    [InlineData(true, false, false, 0)]  // nobody has this address
    [InlineData(false, true, true, 0)]   // not the last try, or told already today
    public async Task Handle_AWrongPassword_TellsTheOwnerOnlyWhenDue(bool due, bool exists, bool maySignIn, int mails)
    {
        _identity.LoginAsync(Arg.Any<string>(), Arg.Any<string>()).Returns((false, Guid.Empty, "Invalid credentials."));
        _attempts.FailedAsync("user@example.com", Arg.Any<CancellationToken>()).Returns(due);
        _identity.GetUserIdByEmailAsync("user@example.com", Arg.Any<CancellationToken>()).Returns(exists ? _userId : null);
        _identity.CanSignInAsync(_userId, Arg.Any<CancellationToken>()).Returns(maySignIn);

        Func<Task> act = () => SignInAsync("wrong");

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage("Invalid credentials.");
        await _notifications.Received(mails).SendEmailAsync(
            "user@example.com", AccountNotices.SignInBlockedSubject, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    private void PasswordIsRight()
    {
        _identity.LoginAsync("user@example.com", "password123").Returns((true, _userId, (string?)null));
        _sessions.StartAsync(_userId, Arg.Any<CancellationToken>()).Returns(new StartedSession(_sessionId, "refresh.token.here"));
    }

    [Fact]
    public async Task Handle_ValidCredentials_StartsASession_AndReturnsItsTokens()
    {
        PasswordIsRight();
        _identity.CreateAccessTokenAsync(_userId, _sessionId, Arg.Any<CancellationToken>()).Returns("jwt.token.here");

        AuthResponse result = await CreateSut().Handle(
            new LoginCommand(new LoginRequest("user@example.com", "password123")), default);

        result.AccessToken.Should().Be("jwt.token.here");
        result.RefreshToken.Should().Be("refresh.token.here");
        result.TokenType.Should().Be("Bearer");
        await _identity.Received(1).LoginAsync("user@example.com", "password123");
    }

    [Theory]
    [InlineData("Invalid credentials.")]
    [InlineData(null)]
    public async Task Handle_InvalidCredentials_Throws_AndStartsNoSession(string? error)
    {
        _identity.LoginAsync(Arg.Any<string>(), Arg.Any<string>()).Returns((false, Guid.Empty, error));

        Func<Task> act = () => CreateSut().Handle(
            new LoginCommand(new LoginRequest("bad@example.com", "wrongpass")), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage("Invalid credentials.");
        await _sessions.DidNotReceiveWithAnyArgs().StartAsync(default, default);
    }

    [Fact]
    public async Task Handle_AnAccountBlockedInBetween_GetsNoTokens_AndNoOpenSession()
    {
        PasswordIsRight();
        _identity.CreateAccessTokenAsync(_userId, _sessionId, Arg.Any<CancellationToken>()).Returns((string?)null);

        Func<Task> act = () => CreateSut().Handle(
            new LoginCommand(new LoginRequest("user@example.com", "password123")), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage("Invalid credentials.");
        await _sessions.Received(1).EndAsync(_userId, _sessionId, SessionEndReason.AccountBlocked, Arg.Any<CancellationToken>());
    }
}
