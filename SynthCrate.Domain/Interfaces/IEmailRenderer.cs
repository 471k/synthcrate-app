namespace SynthCrate.Domain.Interfaces;

public interface IEmailRenderer
{
    string RenderEmailVerification(string confirmationUrl);

    string RenderPasswordReset(string resetUrl);

    string RenderChangeEmailConfirmation(string confirmUrl);

    string RenderEmailChangedNotice(string newEmail);
}
