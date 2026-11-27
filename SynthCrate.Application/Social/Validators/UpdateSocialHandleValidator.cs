using FluentValidation;
using SynthCrate.Application.Social.Commands;

namespace SynthCrate.Application.Social.Validators;

public class UpdateSocialHandleValidator : AbstractValidator<UpdateSocialHandleCommand>
{
    public UpdateSocialHandleValidator()
    {
        RuleFor(x => x.SubjectId).NotEmpty();
        RuleFor(x => x.Platform).IsInEnum();
        RuleFor(x => x.SubjectType).IsInEnum();
        RuleFor(x => x.Handle).NotEmpty().MaximumLength(60);
    }
}
