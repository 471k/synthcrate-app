using FluentValidation;
using SynthCrate.Application.Onboarding.Commands;

namespace SynthCrate.Application.Onboarding.Validators;

public class MarkOnboardingTourCompleteValidator : AbstractValidator<MarkOnboardingTourCompleteCommand>
{
    private static readonly string[] ValidRoles = ["listener", "creator", "label_manager", "admin"];

    public MarkOnboardingTourCompleteValidator()
    {
        RuleFor(x => x.Request.Role)
            .NotEmpty()
            .Must(role => ValidRoles.Contains(role, StringComparer.OrdinalIgnoreCase))
            .WithMessage("Role must be one of: listener, creator, label_manager, admin.");
    }
}
