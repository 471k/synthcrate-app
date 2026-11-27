using FluentValidation;
using SynthCrate.Application.Auth.Commands;

namespace SynthCrate.Application.Auth.Validators;

public class RegisterUserValidator : AbstractValidator<RegisterUserCommand>
{
    // This endpoint is [AllowAnonymous]: only "listener" may pass. "admin" is never self-registered; "label_manager"
    // was studio self-registration, gone with the studios (P2).
    private static readonly string[] ValidRoles = ["listener"];

    public RegisterUserValidator()
    {
        RuleFor(x => x.Request.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Request.Password).NotEmpty().MinimumLength(8);
        RuleFor(x => x.Request.Role)
            .NotEmpty()
            .Must(r => ValidRoles.Contains(r, StringComparer.OrdinalIgnoreCase))
            .WithMessage("Role must be: listener.");
    }
}
