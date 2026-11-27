namespace SynthCrate.Contracts.Responses;

public record FeedbackReportResponse(
    Guid Id,
    string Type,
    string Title,
    string Body,
    string Status,
    string SubmitterRole,
    string? AdminNote,
    DateTime CreatedAt,
    DateTime? ResolvedAt,
    IReadOnlyList<string>? AttachmentUrls = null);
