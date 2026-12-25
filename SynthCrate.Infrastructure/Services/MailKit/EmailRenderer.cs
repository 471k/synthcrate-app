using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services.MailKit;

// The tattoo-era artist-invite, studio-join and studio-registered emails (and the embedded template the last
// one used) were deleted unused (UX9, 2026-11-28); the csproj's Templates\*.html item now matches nothing.
public class EmailRenderer : IEmailRenderer
{
    public string RenderEmailVerification(string confirmationUrl) =>
        $"""
        <!DOCTYPE html>
        <html>
        <head><meta charset="utf-8"><title>Confirm your email</title></head>
        <body style="font-family:sans-serif;max-width:600px;margin:0 auto;padding:24px">
          <h1 style="color:#7c3aed">Confirm your SynthCrate account</h1>
          <p>Click the button below to verify your email address:</p>
          <a href="{System.Net.WebUtility.HtmlEncode(confirmationUrl)}" target="_top"
             style="display:inline-block;background:#7c3aed;color:#fff;padding:12px 24px;border-radius:6px;text-decoration:none">
            Confirm Email
          </a>
          <p style="color:#6b7280;font-size:12px;margin-top:24px">
            This link works for 1 hour. If you did not create an account, you can ignore this email.
          </p>
        </body>
        </html>
        """;

    public string RenderPasswordReset(string resetUrl) =>
        $"""
        <!DOCTYPE html>
        <html>
        <head><meta charset="utf-8"><title>Reset your password</title></head>
        <body style="font-family:sans-serif;max-width:600px;margin:0 auto;padding:24px">
          <h1 style="color:#7c3aed">Reset your password</h1>
          <p>We received a request to reset your SynthCrate password. Click the button below to choose a new one.</p>
          <a href="{System.Net.WebUtility.HtmlEncode(resetUrl)}" target="_top"
             style="display:inline-block;background:#7c3aed;color:#fff;padding:12px 24px;border-radius:6px;text-decoration:none;margin:16px 0">
            Reset password
          </a>
          <p style="color:#6b7280;font-size:12px;margin-top:24px">
            This link expires in 1 hour. If you did not request a password reset, you can safely ignore this email.
          </p>
        </body>
        </html>
        """;

    public string RenderChangeEmailConfirmation(string confirmUrl) =>
        $"""
        <!DOCTYPE html>
        <html>
        <head><meta charset="utf-8"><title>Confirm your new email</title></head>
        <body style="font-family:sans-serif;max-width:600px;margin:0 auto;padding:24px">
          <h1 style="color:#7c3aed">Confirm your new email address</h1>
          <p>Someone requested to change the email on a SynthCrate account to this address. Click the button below to confirm the switch.</p>
          <a href="{System.Net.WebUtility.HtmlEncode(confirmUrl)}" target="_top"
             style="display:inline-block;background:#7c3aed;color:#fff;padding:12px 24px;border-radius:6px;text-decoration:none;margin:16px 0">
            Confirm new email
          </a>
          <p style="color:#6b7280;font-size:12px;margin-top:24px">
            This link expires in 1 hour. If you did not request this change, you can safely ignore this email — your account email will not change.
          </p>
        </body>
        </html>
        """;

    public string RenderAccountActionLink(string actionPhrase, string confirmUrl) =>
        $"""
        <!DOCTYPE html>
        <html>
        <head><meta charset="utf-8"><title>Confirm it's you</title></head>
        <body style="font-family:sans-serif;max-width:600px;margin:0 auto;padding:24px">
          <h1 style="color:#7c3aed">Confirm it's you</h1>
          <p>You asked to {System.Net.WebUtility.HtmlEncode(actionPhrase)}. Open this link on the device where you're signed in to SynthCrate to continue. Nothing happens until you confirm on that page.</p>
          <a href="{System.Net.WebUtility.HtmlEncode(confirmUrl)}" target="_top"
             style="display:inline-block;background:#7c3aed;color:#fff;padding:12px 24px;border-radius:6px;text-decoration:none;margin:16px 0">
            Continue
          </a>
          <p style="color:#6b7280;font-size:12px;margin-top:24px">
            This link works once and expires in 30 minutes. If you didn't ask for this, you can ignore this email: nothing changes on your account.
          </p>
        </body>
        </html>
        """;

    public string RenderPasswordAddedNotice() =>
        """
        <!DOCTYPE html>
        <html>
        <head><meta charset="utf-8"><title>A password was added to your account</title></head>
        <body style="font-family:sans-serif;max-width:600px;margin:0 auto;padding:24px">
          <h1 style="color:#7c3aed">A password was added to your account</h1>
          <p>A password was added to your SynthCrate account. You can now sign in with your email and that password, as well as the way you signed in before.</p>
          <p style="color:#6b7280;font-size:12px;margin-top:24px">
            If this wasn't you, contact us: open Help in SynthCrate and choose Contact support.
          </p>
        </body>
        </html>
        """;

    public string RenderPasswordChangedNotice() =>
        """
        <!DOCTYPE html>
        <html>
        <head><meta charset="utf-8"><title>Your password was changed</title></head>
        <body style="font-family:sans-serif;max-width:600px;margin:0 auto;padding:24px">
          <h1 style="color:#7c3aed">Your password was changed</h1>
          <p>The password of your SynthCrate account was changed, and your other devices were signed out. Sign in there again with the new password.</p>
          <p style="color:#6b7280;font-size:12px;margin-top:24px">
            If this wasn't you, choose "Forgot password?" on the sign-in page to set a new one, then contact us: open Help in SynthCrate and choose Contact support.
          </p>
        </body>
        </html>
        """;

    public string RenderSignInBlockedNotice() =>
        """
        <!DOCTYPE html>
        <html>
        <head><meta charset="utf-8"><title>Too many wrong passwords</title></head>
        <body style="font-family:sans-serif;max-width:600px;margin:0 auto;padding:24px">
          <h1 style="color:#7c3aed">Too many wrong passwords</h1>
          <p>Someone entered a wrong password for your SynthCrate account many times in the last hour. Signing in with a password is off for up to an hour. Nobody got in that way.</p>
          <p>You can still get in now: choose "Forgot password?" on the sign-in page, and the link we email you sets a new password right away. Google and Apple sign-in work too, and devices that are already signed in stay signed in.</p>
          <p style="color:#6b7280;font-size:12px;margin-top:24px">
            If it was you, there is nothing else to do. If it wasn't, choose a password you use nowhere else.
          </p>
        </body>
        </html>
        """;

    public string RenderAccountTakenOverNotice(string providerName) =>
        $"""
        <!DOCTYPE html>
        <html>
        <head><meta charset="utf-8"><title>Your account is now yours alone</title></head>
        <body style="font-family:sans-serif;max-width:600px;margin:0 auto;padding:24px">
          <h1 style="color:#7c3aed">Your account is now yours alone</h1>
          <p>You signed in to SynthCrate with {System.Net.WebUtility.HtmlEncode(providerName)}. An account with your address already existed, but nobody had ever confirmed the address. To be sure that only you can use it, we removed its password and signed out every device that was using it.</p>
          <p>The profile and everything in it stayed. Look through it, and change what you didn't write. To sign in with a password as well, choose "Set a password" on your Account page.</p>
          <p style="color:#6b7280;font-size:12px;margin-top:24px">
            If you didn't sign in just now, contact us: open Help in SynthCrate and choose Contact support.
          </p>
        </body>
        </html>
        """;

    public string RenderSignInMethodAddedNotice(string providerName) =>
        $"""
        <!DOCTYPE html>
        <html>
        <head><meta charset="utf-8"><title>{System.Net.WebUtility.HtmlEncode(providerName)} was added to your account</title></head>
        <body style="font-family:sans-serif;max-width:600px;margin:0 auto;padding:24px">
          <h1 style="color:#7c3aed">{System.Net.WebUtility.HtmlEncode(providerName)} was added to your account</h1>
          <p>Someone signed in to your SynthCrate account with {System.Net.WebUtility.HtmlEncode(providerName)}, using this address. You can now sign in that way too. The way you signed in before still works.</p>
          <p style="color:#6b7280;font-size:12px;margin-top:24px">
            If this wasn't you, contact us: open Help in SynthCrate and choose Contact support.
          </p>
        </body>
        </html>
        """;

    public string RenderEmailChangedNotice(string newEmail) =>
        $"""
        <!DOCTYPE html>
        <html>
        <head><meta charset="utf-8"><title>Your email address was changed</title></head>
        <body style="font-family:sans-serif;max-width:600px;margin:0 auto;padding:24px">
          <h1 style="color:#7c3aed">Your account email was changed</h1>
          <p>The email address on your SynthCrate account was just changed to
          <strong>{System.Net.WebUtility.HtmlEncode(newEmail)}</strong>. You'll need to use that address to sign in from now on.</p>
          <p style="color:#6b7280;font-size:12px;margin-top:24px">
            If you didn't make this change, contact support immediately — someone else may have access to your account.
          </p>
        </body>
        </html>
        """;
}
