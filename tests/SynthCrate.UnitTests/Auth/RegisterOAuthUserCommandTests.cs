using FluentAssertions;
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

    private RegisterOAuthUserHandler CreateSut() => new(_validator, _identity);

    private void ValidatorReturns(string email, string? firstName = "Rui") =>
        _validator.ValidateGoogleTokenAsync("google-token", Arg.Any<CancellationToken>())
            .Returns(new OAuthUserInfo(email, "sub-1", firstName));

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

}
