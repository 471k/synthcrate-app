using FluentValidation;
using SynthCrate.Application.Auth.Commands;

namespace SynthCrate.Application.Auth.Validators;

/// <summary>Same email and password rules as listener sign-up (RegisterUserValidator), plus the creator's name, which
/// the public slug is built from. The role is fixed by the command, never taken from the request.</summary>
public class RegisterCreatorValidator : AbstractValidator<RegisterCreatorCommand>
{
    public RegisterCreatorValidator()
    {
        RuleFor(x => x.Request.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Request.Password).NotEmpty().MinimumLength(8);
        RuleFor(x => x.Request.FirstName).NotEmpty().MaximumLength(100)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("First name is required.");
        RuleFor(x => x.Request.LastName).NotEmpty().MaximumLength(100)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Last name is required.");
    }
}
