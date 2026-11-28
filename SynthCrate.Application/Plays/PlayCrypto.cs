using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using SynthCrate.Domain.Plays;

namespace SynthCrate.Application.Plays;

/// <summary>The claims inside a play token (risk-areas P4.1).</summary>
public record PlayTokenClaims(Guid TrackId, DateTime IssuedAtUtc, string DeviceHash, Guid TokenId, PlaySource Source);

/// <summary>
/// Play tokens: HMAC-SHA256 over <c>{trackId, issuedAt, deviceHash, tokenId, source}</c>, base64url, with an expiry
/// checked on verify (design choice D11a). Stateless: the start step writes nothing; single use is enforced at
/// completion through Redis.
/// </summary>
public static class PlayTokens
{
    public static string Issue(PlayTokenClaims claims, byte[] key)
    {
        string payload = string.Join('|',
            claims.TrackId.ToString("N"),
            claims.IssuedAtUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture),
            claims.DeviceHash,
            claims.TokenId.ToString("N"),
            ((int)claims.Source).ToString(System.Globalization.CultureInfo.InvariantCulture));
        byte[] payloadBytes = Encoding.UTF8.GetBytes(payload);
        byte[] mac = HMACSHA256.HashData(key, payloadBytes);
        return $"{Base64Url(payloadBytes)}.{Base64Url(mac)}";
    }

    /// <summary>The claims when the signature is valid and the token is not expired; otherwise null.</summary>
    public static PlayTokenClaims? Verify(string token, byte[] key, DateTime nowUtc, TimeSpan ttl)
    {
        string[] parts = token.Split('.');
        if (parts.Length != 2) return null;
        byte[]? payloadBytes = FromBase64Url(parts[0]);
        byte[]? mac = FromBase64Url(parts[1]);
        if (payloadBytes is null || mac is null) return null;
        if (!CryptographicOperations.FixedTimeEquals(mac, HMACSHA256.HashData(key, payloadBytes))) return null;

        string[] f = Encoding.UTF8.GetString(payloadBytes).Split('|');
        if (f.Length != 5
            || !Guid.TryParseExact(f[0], "N", out Guid trackId)
            || !long.TryParse(f[1], out long ticks)
            || !Guid.TryParseExact(f[3], "N", out Guid tokenId)
            || !int.TryParse(f[4], out int source)
            || !Enum.IsDefined(typeof(PlaySource), source))
            return null;
        DateTime issuedAt = new(ticks, DateTimeKind.Utc);
        if (nowUtc - issuedAt > ttl || issuedAt - nowUtc > TimeSpan.FromMinutes(5)) return null;
        return new PlayTokenClaims(trackId, issuedAt, f[2], tokenId, (PlaySource)source);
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

/// <summary>
/// The privacy rules for play identifiers (risk-areas P4.2, non-negotiable): truncate the IP (IPv4 /24, IPv6 /48)
/// **before** hashing, HMAC it with a server pepper, and derive the device id from that hash and the user-agent class
/// (plus a first-party cookie id only when <c>Plays:UseDeviceCookie</c> is on, F19). Nothing here is ever logged.
/// </summary>
public static class PlayIdentity
{
    public static string TruncatedPrefix(IPAddress? ip)
    {
        if (ip is null) return "unknown";
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        byte[] b = ip.GetAddressBytes();
        return ip.AddressFamily == AddressFamily.InterNetwork
            ? $"{b[0]}.{b[1]}.{b[2]}.0/24"
            : $"{Convert.ToHexStringLower(b, 0, 6)}::/48";
    }

    public static string IpPrefixHash(IPAddress? ip, byte[] pepper) =>
        Hmac(pepper, "ip:" + TruncatedPrefix(ip));

    /// <param name="cookieId">Ignored unless <paramref name="useDeviceCookie"/> is true (F19).</param>
    public static string DeviceHash(string ipPrefixHash, UaClass uaClass, byte[] pepper, bool useDeviceCookie, string? cookieId) =>
        Hmac(pepper, $"device:{ipPrefixHash}:{uaClass}" + (useDeviceCookie && !string.IsNullOrEmpty(cookieId) ? ":" + cookieId : string.Empty));

    /// <summary>Only the class is stored, never the user agent.</summary>
    public static UaClass Classify(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent)) return UaClass.Unknown;
        string ua = userAgent.ToLowerInvariant();
        if (ua.Contains("headlesschrome") || ua.Contains("phantomjs") || ua.Contains("puppeteer") || ua.Contains("playwright")
            || ua.Contains("selenium") || ua.Contains("electron"))
            return UaClass.Headless;
        if (ua.Contains("bot") || ua.Contains("crawler") || ua.Contains("spider") || ua.Contains("slurp") || ua.Contains("curl/")
            || ua.Contains("wget/") || ua.Contains("python-requests") || ua.Contains("httpclient") || ua.Contains("okhttp")
            || ua.Contains("go-http-client") || ua.Contains("facebookexternalhit") || ua.Contains("k6/"))
            return UaClass.KnownBot;
        return ua.Contains("mozilla/") ? UaClass.Browser : UaClass.Unknown;
    }

    private static string Hmac(byte[] pepper, string value) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(pepper, Encoding.UTF8.GetBytes(value)));
}
