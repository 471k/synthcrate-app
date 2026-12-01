namespace SynthCrate.Contracts.Responses;

/// <summary>
/// A presigned PUT for one profile image (D16). The browser sends the file there with <c>Content-Type</c> set to
/// <paramref name="ContentType"/>, then completes with <paramref name="UploadId"/>.
/// </summary>
public record StartProfileImageUploadResponse(string UploadUrl, string UploadId, string ContentType, DateTime ExpiresAt, long MaxBytes);
