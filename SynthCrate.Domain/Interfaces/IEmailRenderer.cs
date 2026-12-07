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
}
