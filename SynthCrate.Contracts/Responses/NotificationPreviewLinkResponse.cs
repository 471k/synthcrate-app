namespace SynthCrate.Contracts.Responses;

/// <summary>D32 (EP1): a single-use link to one email's preview, valid until <paramref name="ExpiresAt"/> (60 seconds).</summary>
public record NotificationPreviewLinkResponse(string Url, DateTime ExpiresAt);
