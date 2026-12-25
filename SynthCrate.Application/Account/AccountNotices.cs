using Microsoft.Extensions.Logging;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Account;

/// <summary>
/// D68: the emails that tell an account's owner something about their sign-in changed. Sent after the change, and a
/// failure to send never undoes it. The warning carries the user id and the exception's type only: a mail server's
/// message can repeat the address.
/// </summary>
public class AccountNotices(IEmailRenderer renderer, INotificationService notifications, ILogger<AccountNotices> logger)
{
    public const string PasswordChangedSubject = "Your SynthCrate password was changed";
    public const string SignInBlockedSubject = "Too many wrong passwords for your SynthCrate account";
    public const string TakenOverSubject = "Your SynthCrate account is now yours alone";

    public static string SignInMethodAddedSubject(string provider) => $"{ProviderName(provider)} was added to your SynthCrate account";

    public Task PasswordChangedAsync(Guid userId, string email) =>
        SendAsync(userId, email, PasswordChangedSubject, renderer.RenderPasswordChangedNotice());

    /// <summary>SE10: password sign-in is off for up to an hour. At most once a day.</summary>
    public Task SignInBlockedAsync(Guid userId, string email) =>
        SendAsync(userId, email, SignInBlockedSubject, renderer.RenderSignInBlockedNotice());

    /// <summary>SE7: the first verified sign-in took over an account whose email was never confirmed.</summary>
    public Task TakenOverAsync(Guid userId, string email, string provider) =>
        SendAsync(userId, email, TakenOverSubject, renderer.RenderAccountTakenOverNotice(ProviderName(provider)));

    /// <summary>SE8: a confirmed account now also signs in with this provider.</summary>
    public Task SignInMethodAddedAsync(Guid userId, string email, string provider) =>
        SendAsync(userId, email, SignInMethodAddedSubject(provider), renderer.RenderSignInMethodAddedNotice(ProviderName(provider)));

    private static string ProviderName(string provider) => provider == "apple" ? "Apple" : "Google";

    // No cancellation token: the change is made, so the notice goes out even if the page is closed meanwhile.
    private async Task SendAsync(Guid userId, string email, string subject, string body)
    {
        try
        {
            await notifications.SendEmailAsync(email, subject, body, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Failed to send a sign-in notice to user {UserId} ({ExceptionType})", userId, ex.GetType().Name);
        }
    }
}
