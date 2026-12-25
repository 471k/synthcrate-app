using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.UnitTests.Auth;

public class RegisterOAuthUserCommandTests
{
    private readonly IOAuthTokenValidator _validator = Substitute.For<IOAuthTokenValidator>();
    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();
    private readonly Guid _userId = Guid.NewGuid();

    private RegisterOAuthUserHandler CreateSut() =>
        new(_validator, _identity, Substitute.For<ILogger<RegisterOAuthUserHandler>>());

    private void ValidatorReturns(string email, string? firstName = "Rui", bool verified = true) =>
        _validator.ValidateGoogleTokenAsync("google-token", Arg.Any<CancellationToken>())
            .Returns(new OAuthUserInfo(email, "sub-1", firstName, verified, DateTime.UtcNow, null));

    private Task SignUpAsync() => CreateSut().Handle(
        new RegisterOAuthUserCommand(new RegisterOAuthUserRequest("google", "google-token", "listener")), default);

    private void IdentitySucceeds() =>
        _identity.CreateOAuthUserAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>())
                 .Returns((true, _userId, Array.Empty<string>()));

    [Fact]
    public async Task Handle_ListenerRole_DoesNotThrow()
    {
        ValidatorReturns("listener@example.com");
        IdentitySucceeds();

        Func<Task> act = () => CreateSut().Handle(
            new RegisterOAuthUserCommand(new RegisterOAuthUserRequest("google", "google-token", "listener")),
            default);

        await act.Should().NotThrowAsync();
    }

    // D53 (A2): a token the validator refuses is the generic 422, not a 500, and creates nothing.
    [Theory]
    [InlineData("google")]
    [InlineData("apple")]
    public async Task Handle_InvalidIdToken_IsTheGeneric422_AndCreatesNoAccount(string provider)
    {
        _validator.ValidateGoogleTokenAsync("bad-token", Arg.Any<CancellationToken>())
            .Returns<Task<OAuthUserInfo>>(_ => throw new InvalidOperationException("Invalid Google ID token."));
        _validator.ValidateAppleTokenAsync("bad-token", Arg.Any<CancellationToken>())
            .Returns<Task<OAuthUserInfo>>(_ => throw new InvalidOperationException("Invalid Apple ID token."));

        Func<Task> act = () => CreateSut().Handle(
            new RegisterOAuthUserCommand(new RegisterOAuthUserRequest(provider, "bad-token", "listener")), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(OAuthLoginHandler.GenericFailureMessage);
        await _identity.DidNotReceiveWithAnyArgs().CreateOAuthUserAsync(default!, default!, default);
    }

    [Fact]
    public async Task Handle_IdentityFailure_ThrowsBusinessRuleViolationException()
    {
        ValidatorReturns("listener@example.com");
        _identity.CreateOAuthUserAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>())
                 .Returns((false, Guid.Empty, new[] { "Email already taken." }));

        Func<Task> act = () => CreateSut().Handle(
            new RegisterOAuthUserCommand(new RegisterOAuthUserRequest("google", "google-token", "listener")),
            default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>()
            .WithMessage("*Email already taken*");
    }

    [Fact]
    public async Task Handle_UnknownProvider_ThrowsBusinessRuleViolationException()
    {
        Func<Task> act = () => CreateSut().Handle(
            new RegisterOAuthUserCommand(new RegisterOAuthUserRequest("facebook", "token", "listener")),
            default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>();
    }

    // ── D51 (AS1, PD112) ────────────────────────────────────────────────────────

    [Fact]
    public async Task Handle_UnverifiedEmail_IsRefused_AndNoAccountIsCreated()
    {
        ValidatorReturns("listener@example.com", verified: false);
        IdentitySucceeds();

        Func<Task> act = SignUpAsync;

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(OAuthLoginHandler.GenericFailureMessage);
        await _identity.DidNotReceiveWithAnyArgs().CreateOAuthUserAsync(default!, default!, default);
    }

    [Fact]
    public async Task Handle_NewAccount_StoresTheProviderLogin()
    {
        ValidatorReturns("listener@example.com");
        IdentitySucceeds();

        await SignUpAsync();

        await _identity.Received(1).AddLoginAsync(_userId, "google", "sub-1", Arg.Any<CancellationToken>());
    }

    // D68: Identity's own refusal would repeat the address.
    [Fact]
    public async Task Handle_AnAddressThatAlreadyHasAnAccount_IsToldToSignIn_AndNoSecondAccountIsCreated()
    {
        ValidatorReturns("listener@example.com");
        _identity.GetUserIdByEmailAsync("listener@example.com", Arg.Any<CancellationToken>()).Returns(Guid.NewGuid());
        IdentitySucceeds();

        Func<Task> act = SignUpAsync;

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(RegisterOAuthUserHandler.AlreadyRegisteredMessage);
        await _identity.DidNotReceiveWithAnyArgs().CreateOAuthUserAsync(default!, default!, default);
    }

    [Fact]
    public async Task Handle_AProviderAccountThatAlreadyHasAnAccount_IsToldToSignIn_AndNoSecondAccountIsCreated()
    {
        ValidatorReturns("address-google-knows@example.com");
        _identity.FindUserIdByLoginAsync("google", "sub-1", Arg.Any<CancellationToken>()).Returns(Guid.NewGuid());
        IdentitySucceeds();

        Func<Task> act = SignUpAsync;

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(RegisterOAuthUserHandler.AlreadyRegisteredMessage);
        await _identity.DidNotReceiveWithAnyArgs().CreateOAuthUserAsync(default!, default!, default);
    }
}
