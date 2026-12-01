namespace SynthCrate.Contracts.Requests;

/// <summary>Start a profile photo or header upload (D16): the type the browser will PUT, nothing else.</summary>
public record StartProfileImageUploadRequest(string ContentType);

/// <summary>Finish an upload: the <c>uploadId</c> the start returned (<c>{32 hex}.{jpg|png|webp}</c>).</summary>
public record CompleteProfileImageUploadRequest(string UploadId);
