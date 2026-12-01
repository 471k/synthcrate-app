using FluentValidation;
using SynthCrate.Application.Artists.Commands;
using SynthCrate.Application.Common;

namespace SynthCrate.Application.Artists.Validators;

public class UpdateArtistValidator : AbstractValidator<UpdateArtistCommand>
{
    public UpdateArtistValidator()
    {
        RuleFor(x => x.Request.FirstName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Request.LastName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Request.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Request.Slug)
            .MaximumLength(100)
            .Matches(@"^[a-z0-9]+(?:-[a-z0-9]+)*$")
            .WithMessage("Slug must contain only lowercase letters, numbers, and hyphens.")
            .When(x => !string.IsNullOrWhiteSpace(x.Request.Slug));
        // The column is varchar(2000). Plain text: line breaks are the only control characters allowed (D16 P2).
        RuleFor(x => x.Request.Bio)
            .MaximumLength(BioMaxLength).WithMessage(BioTooLongMessage)
            .Must(NoControlCharactersButLineBreaks).WithMessage(BioControlCharacterMessage)
            .When(x => x.Request.Bio is not null);
    }

    public const int BioMaxLength = 2000;
    public const string BioTooLongMessage = "Your bio can be up to 2,000 characters.";
    public const string BioControlCharacterMessage = "Your bio can contain text and line breaks only.";

    private static bool NoControlCharactersButLineBreaks(string? bio) =>
        bio is null || bio.All(c => !char.IsControl(c) || c == '\n' || c == '\r');
}
