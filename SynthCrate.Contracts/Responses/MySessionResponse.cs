namespace SynthCrate.Contracts.Responses;

/// <summary>
/// D68 (SE6): one of the caller's signed-in devices. <paramref name="Device"/> is browser and system ("Firefox on
/// Windows"), or null when the browser said nothing usable. No IP address, no place and no token.
/// </summary>
public record MySessionResponse(Guid Id, string? Device, DateTime SignedInAt, DateTime LastUsedAt, bool IsCurrent);
