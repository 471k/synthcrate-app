namespace SynthCrate.Contracts.Requests;

public record UpdateFeedbackStatusRequest(
    string Status,
    string? AdminNote);
