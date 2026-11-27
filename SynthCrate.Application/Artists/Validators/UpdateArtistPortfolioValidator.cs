using FluentValidation;
using SynthCrate.Application.Artists.Commands;
using SynthCrate.Domain.Constants;

namespace SynthCrate.Application.Artists.Validators;

public class UpdateArtistPortfolioValidator : AbstractValidator<UpdateArtistPortfolioCommand>
{
    public UpdateArtistPortfolioValidator()
    {
        RuleFor(x => x.Request.Images).NotNull();
        RuleForEach(x => x.Request.Images).ChildRules(image =>
        {
            image.RuleFor(i => i.ImageUrl)
                .NotEmpty()
                .MaximumLength(2048)
                .Must(url => Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
                    && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                .WithMessage("Each image must be a valid absolute URL.");
            image.RuleFor(i => i.Style)
                .MaximumLength(50);
            image.RuleFor(i => i.Category)
                .Must(c => c is null || PortfolioImageCategory.All.Contains(c))
                .WithMessage($"Category must be one of: {string.Join(", ", PortfolioImageCategory.All)}.");
        });
        RuleFor(x => x.Request.Images.Count).LessThanOrEqualTo(50)
            .WithMessage("A maximum of 50 portfolio images are allowed.");
    }
}
