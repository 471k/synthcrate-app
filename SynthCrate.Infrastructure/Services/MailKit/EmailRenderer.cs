using System.Globalization;
using System.Reflection;
using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services.MailKit;

public class EmailRenderer : IEmailRenderer
{
    private static readonly string _studioRegisteredAdminTemplate =
        LoadEmbeddedTemplate("StudioRegisteredAdmin.html");

    private static string LoadEmbeddedTemplate(string fileName)
    {
        Assembly assembly = typeof(EmailRenderer).Assembly;
        string resourceName = $"SynthCrate.Infrastructure.Services.MailKit.Templates.{fileName}";
        using Stream stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException(
                $"Embedded email template '{resourceName}' not found in assembly '{assembly.FullName}'.");
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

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
            If you did not create an account, you can ignore this email.
          </p>
        </body>
        </html>
        """;

    public string RenderArtistInvite(string artistFirstName, string studioName, string setPasswordUrl, bool isRejoiningArtist = false) =>
        isRejoiningArtist
        ? $"""
        <!DOCTYPE html>
        <html>
        <head><meta charset="utf-8"><title>You've been added to {System.Net.WebUtility.HtmlEncode(studioName)}</title></head>
        <body style="font-family:sans-serif;max-width:600px;margin:0 auto;padding:24px">
          <h1 style="color:#7c3aed">Welcome to SynthCrate</h1>
          <p>Hi {System.Net.WebUtility.HtmlEncode(artistFirstName)},</p>
          <p>You've been added as an artist at <strong>{System.Net.WebUtility.HtmlEncode(studioName)}</strong>.
          You already have a SynthCrate account, so you can sign in with your existing email and password right away —
          just switch to this studio from your account menu.</p>
          <a href="{System.Net.WebUtility.HtmlEncode(setPasswordUrl)}" target="_top"
             style="display:inline-block;background:#7c3aed;color:#fff;padding:12px 24px;border-radius:6px;text-decoration:none;margin:16px 0">
            Reset your password (optional)
          </a>
          <p style="color:#6b7280;font-size:12px;margin-top:24px">
            This link expires in 1 hour and is only needed if you've forgotten your password.
            If you were not expecting this, you can ignore this email.
          </p>
        </body>
        </html>
        """
        : $"""
        <!DOCTYPE html>
        <html>
        <head><meta charset="utf-8"><title>You've been invited to {System.Net.WebUtility.HtmlEncode(studioName)}</title></head>
        <body style="font-family:sans-serif;max-width:600px;margin:0 auto;padding:24px">
          <h1 style="color:#7c3aed">Welcome to SynthCrate</h1>
          <p>Hi {System.Net.WebUtility.HtmlEncode(artistFirstName)},</p>
          <p>You've been added as an artist at <strong>{System.Net.WebUtility.HtmlEncode(studioName)}</strong>.
          Click the button below to set your password and activate your account.</p>
          <a href="{System.Net.WebUtility.HtmlEncode(setPasswordUrl)}" target="_top"
             style="display:inline-block;background:#7c3aed;color:#fff;padding:12px 24px;border-radius:6px;text-decoration:none;margin:16px 0">
            Set your password
          </a>
          <p style="color:#6b7280;font-size:12px;margin-top:24px">
            This link expires in 1 hour. If you were not expecting this invitation, you can ignore this email.
          </p>
        </body>
        </html>
        """;

    public string RenderStudioJoinInvite(string studioName, string city, string manageInvitesUrl) =>
        $"""
        <!DOCTYPE html>
        <html>
        <head><meta charset="utf-8"><title>{System.Net.WebUtility.HtmlEncode(studioName)} wants you to join</title></head>
        <body style="font-family:sans-serif;max-width:600px;margin:0 auto;padding:24px">
          <h1 style="color:#7c3aed">You've been invited to join a studio</h1>
          <p><strong>{System.Net.WebUtility.HtmlEncode(studioName)}</strong>
          {(string.IsNullOrWhiteSpace(city) ? "" : $"in {System.Net.WebUtility.HtmlEncode(city)} ")}
          has invited you to join as an artist.</p>
          <a href="{System.Net.WebUtility.HtmlEncode(manageInvitesUrl)}" target="_top"
             style="display:inline-block;background:#7c3aed;color:#fff;padding:12px 24px;border-radius:6px;text-decoration:none;margin:16px 0">
            Log in to review this invite
          </a>
          <p style="color:#6b7280;font-size:12px;margin-top:24px">
            Accepting closes your current solo studio (your data is kept, but it becomes
            inaccessible to you as an owner) and makes you an artist at the new studio instead.
            This invite expires in 14 days. If you were not expecting this, you can ignore this
            email or decline it after logging in.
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

    public string RenderStudioRegisteredAdmin(
        string studioName,
        string city,
        string ownerEmail,
        string? nipt,
        DateTime trialExpiresAtUtc,
        bool hasReferral,
        string studioDetailUrl)
    {
        Dictionary<string, string> vars = new()
        {
            ["studio_name"] = studioName,
            ["city"] = city,
            ["owner_email"] = ownerEmail,
            ["nipt"] = string.IsNullOrWhiteSpace(nipt) ? "Not provided" : nipt,
            ["trial_expires_at"] = trialExpiresAtUtc.ToString("dddd, dd MMMM yyyy", CultureInfo.InvariantCulture),
            ["referral_applied"] = hasReferral ? "Yes" : "No",
            ["studio_detail_url"] = studioDetailUrl,
        };

        return TemplateRenderer.Render(_studioRegisteredAdminTemplate, vars);
    }
}
