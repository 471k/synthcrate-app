using FluentValidation;
using SynthCrate.Application.Saved.Commands;

namespace SynthCrate.Application.Saved.Validators;

public class SavePortfolioImageValidator : AbstractValidator<SavePortfolioImageCommand>
{
    public SavePortfolioImageValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.ImageId).NotEmpty();
    }
}

public class UnsavePortfolioImageValidator : AbstractValidator<UnsavePortfolioImageCommand>
{
    public UnsavePortfolioImageValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.ImageId).NotEmpty();
    }
}
