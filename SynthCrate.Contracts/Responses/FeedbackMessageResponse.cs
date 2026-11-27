namespace SynthCrate.Contracts.Responses;

public record FeedbackMessageResponse(
    Guid Id,
    Guid FeedbackReportId,
    Guid AuthorUserId,
    string AuthorRole,
    string Body,
    DateTime CreatedAt);
