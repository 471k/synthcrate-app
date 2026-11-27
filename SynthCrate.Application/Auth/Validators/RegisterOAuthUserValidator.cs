using FluentValidation;
using SynthCrate.Application.Auth.Commands;

namespace SynthCrate.Application.Auth.Validators;

public class RegisterOAuthUserValidator : AbstractValidator<RegisterOAuthUserCommand>
{
    private static readonly string[] AllowedProviders = ["google", "apple"];

    // Same restriction as RegisterUserValidator: this endpoint is [AllowAnonymous], so only "listener" may pass.
    // "admin" is never self-registered; "label_manager" was studio self-registration, gone with the studios (P2).
    private static readonly string[] AllowedRoles = ["listener"];

    public RegisterOAuthUserValidator()
    {
        RuleFor(x => x.Request.Provider)
            .NotEmpty()
            .Must(p => AllowedProviders.Contains(p))
            .WithMessage("Provider must be 'google' or 'apple'.");

        RuleFor(x => x.Request.IdToken)
            .NotEmpty()
            .MaximumLength(4096);

        RuleFor(x => x.Request.Role)
            .NotEmpty()
            .Must(r => AllowedRoles.Contains(r, StringComparer.OrdinalIgnoreCase))
            .WithMessage("Role must be 'listener'.");
    }
}
