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

    private static UpdateArtistCommand Command(string first, string last, string email, List<string>? specializations) =>
        new(Guid.NewGuid(), new UpdateArtistRequest(first, last, email));

    private static UpdateArtistCommand ValidCommand() =>
        Command("Rui", "Tavares", "rui@studio.com", null);
}
