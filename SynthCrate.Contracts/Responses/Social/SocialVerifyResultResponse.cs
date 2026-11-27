namespace SynthCrate.Contracts.Responses.Social;

public record SocialVerifyResultResponse(bool Verified, string? FailureReason);
