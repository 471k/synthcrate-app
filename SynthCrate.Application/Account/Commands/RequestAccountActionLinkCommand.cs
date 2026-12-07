using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Account.Commands;

/// <summary>
/// D51 (AS4): emails a single-use confirmation link for one account action to the account's <b>current</b> address.
/// The link opens the action's page in the app with the token in <c>?confirm=</c>; the page sends it with the final
/// confirmation, signed in as the same user.
/// <para>
/// The answer is the same whether or not mail went out (202): an account with a password gets none (its password
/// confirms, AS2), and a failed send is logged with the user id only. At most 3 requests per user per hour; the
/// fourth answers 429. The token and the address are never logged.
/// </para>
/// </summary>
public record RequestAccountActionLinkCommand(string Action) : IRequest;

public class RequestAccountActionLinkHandler(
    ICurrentUser currentUser,
    IIdentityService identity,
    IReauthProofService proofs,
    IEmailRenderer emailRenderer,
    INotificationService notifications,
    IAppSettings appSettings,
    ILogger<RequestAccountActionLinkHandler> logger)
    : IRequestHandler<RequestAccountActionLinkCommand>
{
    public const string TooManyLinksMessage = "You've asked for several links. Use the newest one, or try again in an hour.";

    public async Task Handle(RequestAccountActionLinkCommand command, CancellationToken ct)
    {
        Guid userId = currentUser.UserId;

        TimeSpan? retryAfter = await proofs.CountLinkRequestAsync(userId, ct);
        if (retryAfter is not null) throw new TooManyAttemptsException(TooManyLinksMessage, retryAfter.Value);

        string? email = await identity.GetUserEmailAsync(userId, ct);
        if (email is null) return;
        // An account with a password confirms with it: a link would be refused, so none is sent.
        if (await identity.HasPasswordAsync(userId, ct)) return;

        string token = await proofs.IssueActionLinkAsync(userId, command.Action, ct);
        try
        {
            string url = $"{appSettings.BaseUrl}{AccountActions.PagePath(command.Action)}?confirm={Uri.EscapeDataString(token)}";
            (string subject, string body) = command.Action switch
            {
                AccountActions.DeleteAccount => ("Confirm deleting your SynthCrate account", emailRenderer.RenderAccountActionLink("delete your SynthCrate account", url)),
                AccountActions.ChangeEmail => ("Confirm changing your SynthCrate email", emailRenderer.RenderAccountActionLink("change the email address of your SynthCrate account", url)),
                _ => ("Confirm setting a SynthCrate password", emailRenderer.RenderAccountActionLink("set a password for your SynthCrate account", url)),
            };
            await notifications.SendEmailAsync(email, subject, body, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Same answer as a sent mail (AS4). The exception's own text is left out: a mail provider's error can
            // quote the address it was asked to send to.
            logger.LogWarning(
                "Failed to send the account-action link for user {UserId} ({AccountAction}): {ErrorType}",
                userId, command.Action, ex.GetType().Name);
        }
    }
}

public class RequestAccountActionLinkValidator : AbstractValidator<RequestAccountActionLinkCommand>
{
    public RequestAccountActionLinkValidator() =>
        RuleFor(x => x.Action).Must(AccountActions.IsKnown).WithMessage(AccountActions.UnknownActionMessage);
}
