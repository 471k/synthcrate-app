using FluentValidation;
using SynthCrate.Application.Social.Queries;

namespace SynthCrate.Application.Social.Validators;

public class GetSocialLinksValidator : AbstractValidator<GetSocialLinksQuery>
{
    public GetSocialLinksValidator()
    {
        RuleFor(x => x.SubjectId).NotEmpty();
        RuleFor(x => x.SubjectType).IsInEnum();
    }
}
