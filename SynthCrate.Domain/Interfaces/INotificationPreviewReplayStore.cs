namespace SynthCrate.Domain.Interfaces;

/// <summary>D32 (EP3): single use for email preview links. Redis <c>SET NX</c> on the token id with a TTL, never in memory.</summary>
public interface INotificationPreviewReplayStore
{
    /// <summary>True the first time a token id is seen; false for every reuse.</summary>
    Task<bool> TryConsumeAsync(Guid tokenId, TimeSpan ttl, CancellationToken ct);
}
