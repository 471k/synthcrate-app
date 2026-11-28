namespace SynthCrate.Contracts.Responses;

/// <summary>
/// Where to PUT the original audio (risk-areas P3.1). The key is server-built and never returned. Send the file with
/// <c>Content-Type: application/octet-stream</c> (the signed type); the server works out the real type from the
/// file's first bytes when you call complete.
/// </summary>
public record StartOriginalUploadResponse(string UploadUrl, string SignedContentType, DateTime ExpiresAt, long MaxBytes, IReadOnlyList<string> AcceptedFormats);

/// <summary>One upload limit as it applies to the creator now.</summary>
public record CreatorQuotaItemResponse(string Key, string Label, long Used, long Limit, bool Overridden);

/// <summary>
/// A creator's upload limits (risk-areas P3.3); <c>UploadsPerDayResetsAt</c> is when a daily slot frees up.
/// <c>MaxFileBytes</c> (the creator's own read only) lets the client refuse a file that is too large before starting
/// an upload, which would use one of the day's uploads.
/// </summary>
public record CreatorQuotaResponse(string Tier, List<CreatorQuotaItemResponse> Items, DateTime? UploadsPerDayResetsAt, long? MaxFileBytes = null);
