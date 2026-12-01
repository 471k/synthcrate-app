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

    /// <summary>
    /// Soft-deletes the release (PD31, D19 DL1). The handler deletes its tracks with the same instant, which is how a
    /// restore tells them from tracks deleted earlier on their own (DL7). Deleting a deleted release changes nothing.
    /// </summary>
    public void Delete(DateTime now)
    {
        if (DeletedAt is not null) return;
        DeletedAt = now;
        UpdatedAt = now;
    }

    /// <summary>An admin restore within the window (DL7).</summary>
    public void RestoreDeleted(DateTime now)
    {
        if (DeletedAt is null) return;
        DeletedAt = null;
        UpdatedAt = now;
    }

    /// <summary>
    /// The purge job removed the cover of a release deleted past the restore window (D19 DL3, added in D22). A restore
    /// after this brings the release back without a cover.
    /// </summary>
    public void PurgeCover(DateTime now)
    {
        CoverObjectKey = null;
        UpdatedAt = now;
    }

    /// <summary>
    /// Sets or clears the cover (D18 CV1): a bare key on the public bucket under <c>images/releases/{releaseId}/</c>.
    /// The URL is computed when mapping, so a change of public address needs no data change.
    /// </summary>
    public void SetCover(string? key, DateTime now)
    {
        CoverObjectKey = key;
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

    /// <summary>
    /// Moderation restore across stacked decisions (risk-areas P5.2): back to <paramref name="status"/>, the status the
    /// reversed decision replaced, remembering <paramref name="previous"/> when that status is itself Hidden or
    /// TakenDown (hidden, then taken down: reversing the takedown leaves it hidden, and reversing the hide then
    /// publishes it again).
    /// </summary>
    public void RestoreTo(ReleaseStatus status, ReleaseStatus? previous, DateTime now)
    {
        if (Status is not (ReleaseStatus.Hidden or ReleaseStatus.TakenDown))
            throw new BusinessRuleViolationException($"Only a hidden or taken-down release can be restored; it is {Status}.");
        Status = status;
        PreviousStatus = status is ReleaseStatus.Hidden or ReleaseStatus.TakenDown ? previous : null;
        if (status != ReleaseStatus.Hidden) HiddenReason = null;
        if (status != ReleaseStatus.TakenDown) TakenDownByDecisionId = null;
        UpdatedAt = now;
    }

    /// <summary>
    /// An earlier decision was reversed while a later one still applies: the later one, when reversed, must return the
    /// release to <paramref name="previous"/> instead of the status the reversed decision had set.
    /// </summary>
    public void ReplaceRememberedStatus(ReleaseStatus previous, DateTime now)
    {
        if (Status is not (ReleaseStatus.Hidden or ReleaseStatus.TakenDown)) return;
        PreviousStatus = previous;
        UpdatedAt = now;
    }
}
