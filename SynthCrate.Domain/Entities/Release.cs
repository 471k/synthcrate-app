using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;

namespace SynthCrate.Domain.Entities;

/// <summary>
/// A release by one creator (an <see cref="Artist"/>). A single is a release with one track. Status changes only
/// through the methods below. <see cref="Hide"/> and <see cref="TakeDown"/> remember the status they replaced in
/// <see cref="PreviousStatus"/>, and <see cref="Restore"/> returns exactly that status (risk-areas P1.2).
/// </summary>
public class Release : AuditedEntity
{
    private Release() { }

    public Release(Guid artistId, string title, string slug)
    {
        ArtistId = artistId;
        Title = title;
        Slug = slug;
    }

    public Guid ArtistId { get; private set; }
    public Artist Artist { get; private set; } = null!;
    public string Title { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public ReleaseStatus Status { get; private set; } = ReleaseStatus.Draft;
    public ReleaseStatus? PreviousStatus { get; private set; }
    public DateTime? PublishedAt { get; private set; }
    public string? CoverObjectKey { get; private set; }
    public string? HiddenReason { get; private set; }
    public Guid? TakenDownByDecisionId { get; private set; }

    public ICollection<Track> Tracks { get; private set; } = [];

    public void Rename(string title, DateTime now)
    {
        Title = title;
        UpdatedAt = now;
    }

    public void Publish(DateTime now)
    {
        if (Status != ReleaseStatus.Draft)
            throw new BusinessRuleViolationException($"A release can be published only from Draft; it is {Status}.");
        Status = ReleaseStatus.Published;
        PublishedAt ??= now;
        UpdatedAt = now;
    }

    /// <summary>Hides the release. Hiding a hidden release changes nothing, so the remembered status survives.</summary>
    public void Hide(string reason, DateTime now)
    {
        if (Status == ReleaseStatus.Hidden) return;
        if (Status == ReleaseStatus.TakenDown)
            throw new BusinessRuleViolationException("A taken-down release cannot be hidden; restore it first.");
        PreviousStatus = Status;
        Status = ReleaseStatus.Hidden;
        HiddenReason = reason;
        UpdatedAt = now;
    }

    /// <summary>Takes the release down for a moderation decision. Taking down a taken-down release changes nothing.</summary>
    public void TakeDown(Guid decisionId, DateTime now)
    {
        if (Status == ReleaseStatus.TakenDown) return;
        PreviousStatus = Status;
        Status = ReleaseStatus.TakenDown;
        TakenDownByDecisionId = decisionId;
        UpdatedAt = now;
    }

    /// <summary>Returns the release to exactly the status that <see cref="Hide"/> or <see cref="TakeDown"/> replaced.</summary>
    public void Restore(DateTime now)
    {
        if (Status is not (ReleaseStatus.Hidden or ReleaseStatus.TakenDown) || PreviousStatus is null)
            throw new BusinessRuleViolationException($"Only a hidden or taken-down release can be restored; it is {Status}.");
        Status = PreviousStatus.Value;
        PreviousStatus = null;
        HiddenReason = null;
        TakenDownByDecisionId = null;
        UpdatedAt = now;
    }
}
