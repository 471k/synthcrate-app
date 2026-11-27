using FluentValidation;
using SynthCrate.Application.Social.Commands;

namespace SynthCrate.Application.Social.Validators;

public class VerifySocialBioCodeValidator : AbstractValidator<VerifySocialBioCodeCommand>
{
    public VerifySocialBioCodeValidator()
    {
        RuleFor(x => x.SubjectId).NotEmpty();
        RuleFor(x => x.Platform).IsInEnum();
        RuleFor(x => x.SubjectType).IsInEnum();
    }
}
