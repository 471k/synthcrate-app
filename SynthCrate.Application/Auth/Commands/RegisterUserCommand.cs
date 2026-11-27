using MediatR;
using Microsoft.Extensions.Logging;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

public record RegisterUserCommand(RegisterUserRequest Request) : IRequest;

public class RegisterUserHandler(
    IIdentityService identity,
    IEmailRenderer emailRenderer,
    INotificationService notifications,
    IAppSettings appSettings,
    ILogger<RegisterUserHandler> logger)
    : IRequestHandler<RegisterUserCommand>
{
    public async Task Handle(RegisterUserCommand command, CancellationToken ct)
    {
        RegisterUserRequest req = command.Request;

        // The template also let a studio owner self-register here, bound to the studio's declared OwnerEmail. That
        // path went with studio registration (P2): the validator admits "listener" only.
        (bool success, Guid userId, string[] errors) = await identity.CreateUserAsync(
            req.Email, req.Password, req.Role, req.FirstName);

        if (!success)
            throw new BusinessRuleViolationException(string.Join("; ", errors));

        // Send email verification (non-blocking; failure must not abort registration)
        try
        {
            string token = await identity.GenerateEmailConfirmationTokenAsync(userId);
            string confirmationUrl = $"{appSettings.BaseUrl}/verify-email?token={Uri.EscapeDataString(token)}&userId={userId}";
            string body = emailRenderer.RenderEmailVerification(confirmationUrl);

            await notifications.SendEmailAsync(
                req.Email,
                "Confirm your SynthCrate account",
                body, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to send email verification for user {@UserId}", userId);
        }
    }
}
