namespace SynthCrate.Contracts.Requests;

public record PresignUploadRequest(string ObjectKey, string ContentType);
