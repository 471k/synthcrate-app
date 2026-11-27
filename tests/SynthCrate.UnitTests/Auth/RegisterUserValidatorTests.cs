using FluentAssertions;
using FluentValidation.Results;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Application.Auth.Validators;
using SynthCrate.Contracts.Requests;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Auth;

public class RegisterUserValidatorTests
{
    private readonly RegisterUserValidator _sut = new();

    [Fact]
    public void Validate_ListenerRole_IsValid()
    {
        ValidationResult result = _sut.Validate(Command("user@example.com", "Password1!", "listener"));
        result.Errors.Should().NotContain(e => e.PropertyName == "Request.Role");
    }

    // Regression guard: this is a public [AllowAnonymous] endpoint. "creator" and "admin"
    // must never be self-registerable here, or any caller could mint a platform-admin
    // (admin) or attach a rogue artist account to an arbitrary studio.
    // "label_manager" was studio self-registration, gone with the studios (P2).
    [Theory]
    [InlineData("creator")]
    [InlineData("admin")]
    [InlineData("label_manager")]
    public void Validate_PrivilegedRole_FailsOnRole(string role)
    {
        _sut.ShouldFailOn(Command("u@example.com", "Password1!", role), "Request.Role");
    }

    [Fact]
    public void Validate_ValidCommand_IsValid()
    {
        _sut.ShouldBeValid(ValidCommand());
    }

    [Fact]
    public void Validate_EmptyEmail_FailsOnEmail()
    {
        _sut.ShouldFailOn(Command("", "Password1!", "listener"), "Request.Email");
    }

    [Theory]
    [InlineData("notanemail")]
    [InlineData("bad@")]
    public void Validate_InvalidEmailFormat_FailsOnEmail(string email)
    {
        _sut.ShouldFailOn(Command(email, "Password1!", "listener"), "Request.Email");
    }

    [Fact]
    public void Validate_EmptyPassword_FailsOnPassword()
    {
        _sut.ShouldFailOn(Command("u@example.com", "", "listener"), "Request.Password");
    }

    [Fact]
    public void Validate_PasswordTooShort_FailsOnPassword()
    {
        _sut.ShouldFailOn(Command("u@example.com", "Pass1!", "listener"), "Request.Password");
    }

    [Fact]
    public void Validate_PasswordExactlyEightChars_DoesNotFailOnPassword()
    {
        ValidationResult result = _sut.Validate(Command("u@example.com", "Pass1234", "listener"));
        result.Errors.Should().NotContain(e => e.PropertyName == "Request.Password");
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("superuser")]
    [InlineData("")]
    public void Validate_InvalidRole_FailsOnRole(string role)
    {
        _sut.ShouldFailOn(Command("u@example.com", "Password1!", role), "Request.Role");
    }

    [Theory]
    [InlineData("LISTENER")]
    [InlineData("Listener")]
    public void Validate_RoleCaseInsensitive_IsValid(string role)
    {
        ValidationResult result = _sut.Validate(Command("u@example.com", "Password1!", role));
        result.Errors.Should().NotContain(e => e.PropertyName == "Request.Role");
    }

    [Fact]
    public void Validate_ListenerWithFirstName_IsValid()
    {
        _sut.ShouldBeValid(new RegisterUserCommand(new RegisterUserRequest("u@example.com", "Password1!", "listener", "Ana")));
    }

    private static RegisterUserCommand ValidCommand() =>
        Command("user@example.com", "Password1!", "listener");

    private static RegisterUserCommand Command(string email, string password, string role) =>
        new(new RegisterUserRequest(email, password, role));
}
