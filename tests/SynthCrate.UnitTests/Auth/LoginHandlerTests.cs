using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Auth.Commands;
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

    private LoginHandler CreateSut() => new(_identity, _sessions);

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
