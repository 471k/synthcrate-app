using FluentValidation;
using SynthCrate.Application.Social.Commands;

namespace SynthCrate.Application.Social.Validators;

public class DisconnectSocialAccountValidator : AbstractValidator<DisconnectSocialAccountCommand>
{
    public DisconnectSocialAccountValidator()
    {
        RuleFor(x => x.SubjectId).NotEmpty();
        RuleFor(x => x.Platform).IsInEnum();
        RuleFor(x => x.SubjectType).IsInEnum();
    }
}
