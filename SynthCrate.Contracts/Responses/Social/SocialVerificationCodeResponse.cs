namespace SynthCrate.Contracts.Responses.Social;

public record SocialVerificationCodeResponse(string Code, DateTime ExpiresAt);
