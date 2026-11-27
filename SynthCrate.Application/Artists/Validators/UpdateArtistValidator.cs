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
    }
}
