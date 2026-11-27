using FluentValidation;
using SynthCrate.Application.Billing.Commands;

namespace SynthCrate.Application.Billing.Validators;

public class ChangePlanValidator : AbstractValidator<ChangePlanCommand>
{
    public ChangePlanValidator()
    {
        RuleFor(x => x.Request.PlanId).NotEmpty();
    }
}
