using FluentAssertions;
using FluentValidation.Results;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Application.Auth.Validators;
using SynthCrate.Contracts.Requests;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Auth;

public class RegisterOAuthUserValidatorTests
{
    private readonly RegisterOAuthUserValidator _sut = new();

    [Fact]
    public void Validate_ListenerRole_IsValid()
    {
        ValidationResult result = _sut.Validate(Command("google", "token", "listener"));
        result.Errors.Should().NotContain(e => e.PropertyName == "Request.Role");
    }

    // Same regression guard as RegisterUserValidatorTests: this is a public
    // [AllowAnonymous] endpoint. "creator" and "admin" must never be self-registerable
    // here via OAuth either.
    // "label_manager" was studio self-registration, gone with the studios (P2).
    [Theory]
    [InlineData("creator")]
    [InlineData("admin")]
    [InlineData("label_manager")]
    public void Validate_PrivilegedRole_FailsOnRole(string role)
    {
        _sut.ShouldFailOn(Command("google", "token", role), "Request.Role");
    }

    [Fact]
    public void Validate_ValidCommand_IsValid()
    {
        _sut.ShouldBeValid(Command("google", "token", "listener"));
    }

    private static RegisterOAuthUserCommand Command(string provider, string idToken, string role) =>
        new(new RegisterOAuthUserRequest(provider, idToken, role));
}
