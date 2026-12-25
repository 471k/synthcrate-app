using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.UnitTests.Auth;

/// <summary>D68 (SE2): renewal through the session service. Rotation itself is tested on the database.</summary>
public class RefreshTokenHandlerTests
{
    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();
    private readonly IUserSessionService _sessions = Substitute.For<IUserSessionService>();
    private readonly RenewedSession _renewed = new(Guid.NewGuid(), Guid.NewGuid(), "new.refresh.token");

    private Task<AuthResponse> RenewAsync(string token = "valid.token") =>
        new RefreshTokenHandler(_sessions, _identity).Handle(new RefreshTokenCommand(new RefreshTokenRequest(token)), default);

    [Fact]
    public async Task Handle_ValidRefreshToken_ReturnsNewTokens_ForTheSameSession()
    {
        _sessions.RenewAsync("valid.token", Arg.Any<CancellationToken>()).Returns(_renewed);
        _identity.CreateAccessTokenAsync(_renewed.UserId, _renewed.SessionId, Arg.Any<CancellationToken>()).Returns("new.access.token");

        AuthResponse result = await RenewAsync();

        result.AccessToken.Should().Be("new.access.token");
        result.RefreshToken.Should().Be("new.refresh.token");
        result.TokenType.Should().Be("Bearer");
    }

    [Fact]
    public async Task Handle_ARefusedToken_ThrowsTheMessageTheClientDependsOn()
    {
        _sessions.RenewAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((RenewedSession?)null);

        Func<Task> act = () => RenewAsync("bad.token");

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage("Invalid refresh token.");
        await _identity.DidNotReceiveWithAnyArgs().CreateAccessTokenAsync(default, default, default);
    }

    [Fact]
    public async Task Handle_ABlockedAccount_IsRefused_AndItsSessionEnds()
    {
        _sessions.RenewAsync("valid.token", Arg.Any<CancellationToken>()).Returns(_renewed);
        _identity.CreateAccessTokenAsync(default, default, default).ReturnsForAnyArgs((string?)null);

        Func<Task> act = () => RenewAsync();

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage("Invalid refresh token.");
        await _sessions.Received(1).EndAsync(_renewed.UserId, _renewed.SessionId, SessionEndReason.AccountBlocked, Arg.Any<CancellationToken>());
    }
}
