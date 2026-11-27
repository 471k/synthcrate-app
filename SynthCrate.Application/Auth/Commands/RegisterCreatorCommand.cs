using MediatR;
using Microsoft.Extensions.Logging;
using SynthCrate.Application.Artists;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Auth.Commands;

/// <summary>
/// Direct creator sign-up (P2, Phi 2026-11-25). The template made a creator only through a studio (an owner created
/// the artist, or a solo-artist studio was registered); SynthCrate has no studios, so this creates the account in the
/// "creator" role and its creator profile (an Artist row linked by UserId, with a unique public slug) together.
///
/// If the profile cannot be saved after the account was created, the account is deleted again, so a failed sign-up
/// never leaves a creator account without a profile (GetMyArtist and OwnershipGuard both resolve the caller's artist
/// by UserId). The email verification send is best effort, exactly as for listener sign-up.
/// </summary>
public record RegisterCreatorCommand(RegisterCreatorRequest Request) : IRequest;

public class RegisterCreatorHandler(
    IIdentityService identity,
    IAppDbContext db,
    IEmailRenderer emailRenderer,
    INotificationService notifications,
    IAppSettings appSettings,
    ILogger<RegisterCreatorHandler> logger)
    : IRequestHandler<RegisterCreatorCommand>
{
    public const string CreatorRole = "creator";

    public async Task Handle(RegisterCreatorCommand command, CancellationToken ct)
    {
        RegisterCreatorRequest req = command.Request;
        string firstName = req.FirstName.Trim();
        string lastName = req.LastName.Trim();

        (bool success, Guid userId, string[] errors) = await identity.CreateUserAsync(
            req.Email, req.Password, CreatorRole, firstName);

        if (!success)
            throw new BusinessRuleViolationException(string.Join("; ", errors));

        try
        {
            Artist artist = new()
            {
                UserId = userId,
                FirstName = firstName,
                LastName = lastName,
                Email = req.Email.Trim(),
            };
            artist.SetSlug(await ArtistSlugHelper.GenerateUniqueSlugAsync(db, firstName, lastName, ct));
            db.Artists.Add(artist);
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Creator profile could not be saved; deleting the new account {@UserId}", userId);
            await identity.DeleteUserAsync(userId, CancellationToken.None);
            throw;
        }

        try
        {
            string token = await identity.GenerateEmailConfirmationTokenAsync(userId);
            string confirmationUrl = $"{appSettings.BaseUrl}/verify-email?token={Uri.EscapeDataString(token)}&userId={userId}";
            await notifications.SendEmailAsync(
                req.Email, "Confirm your SynthCrate account", emailRenderer.RenderEmailVerification(confirmationUrl), ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to send email verification for user {@UserId}", userId);
        }
    }
}
