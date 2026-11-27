using FluentValidation;
using SynthCrate.Application.Billing.Commands;
using SynthCrate.Domain.Enums;

namespace SynthCrate.Application.Billing.Validators;

public class CreateSubscriptionValidator : AbstractValidator<CreateSubscriptionCommand>
{
    public CreateSubscriptionValidator()
    {
        RuleFor(x => x.Request.PlanId).NotEmpty();
        RuleFor(x => x.Request.BillingInterval)
            .NotEmpty()
            .Must(v => Enum.TryParse<BillingInterval>(v, ignoreCase: true, out _))
            .WithMessage("BillingInterval must be 'Monthly' or 'Yearly'.");
    }
}
