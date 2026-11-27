using SynthCrate.Application.Auth.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Auth;

public class RefreshTokenValidatorTests
{
    private readonly RefreshTokenValidator _validator = new();

    [Fact]
    public void Validate_ValidToken_Passes()
    {
        _validator.ShouldBeValid(new RefreshTokenCommand(new RefreshTokenRequest("some.valid.token")));
    }

    [Fact]
    public void Validate_EmptyToken_FailsOnRefreshToken()
    {
        _validator.ShouldFailOn(
            new RefreshTokenCommand(new RefreshTokenRequest("")),
            "Request.RefreshToken");
    }
}
