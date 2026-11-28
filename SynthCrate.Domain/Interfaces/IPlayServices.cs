using SynthCrate.Domain.Plays;

namespace SynthCrate.Domain.Interfaces;

/// <summary>
/// The current request's play identifiers, already privacy-safe (risk-areas P4.2): the HMAC of the truncated IP
/// prefix, the device hash and the user-agent class. The raw IP and user agent never leave the implementation.
/// </summary>
public record PlayClient(string IpPrefixHash, string DeviceHash, UaClass UaClass, int PepperVersion);

public interface IPlayClientContext
{
    /// <summary>Null when the hash pepper is not configured.</summary>
    PlayClient? Describe();
}

/// <summary>Single use for play tokens (risk-areas P4.1): Redis <c>SET NX</c> on the token id with a TTL.</summary>
public interface IPlayTokenReplayStore
{
    /// <summary>True the first time a token id is seen; false for every replay.</summary>
    Task<bool> TryConsumeAsync(Guid tokenId, TimeSpan ttl, CancellationToken ct);
}
