using FluentValidation;
using SynthCrate.Application.Feedback.Commands;
using SynthCrate.Domain.Enums;

namespace SynthCrate.Application.Feedback.Validators;

public class UpdateFeedbackStatusValidator : AbstractValidator<UpdateFeedbackStatusCommand>
{
    public UpdateFeedbackStatusValidator()
    {
        RuleFor(x => x.Request.Status)
            .NotEmpty()
            .Must(v => Enum.TryParse<FeedbackStatus>(v, ignoreCase: true, out _))
            .WithMessage("Status must be Open, Reviewing, Resolved, or Dismissed.");

        RuleFor(x => x.Request.AdminNote)
            .MaximumLength(1000)
            .When(x => x.Request.AdminNote is not null);
    }
}
