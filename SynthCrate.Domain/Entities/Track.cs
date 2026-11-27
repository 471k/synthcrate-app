using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;

namespace SynthCrate.Domain.Entities;

/// <summary>
/// A track on a release, owned by its creator (an <see cref="Artist"/>). Lifecycle (instructions §9.1):
/// <c>Uploaded → Processing → Processed → Published</c>, plus <c>Failed</c>, <c>Hidden</c> and <c>TakenDown</c>.
/// Status changes only through the methods below; an invalid transition throws a domain exception.
/// <see cref="Hide"/> and <see cref="TakeDown"/> remember the status they replaced, and <see cref="Restore"/> returns
/// exactly that status (risk-areas P1.2).
/// </summary>
public class Track : AuditedEntity
{
    private Track() { }

    public Track(Guid releaseId, Guid artistId, string title, string slug, Guid? genreId)
    {
        ReleaseId = releaseId;
        ArtistId = artistId;
        Title = title;
        Slug = slug;
        GenreId = genreId;
    }

    public Guid ReleaseId { get; private set; }
    public Release Release { get; private set; } = null!;
    public Guid ArtistId { get; private set; }
    public Artist Artist { get; private set; } = null!;
    public string Title { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public TrackStatus Status { get; private set; } = TrackStatus.Uploaded;
    public TrackStatus? PreviousStatus { get; private set; }
    public Guid? GenreId { get; private set; }
    public int? DurationMs { get; private set; }
    public string? OriginalObjectKey { get; private set; }
    public string? OriginalContentType { get; private set; }
    public long? OriginalBytes { get; private set; }
    public string? OriginalSha256 { get; private set; }
    public DateTime? PublishedAt { get; private set; }
    public string? FailureReason { get; private set; }
    public string? HiddenReason { get; private set; }
    public Guid? TakenDownByDecisionId { get; private set; }

    public void Edit(string title, Guid? genreId, DateTime now)
    {
        Title = title;
        GenreId = genreId;
        UpdatedAt = now;
    }

    public void BeginProcessing(DateTime now)
    {
        RequireStatus(TrackStatus.Uploaded, "start processing");
        Status = TrackStatus.Processing;
        UpdatedAt = now;
    }

    public void MarkProcessed(DateTime now)
    {
        RequireStatus(TrackStatus.Processing, "finish processing");
        Status = TrackStatus.Processed;
        FailureReason = null;
        UpdatedAt = now;
    }

    public void MarkFailed(string reason, DateTime now)
    {
        if (Status is not (TrackStatus.Uploaded or TrackStatus.Processing))
            throw new BusinessRuleViolationException($"Only a track being uploaded or processed can fail; it is {Status}.");
        Status = TrackStatus.Failed;
        FailureReason = reason;
        UpdatedAt = now;
    }

    public void Publish(DateTime now)
    {
        RequireStatus(TrackStatus.Processed, "be published");
        Status = TrackStatus.Published;
        PublishedAt ??= now;
        UpdatedAt = now;
    }

    /// <summary>Hides the track. Hiding a hidden track changes nothing, so the remembered status survives.</summary>
    public void Hide(string reason, DateTime now)
    {
        if (Status == TrackStatus.Hidden) return;
        if (Status == TrackStatus.TakenDown)
            throw new BusinessRuleViolationException("A taken-down track cannot be hidden; restore it first.");
        PreviousStatus = Status;
        Status = TrackStatus.Hidden;
        HiddenReason = reason;
        UpdatedAt = now;
    }

    /// <summary>Takes the track down for a moderation decision. Taking down a taken-down track changes nothing.</summary>
    public void TakeDown(Guid decisionId, DateTime now)
    {
        if (Status == TrackStatus.TakenDown) return;
        PreviousStatus = Status;
        Status = TrackStatus.TakenDown;
        TakenDownByDecisionId = decisionId;
        UpdatedAt = now;
    }

    /// <summary>Returns the track to exactly the status that <see cref="Hide"/> or <see cref="TakeDown"/> replaced.</summary>
    public void Restore(DateTime now)
    {
        if (Status is not (TrackStatus.Hidden or TrackStatus.TakenDown) || PreviousStatus is null)
            throw new BusinessRuleViolationException($"Only a hidden or taken-down track can be restored; it is {Status}.");
        Status = PreviousStatus.Value;
        PreviousStatus = null;
        HiddenReason = null;
        TakenDownByDecisionId = null;
        UpdatedAt = now;
    }

    private void RequireStatus(TrackStatus expected, string action)
    {
        if (Status != expected)
            throw new BusinessRuleViolationException($"A track can {action} only from {expected}; it is {Status}.");
    }
}
