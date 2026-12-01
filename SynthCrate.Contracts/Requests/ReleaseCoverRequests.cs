namespace SynthCrate.Contracts.Requests;

/// <summary>Start a release cover upload (D18): the type the browser will PUT, nothing else.</summary>
public record StartReleaseCoverUploadRequest(string ContentType);

/// <summary>Finish a cover upload: the <c>uploadId</c> the start returned (<c>{32 hex}.{jpg|png|webp}</c>).</summary>
public record CompleteReleaseCoverUploadRequest(string UploadId);
