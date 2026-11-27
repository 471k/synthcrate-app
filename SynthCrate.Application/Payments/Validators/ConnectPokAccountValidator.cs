using FluentValidation;
using SynthCrate.Application.Payments.Commands;

namespace SynthCrate.Application.Payments.Validators;

public class ConnectPokAccountValidator : AbstractValidator<ConnectPokAccountCommand>
{
    public ConnectPokAccountValidator()
    {
        RuleFor(x => x.StudioId).NotEmpty();
        RuleFor(x => x.Request.KeyId).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Request.KeySecret).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Request.MerchantId).NotEmpty().MaximumLength(64);
    }
}
