using SynthCrate.Application.Artists.Commands;
using SynthCrate.Application.Artists.Validators;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Constants;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Artists;

public class UpdateArtistValidatorTests
{
    private readonly UpdateArtistValidator _sut = new();

    [Fact]
    public void Validate_ValidCommand_IsValid()
    {
        _sut.ShouldBeValid(ValidCommand());
    }

    [Fact]
    public void Validate_EmptyFirstName_FailsOnFirstName()
    {
        _sut.ShouldFailOn(Command("", "Tavares", "rui@studio.com", null), "Request.FirstName");
    }

    [Fact]
    public void Validate_FirstNameExceedsMaxLength_FailsOnFirstName()
    {
        _sut.ShouldFailOn(Command(new('x', 101), "Tavares", "rui@studio.com", null), "Request.FirstName");
    }

    [Fact]
    public void Validate_EmptyLastName_FailsOnLastName()
    {
        _sut.ShouldFailOn(Command("Rui", "", "rui@studio.com", null), "Request.LastName");
    }

    [Fact]
    public void Validate_EmptyEmail_FailsOnEmail()
    {
        _sut.ShouldFailOn(Command("Rui", "Tavares", "", null), "Request.Email");
    }

    [Fact]
    public void Validate_InvalidEmailFormat_FailsOnEmail()
    {
        _sut.ShouldFailOn(Command("Rui", "Tavares", "not-an-email", null), "Request.Email");
    }

    // ── Bio (D16 P2) ──────────────────────────────────────────────────────────

    [Fact]
    public void Validate_BioOf2000Characters_IsValid()
    {
        _sut.ShouldBeValid(WithBio(new string('b', 2000)));
    }

    [Fact]
    public void Validate_BioOf2001Characters_FailsWithTheLimitMessage()
    {
        FluentValidation.Results.ValidationResult result = _sut.Validate(WithBio(new string('b', 2001)));

        Assert.Contains(result.Errors, e => e.PropertyName == "Request.Bio" && e.ErrorMessage == UpdateArtistValidator.BioTooLongMessage);
    }

    [Fact]
    public void Validate_BioWithLineBreaks_IsValid()
    {
        _sut.ShouldBeValid(WithBio("First line\nSecond line\r\nThird line"));
    }

    [Theory]
    [InlineData("tab\there")]
    [InlineData("bell\u0007")]
    [InlineData("nul\u0000")]
    public void Validate_BioWithAControlCharacter_FailsOnBio(string bio)
    {
        _sut.ShouldFailOn(WithBio(bio), "Request.Bio");
    }

    [Fact]
    public void Validate_NoBio_IsValid()
    {
        _sut.ShouldBeValid(WithBio(null));
    }

    private static UpdateArtistCommand WithBio(string? bio) =>
        new(Guid.NewGuid(), new UpdateArtistRequest("Rui", "Tavares", "rui@studio.com", null, bio));

    private static UpdateArtistCommand Command(string first, string last, string email, List<string>? specializations) =>
        new(Guid.NewGuid(), new UpdateArtistRequest(first, last, email));

    private static UpdateArtistCommand ValidCommand() =>
        Command("Rui", "Tavares", "rui@studio.com", null);
}
