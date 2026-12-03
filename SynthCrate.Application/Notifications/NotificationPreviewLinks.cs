using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SynthCrate.Application.Notifications;

/// <summary>
/// D32 (PD49, EP2): the key that signs email preview links. Base64, at least 32 bytes, from the environment or Vault
/// (<c>NotificationPreview__LinkKey</c>), never in source. Missing or malformed: issuing a link answers 503 and the
/// app falls back to its simplified preview.
/// </summary>
public class NotificationPreviewOptions
{
    public const string SectionName = "NotificationPreview";

    public string? LinkKey { get; set; }

    /// <summary>The decoded key, or null when it is missing, not base64, or shorter than 32 bytes.</summary>
    public byte[]? KeyBytes()
    {
        if (string.IsNullOrWhiteSpace(LinkKey)) return null;
        try
        {
            byte[] key = Convert.FromBase64String(LinkKey.Trim());
            return key.Length >= 32 ? key : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

/// <summary>The claims inside an email preview link (EP2).</summary>
public record NotificationPreviewTokenClaims(Guid NotificationId, Guid UserId, DateTime IssuedAtUtc, Guid TokenId);

/// <summary>
/// D32 (EP2): email preview link tokens, the shape of <see cref="SynthCrate.Application.Plays.PlayTokens"/>: HMAC-SHA256
/// over <c>{notificationId, userId, issuedAt, tokenId}</c>, base64url, expiry checked on verify. Single use is enforced
/// by the caller through Redis (<see cref="SynthCrate.Domain.Interfaces.INotificationPreviewReplayStore"/>). A token is
/// never logged.
/// </summary>
public static class NotificationPreviewTokens
{
    /// <summary>A link works for 60 seconds: long enough for the frame to load, short enough to be useless if copied.</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);

    /// <summary>How far in the future an issue time may be (servers' clocks drift a little).</summary>
    public static readonly TimeSpan MaxClockSkew = TimeSpan.FromSeconds(30);

    public static string Issue(NotificationPreviewTokenClaims claims, byte[] key)
    {
        string payload = string.Join('|',
            claims.NotificationId.ToString("N"),
            claims.UserId.ToString("N"),
            claims.IssuedAtUtc.Ticks.ToString(CultureInfo.InvariantCulture),
            claims.TokenId.ToString("N"));
        byte[] payloadBytes = Encoding.UTF8.GetBytes(payload);
        byte[] mac = HMACSHA256.HashData(key, payloadBytes);
        return $"{Base64Url(payloadBytes)}.{Base64Url(mac)}";
    }

    /// <summary>The claims when the signature is valid and the token is within its lifetime; otherwise null.</summary>
    public static NotificationPreviewTokenClaims? Verify(string? token, byte[] key, DateTime nowUtc)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 512) return null;
        string[] parts = token.Split('.');
        if (parts.Length != 2) return null;
        byte[]? payloadBytes = FromBase64Url(parts[0]);
        byte[]? mac = FromBase64Url(parts[1]);
        if (payloadBytes is null || mac is null) return null;
        if (!CryptographicOperations.FixedTimeEquals(mac, HMACSHA256.HashData(key, payloadBytes))) return null;

        string[] f = Encoding.UTF8.GetString(payloadBytes).Split('|');
        if (f.Length != 4
            || !Guid.TryParseExact(f[0], "N", out Guid notificationId)
            || !Guid.TryParseExact(f[1], "N", out Guid userId)
            || !long.TryParse(f[2], NumberStyles.None, CultureInfo.InvariantCulture, out long ticks)
            || ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks
            || !Guid.TryParseExact(f[3], "N", out Guid tokenId))
            return null;
        DateTime issuedAt = new(ticks, DateTimeKind.Utc);
        if (nowUtc - issuedAt > Ttl || issuedAt - nowUtc > MaxClockSkew) return null;
        return new NotificationPreviewTokenClaims(notificationId, userId, issuedAt, tokenId);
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
