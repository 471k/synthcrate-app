using FluentAssertions;
using FluentValidation.Results;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Application.Auth.Validators;
using SynthCrate.Contracts.Requests;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Auth;

public class OAuthLoginValidatorTests
{
    private readonly OAuthLoginValidator _sut = new();

    [Theory]
    [InlineData("google")]
    [InlineData("apple")]
    public void Validate_AllowedProvider_IsValid(string provider)
    {
        ValidationResult result = _sut.Validate(Command(provider, "some-token"));
        result.Errors.Should().NotContain(e => e.PropertyName == "Request.Provider");
    }

    [Theory]
    [InlineData("facebook")]
    [InlineData("")]
    public void Validate_DisallowedProvider_FailsOnProvider(string provider)
    {
        _sut.ShouldFailOn(Command(provider, "some-token"), "Request.Provider");
    }

    [Fact]
    public void Validate_EmptyIdToken_FailsOnIdToken()
    {
        _sut.ShouldFailOn(Command("google", ""), "Request.IdToken");
    }

    [Fact]
    public void Validate_ValidCommand_IsValid()
    {
        _sut.ShouldBeValid(Command("google", "some-token"));
    }

    private static OAuthLoginCommand Command(string provider, string idToken) =>
        new(new OAuthLoginRequest(provider, idToken));
}
