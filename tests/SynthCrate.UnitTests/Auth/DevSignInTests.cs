using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Auth;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Auth;

/// <summary>Local dev sign-in (2026-11-29): the handler, its validator and the gate that decides whether it is mapped.</summary>
public class DevSignInTests
{
    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();
    private readonly IUserSessionService _sessions = Substitute.For<IUserSessionService>();

    [Theory]
    [InlineData("listener", DevAccounts.ListenerEmail)]
    [InlineData("creator", DevAccounts.CreatorEmail)]
    [InlineData("admin", DevAccounts.AdminEmail)]
    public async Task Handle_SignsInAsTheDemoAccountOfTheRole(string role, string email)
    {
        Guid userId = Guid.NewGuid();
        Guid sessionId = Guid.NewGuid();
        _identity.GetUserIdByEmailAsync(email, Arg.Any<CancellationToken>()).Returns(userId);
        _identity.CanSignInAsync(userId, Arg.Any<CancellationToken>()).Returns(true);
        _sessions.StartAsync(userId, Arg.Any<CancellationToken>()).Returns(new StartedSession(sessionId, "refresh"));
        _identity.CreateAccessTokenAsync(userId, sessionId, Arg.Any<CancellationToken>()).Returns("access");

        AuthResponse result = await new DevSignInHandler(_identity, _sessions).Handle(
            new DevSignInCommand(new DevSignInRequest(role)), default);

        result.AccessToken.Should().Be("access");
        result.RefreshToken.Should().Be("refresh");
        await _identity.DidNotReceiveWithAnyArgs().LoginAsync(default!, default!);
    }

    [Fact]
    public async Task Handle_DemoAccountMissing_ThrowsAndStartsNoSession()
    {
        _identity.GetUserIdByEmailAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((Guid?)null);

        Func<Task> act = () => new DevSignInHandler(_identity, _sessions).Handle(
            new DevSignInCommand(new DevSignInRequest("creator")), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(DevSignInHandler.MissingAccountMessage);
        await _sessions.DidNotReceiveWithAnyArgs().StartAsync(default, default);
    }

    [Theory]
    [InlineData("listener")]
    [InlineData("creator")]
    [InlineData("admin")]
    public void Validator_AcceptsEveryDemoRole(string role) =>
        new DevSignInValidator().ShouldBeValid(new DevSignInCommand(new DevSignInRequest(role)));

    [Theory]
    [InlineData("")]
    [InlineData("label_manager")]
    [InlineData("Admin")]
    [InlineData("root")]
    public void Validator_RejectsAnythingElse(string role) =>
        new DevSignInValidator().ShouldFailOn(new DevSignInCommand(new DevSignInRequest(role)), "Request.Role");

    [Theory]
    [InlineData("Development", "true", true)]
    [InlineData("Development", "false", false)]
    [InlineData("Development", null, false)]
    [InlineData("Production", "true", false)]
    [InlineData("Staging", "true", false)]
    [InlineData("Testing", "true", false)]
    public void IsAllowed_OnlyInDevelopmentWithTheSwitchOn(string environmentName, string? enabled, bool expected)
    {
        IHostEnvironment environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [DevAuthEndpoints.ConfigKey] = enabled })
            .Build();

        DevAuthEndpoints.IsAllowed(environment, configuration).Should().Be(expected);
    }
}
