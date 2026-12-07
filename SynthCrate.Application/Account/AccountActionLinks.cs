using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SynthCrate.Application.Account;

/// <summary>
/// D51 (AS4, AC1): the key that signs emailed account-action links. Base64, at least 32 bytes, from the environment or
/// Vault (<c>AccountActionLink__Key</c>), never in source, and never the email-preview key (D32).
/// </summary>
public class AccountActionLinkOptions
{
    public const string SectionName = "AccountActionLink";

    public string? Key { get; set; }

    public bool IsSet => !string.IsNullOrWhiteSpace(Key);

    /// <summary>The decoded key, or null when it is missing, not base64, or shorter than 32 bytes.</summary>
    public byte[]? KeyBytes()
    {
        if (string.IsNullOrWhiteSpace(Key)) return null;
        try
        {
            byte[] key = Convert.FromBase64String(Key.Trim());
            return key.Length >= 32 ? key : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

/// <summary>
/// The signing key the app runs with (AC1). <paramref name="Ephemeral"/>: generated at startup because none was
/// configured (Development and the test environment only), so links stop working when the process restarts.
/// </summary>
public sealed record AccountActionLinkKey(byte[] Bytes, bool Ephemeral);

/// <summary>The claims inside an emailed account-action link (AS4).</summary>
public record AccountActionLinkClaims(Guid UserId, string Action, DateTime IssuedAtUtc, Guid TokenId);

/// <summary>
/// D51 (AS4): account-action link tokens, the shape of <see cref="SynthCrate.Application.Notifications.NotificationPreviewTokens"/>:
/// HMAC-SHA256 over <c>{purpose, userId, action, issuedAt, tokenId}</c>, base64url, expiry checked on verify. The purpose
/// field keeps a token of another kind from ever verifying here, whatever key it was signed with. Single use is enforced
/// by the caller through Redis (<see cref="SynthCrate.Domain.Interfaces.IReauthProofStore"/>). A token is never logged.
/// </summary>
public static class AccountActionLinkTokens
{
    /// <summary>A link works for 30 minutes (AS4).</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(30);

    /// <summary>How far in the future an issue time may be (servers' clocks drift a little).</summary>
    public static readonly TimeSpan MaxClockSkew = TimeSpan.FromSeconds(30);

    private const string Purpose = "account-action-link-v1";

    public static string Issue(AccountActionLinkClaims claims, byte[] key)
    {
        if (!AccountActions.IsKnown(claims.Action))
            throw new ArgumentOutOfRangeException(nameof(claims), claims.Action, "Unknown account action.");
        string payload = string.Join('|',
            Purpose,
            claims.UserId.ToString("N"),
            claims.Action,
            claims.IssuedAtUtc.Ticks.ToString(CultureInfo.InvariantCulture),
            claims.TokenId.ToString("N"));
        byte[] payloadBytes = Encoding.UTF8.GetBytes(payload);
        byte[] mac = HMACSHA256.HashData(key, payloadBytes);
        return $"{Base64Url(payloadBytes)}.{Base64Url(mac)}";
    }

    /// <summary>The claims when the signature is valid and the token is within its lifetime; otherwise null.</summary>
    public static AccountActionLinkClaims? Verify(string? token, byte[] key, DateTime nowUtc)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 512) return null;
        string[] parts = token.Split('.');
        if (parts.Length != 2) return null;
        byte[]? payloadBytes = FromBase64Url(parts[0]);
        byte[]? mac = FromBase64Url(parts[1]);
        if (payloadBytes is null || mac is null) return null;
        if (!CryptographicOperations.FixedTimeEquals(mac, HMACSHA256.HashData(key, payloadBytes))) return null;

        string[] f = Encoding.UTF8.GetString(payloadBytes).Split('|');
        if (f.Length != 5
            || f[0] != Purpose
            || !Guid.TryParseExact(f[1], "N", out Guid userId)
            || !AccountActions.IsKnown(f[2])
            || !long.TryParse(f[3], NumberStyles.None, CultureInfo.InvariantCulture, out long ticks)
            || ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks
            || !Guid.TryParseExact(f[4], "N", out Guid tokenId))
            return null;
        DateTime issuedAt = new(ticks, DateTimeKind.Utc);
        if (nowUtc - issuedAt > Ttl || issuedAt - nowUtc > MaxClockSkew) return null;
        return new AccountActionLinkClaims(userId, f[2], issuedAt, tokenId);
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[]? FromBase64Url(string s)
    {
        string padded = s.Replace('-', '+').Replace('_', '/');
        padded += (padded.Length % 4) switch { 2 => "==", 3 => "=", _ => string.Empty };
        try { return Convert.FromBase64String(padded); }
        catch (FormatException) { return null; }
    }
}
