using FluentValidation;
using SynthCrate.Application.Social.Commands;

namespace SynthCrate.Application.Social.Validators;

public class ExchangeSocialOAuthCodeValidator : AbstractValidator<ExchangeSocialOAuthCodeCommand>
{
    public ExchangeSocialOAuthCodeValidator()
    {
        RuleFor(x => x.SubjectId).NotEmpty();
        RuleFor(x => x.Platform).IsInEnum();
        RuleFor(x => x.SubjectType).IsInEnum();
        RuleFor(x => x.Code).NotEmpty().MaximumLength(512);
    }
}
