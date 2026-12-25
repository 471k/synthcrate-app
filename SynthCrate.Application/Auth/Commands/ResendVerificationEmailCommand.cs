using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

public record ResendVerificationEmailCommand(Guid UserId) : IRequest;

public class ResendVerificationEmailHandler(
    IIdentityService identity,
    IEmailRenderer emailRenderer,
    INotificationService notifications,
    IAppSettings appSettings,
    ILogger<ResendVerificationEmailHandler> logger)
    : IRequestHandler<ResendVerificationEmailCommand>
{
    public async Task Handle(ResendVerificationEmailCommand command, CancellationToken ct)
    {
        bool already = await identity.IsEmailConfirmedAsync(command.UserId, ct);
        if (already) return;

        string? email = await identity.GetUserEmailAsync(command.UserId, ct);
        if (string.IsNullOrEmpty(email)) return;

        try
        {
            string token = await identity.GenerateEmailConfirmationTokenAsync(command.UserId);
            string confirmationUrl = $"{appSettings.BaseUrl}/verify-email?token={Uri.EscapeDataString(token)}&userId={command.UserId}";
            string body = emailRenderer.RenderEmailVerification(confirmationUrl);

            await notifications.SendEmailAsync(
                email, "Confirm your SynthCrate account", body, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // D68: only the exception's type, because a mail error can repeat the address. The person asked for this email
            // and is told it didn't go out; no one else can ask in their name.
            logger.LogWarning("Failed to resend verification email for user {UserId}: {ExceptionType}", command.UserId, ex.GetType().Name);
            throw new ServiceUnavailableException("The link could not be sent. Try again in a few minutes.");
        }
    }
}

public class ResendVerificationEmailValidator : AbstractValidator<ResendVerificationEmailCommand>
{
    public ResendVerificationEmailValidator() => RuleFor(x => x.UserId).NotEmpty();
}
