namespace SynthCrate.Contracts.Requests;

/// <summary>Admin: a creator's upload trust tier, <c>New</c>, <c>Standard</c> or <c>Trusted</c> (risk-areas P3.3).</summary>
public record SetUploadTrustTierRequest(string Tier);

/// <summary>
/// Admin: override one upload limit for one creator (<c>uploads_per_day</c>, <c>tracks_total</c>,
/// <c>storage_bytes_total</c>, <c>pending_uploads</c>). A null value removes the override.
/// </summary>
public record SetCreatorLimitOverrideRequest(string LimitKey, long? Value);
