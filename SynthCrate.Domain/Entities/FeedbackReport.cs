using SynthCrate.Domain.Enums;

namespace SynthCrate.Domain.Entities;

public class FeedbackReport
{
    private FeedbackReport() { }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid SubmitterUserId { get; private set; }
    public string SubmitterRole { get; private set; } = string.Empty;
    public FeedbackType Type { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public FeedbackStatus Status { get; private set; } = FeedbackStatus.Open;
    public string? AdminNote { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; private set; }

    // Optional screenshots/short video clips uploaded via the same R2 presign flow
    // used elsewhere (Design revisions, appointment reference images).
    public List<string> AttachmentUrls { get; private set; } = [];

    public ICollection<FeedbackMessage> Messages { get; private set; } = [];

    public static FeedbackReport Create(
        Guid submitterUserId,
        string submitterRole,
        FeedbackType type,
        string title,
        string body,
        IReadOnlyList<string>? attachmentUrls = null)
    {
        return new FeedbackReport
        {
            SubmitterUserId = submitterUserId,
            SubmitterRole = submitterRole,
            Type = type,
            Title = title.Trim(),
            Body = body.Trim(),
            AttachmentUrls = attachmentUrls?.ToList() ?? [],
        };
    }

    public void UpdateStatus(FeedbackStatus status, string? adminNote)
    {
        Status = status;
        AdminNote = adminNote?.Trim();
        ResolvedAt = status is FeedbackStatus.Resolved or FeedbackStatus.Dismissed
            ? DateTime.UtcNow
            : null;
    }

    /// <summary>Admin can access any ticket; everyone else only their own.</summary>
    public bool IsAccessibleBy(Guid userId, string role) =>
        string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)
        || SubmitterUserId == userId;
}
