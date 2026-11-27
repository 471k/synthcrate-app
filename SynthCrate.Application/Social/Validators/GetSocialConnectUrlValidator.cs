using FluentValidation;
using SynthCrate.Application.Social.Queries;

namespace SynthCrate.Application.Social.Validators;

public class GetSocialConnectUrlValidator : AbstractValidator<GetSocialConnectUrlQuery>
{
    public GetSocialConnectUrlValidator()
    {
        RuleFor(x => x.SubjectId).NotEmpty();
        RuleFor(x => x.Platform).IsInEnum();
        RuleFor(x => x.SubjectType).IsInEnum();
    }
}
