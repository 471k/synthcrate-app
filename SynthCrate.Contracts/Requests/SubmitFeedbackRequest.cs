namespace SynthCrate.Contracts.Requests;

public record SubmitFeedbackRequest(
    string Type,
    string Title,
    string Body,
    IReadOnlyList<string>? AttachmentUrls = null);
