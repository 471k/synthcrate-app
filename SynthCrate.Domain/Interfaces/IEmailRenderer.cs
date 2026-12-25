namespace SynthCrate.Domain.Interfaces;

public interface IEmailRenderer
{
    string RenderEmailVerification(string confirmationUrl);

    string RenderPasswordReset(string resetUrl);

    string RenderChangeEmailConfirmation(string confirmUrl);

    string RenderEmailChangedNotice(string newEmail);

    /// <summary>
    /// D51 (AS4): the single-use link that confirms an account action for an account without a password.
    /// <paramref name="actionPhrase"/> completes "You asked to …" (for example "delete your SynthCrate account").
    /// </summary>
    string RenderAccountActionLink(string actionPhrase, string confirmUrl);

    /// <summary>
    /// D53 (A1): the notice sent to the account's address after a password was set on an account that had none. Holds
    /// no link with a token and never the password.
    /// </summary>
    string RenderPasswordAddedNotice();

    /// <summary>
    /// D68 (SE5): the notice sent after a password was changed or reset. Holds no link with a token and never the password.
    /// </summary>
    string RenderPasswordChangedNotice();

    /// <summary>
    /// D68 (SE10): the notice sent when an account took its last wrong password of the hour: what happened, and that a
    /// reset link works.
    /// </summary>
    string RenderSignInBlockedNotice();

    /// <summary>
    /// D68 (SE7): the notice sent when a first Google or Apple sign-in took over an account whose email was never
    /// confirmed: the password was removed, everyone was signed out, and the profile is worth a look.
    /// </summary>
    string RenderAccountTakenOverNotice(string providerName);

    /// <summary>D68 (SE8): the notice sent when Google or Apple was added to a confirmed account.</summary>
    string RenderSignInMethodAddedNotice(string providerName);
}
