namespace SynthCrate.Contracts.Requests;

/// <summary>Hide or show a track's public AI score (AI detection P3.2). A reason (≤ 300 characters) is required to hide.</summary>
public record SetAiScoreVisibilityRequest(bool Hidden, string? Reason);
