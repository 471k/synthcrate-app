namespace SynthCrate.Domain.Interfaces;

/// <summary>
/// Claims extracted from a validated Google or Apple ID token.
/// The validation has already verified the JWT signature against the provider's JWKS.
/// <para>
/// D51 (AS1, PD112): <paramref name="Email"/> is trusted only when <paramref name="EmailVerified"/> is true (the
/// token's <c>email_verified</c> claim); <paramref name="ProviderUserId"/> (<c>sub</c>) is the stable key of the
/// provider account and never leaves the server or reaches a log. <paramref name="IssuedAt"/> (<c>iat</c>, UTC) and
/// <paramref name="Nonce"/> are what a re-sign-in check binds a token to one recent request with (AS3); both are null
/// when the token carries none. No parameter has a default, so every caller states what it verified.
/// </para>
/// </summary>
public record OAuthUserInfo(
    string Email,
    string ProviderUserId,
    string? FirstName,
    bool EmailVerified,
    DateTime? IssuedAt,
    string? Nonce);

public interface IOAuthTokenValidator
{
    /// <summary>
    /// Validates a Google ID token. Fetches and caches Google's JWKS.
    /// Throws <see cref="InvalidOperationException"/> if the token is invalid or expired.
    /// </summary>
    Task<OAuthUserInfo> ValidateGoogleTokenAsync(string idToken, CancellationToken ct);

    /// <summary>
    /// Validates an Apple ID token. Fetches and caches Apple's JWKS.
    /// Throws <see cref="InvalidOperationException"/> if the token is invalid or expired.
    /// </summary>
    Task<OAuthUserInfo> ValidateAppleTokenAsync(string idToken, CancellationToken ct);
}
