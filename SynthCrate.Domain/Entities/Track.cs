using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Provenance;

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

    public Track(Guid releaseId, Guid artistId, string title, string slug, Guid? genreId, Guid? subGenreId = null)
    {
        ReleaseId = releaseId;
        ArtistId = artistId;
        Title = title;
        Slug = slug;
        GenreId = genreId;
        SubGenreId = subGenreId;
    }

    public Guid ReleaseId { get; private set; }
    public Release Release { get; private set; } = null!;
    public Guid ArtistId { get; private set; }
    public Artist Artist { get; private set; } = null!;
    public string Title { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public TrackStatus Status { get; private set; } = TrackStatus.Uploaded;
    public TrackStatus? PreviousStatus { get; private set; }

    /// <summary>The track's genre: a family (D50 GS1). Needed to publish (<see cref="Publish"/>, PD101).</summary>
    public Guid? GenreId { get; private set; }

    /// <summary>
    /// Optional: a sub-genre of <see cref="GenreId"/>'s family (PD105). That it belongs to the family is checked where
    /// the genre rows are at hand (the catalog commands), not here.
    /// </summary>
    public Guid? SubGenreId { get; private set; }
    public int? DurationMs { get; private set; }
    public string? OriginalObjectKey { get; private set; }
    public string? OriginalContentType { get; private set; }
    public long? OriginalBytes { get; private set; }
    public string? OriginalSha256 { get; private set; }
    public DateTime? PublishedAt { get; private set; }
    public string? FailureReason { get; private set; }
    public string? HiddenReason { get; private set; }
    public Guid? TakenDownByDecisionId { get; private set; }

    /// <summary>
    /// Duration and bitrate checks need audio inspection, which is decision F12; until an inspector exists every
    /// accepted original is marked pending inspection (risk-areas P3.1).
    /// </summary>
    public bool InspectionPending { get; private set; }

    /// <summary>Set when publishing is blocked by an upload rule (a cross-creator duplicate under BlockPublish).</summary>
    public string? PublishBlockedReason { get; private set; }

    /// <summary>Stored rendition and preview sizes (risk-areas P7.3): null until the audio worker exists (F12).</summary>
    public long? RenditionBytes { get; private set; }
    public long? PreviewBytes { get; private set; }

    /// <summary>
    /// The preview clip (PD140): a key the server built (<c>audio/preview/{trackId}/{uuid}.m4a</c>, never user input), the
    /// window it covers in the original, its bitrate and when it was made. All null until the preview worker attaches one.
    /// </summary>
    public string? PreviewObjectKey { get; private set; }
    public int? PreviewStartMs { get; private set; }
    public int? PreviewDurationMs { get; private set; }
    public int? PreviewBitrateKbps { get; private set; }
    public DateTime? PreviewReadyAt { get; private set; }

    /// <summary>A preview object exists and is not empty.</summary>
    public bool HasPreview => PreviewObjectKey is not null && PreviewBytes > 0;

    /// <summary>
    /// Records the preview the worker made (PD140). Allowed while the track is being processed (Uploaded, Processing,
    /// Processed), and on a Published track (PD146: a preview made again after a takedown, hide or delete was reversed).
    /// Anything else (Failed, Hidden, TakenDown) is refused: a track the public must not hear gets no new preview.
    /// </summary>
    public void AttachPreview(string objectKey, long bytes, int startMs, int durationMs, int bitrateKbps, DateTime now)
    {
        if (Status is not (TrackStatus.Uploaded or TrackStatus.Processing or TrackStatus.Processed or TrackStatus.Published))
            throw new BusinessRuleViolationException($"A preview can be attached only while the track is processed or published; it is {Status}.");
        if (string.IsNullOrWhiteSpace(objectKey)) throw new BusinessRuleViolationException("A preview needs a storage key.");
        if (bytes <= 0) throw new BusinessRuleViolationException("A preview can't be empty.");
        if (startMs < 0 || durationMs <= 0 || bitrateKbps <= 0)
            throw new BusinessRuleViolationException("A preview needs a start of 0 or more, and a positive length and bitrate.");
        PreviewObjectKey = objectKey;
        PreviewBytes = bytes;
        PreviewStartMs = startMs;
        PreviewDurationMs = durationMs;
        PreviewBitrateKbps = bitrateKbps;
        PreviewReadyAt = now;
        UpdatedAt = now;
    }

    /// <summary>
    /// Forgets the preview (takedown, hide, delete: PD147) and returns the key whose object the caller deletes, or null
    /// when there was none.
    /// </summary>
    public string? DropPreview(DateTime now)
    {
        string? key = PreviewObjectKey;
        if (key is null && PreviewBytes is null) return null;
        ClearPreviewFields();
        UpdatedAt = now;
        return key;
    }

    /// <summary>
    /// The duration the preview worker measured, kept only while none is known (audio inspection proper is F12: caps and
    /// <see cref="InspectionPending"/> are unchanged).
    /// </summary>
    public void RecordMeasuredDuration(int durationMs, DateTime now)
    {
        if (DurationMs is not null || durationMs <= 0) return;
        DurationMs = durationMs;
        UpdatedAt = now;
    }

    private void ClearPreviewFields()
    {
        PreviewObjectKey = null;
        PreviewBytes = null;
        PreviewStartMs = null;
        PreviewDurationMs = null;
        PreviewBitrateKbps = null;
        PreviewReadyAt = null;
    }

    /// <summary>
    /// Records an accepted original (risk-areas P3.1): a key the server built, the sniffed content type and the size
    /// read from storage. Allowed while the track waits for audio or after a failed upload, which it resets.
    /// </summary>
    /// <summary>
    /// Soft-deletes the track (PD31, D19 DL1): it leaves every public surface at once (the global <c>DeletedAt</c> filter and
    /// <c>CatalogVisibility</c>), its slug stays reserved, and its history rows stay. Deleting a deleted track changes nothing.
    /// </summary>
    public void Delete(DateTime now)
    {
        if (DeletedAt is not null) return;
        DeletedAt = now;
        UpdatedAt = now;
    }

    /// <summary>An admin restore within the window (DL7): the track returns with the status it had, which never changed.</summary>
    public void RestoreDeleted(DateTime now)
    {
        if (DeletedAt is null) return;
        DeletedAt = null;
        UpdatedAt = now;
    }

    /// <summary>True once the purge job removed the original after the restore window (DL3): it can't be restored then.</summary>
    public bool StoragePurged => StoragePurgedAt is not null;

    /// <summary>When the purge job removed this deleted track's audio (DL3); null otherwise.</summary>
    public DateTime? StoragePurgedAt { get; private set; }

    /// <summary>
    /// After the restore window the audio is gone from storage (DL3): the keys and sizes are cleared so nothing points at
    /// a deleted object and the orphan sweep stops protecting it. Rows are never hard-deleted.
    /// </summary>
    public void PurgeStorage(DateTime now)
    {
        OriginalObjectKey = null;
        OriginalContentType = null;
        OriginalBytes = null;
        RenditionBytes = null;
        ClearPreviewFields();
        StoragePurgedAt = now;
        UpdatedAt = now;
    }

    public void AttachOriginal(string objectKey, string contentType, long bytes, bool inspectionPending, DateTime now)
    {
        if (Status is not (TrackStatus.Uploaded or TrackStatus.Failed))
            throw new BusinessRuleViolationException($"Audio can be uploaded only before the track is processed; it is {Status}.");
        Status = TrackStatus.Uploaded;
        FailureReason = null;
        OriginalObjectKey = objectKey;
        OriginalContentType = contentType;
        OriginalBytes = bytes;
        OriginalSha256 = null;
        PublishBlockedReason = null;
        InspectionPending = inspectionPending;
        UpdatedAt = now;
    }

    /// <summary>Stores the SHA-256 of the stored original (HashOriginalJob, P3.2).</summary>
    public void RecordOriginalHash(string sha256Hex, DateTime now)
    {
        OriginalSha256 = sha256Hex;
        UpdatedAt = now;
    }

    /// <summary>
    /// Rejects the stored original after acceptance (an identical re-upload by the same creator, P3.2): the track
    /// fails with the reason and forgets the file, whose object the caller deletes.
    /// </summary>
    public void RejectOriginal(string reason, DateTime now)
    {
        MarkFailed(reason, now);
        OriginalObjectKey = null;
        OriginalContentType = null;
        OriginalBytes = null;
        OriginalSha256 = null;
        InspectionPending = false;
    }

    public void BlockPublish(string reason, DateTime now)
    {
        PublishBlockedReason = reason;
        UpdatedAt = now;
    }

    /// <summary>
    /// An admin's reason for hiding this track's AI detection score from its public page (AI detection P1.2). It
    /// survives rescans and hides the public score only: the creator and admins still see the result.
    /// </summary>
    public string? AiScoreHiddenReason { get; private set; }

    public void HideAiScore(string reason, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessRuleViolationException("Give a reason for hiding the AI score.");
        AiScoreHiddenReason = reason.Trim();
        UpdatedAt = now;
    }

    public void ShowAiScore(DateTime now)
    {
        AiScoreHiddenReason = null;
        UpdatedAt = now;
    }

    /// <summary>How the track was made (risk-areas P2). Required, complete and attested before publishing.</summary>
    public TrackProvenance? Provenance { get; private set; }

    /// <summary>Attaches the track's provenance row (once; later saves edit the same row).</summary>
    public TrackProvenance EnsureProvenance(DateTime now)
    {
        Provenance ??= new TrackProvenance(Id, now);
        return Provenance;
    }

    public const string GenreRequiredToPublishMessage = "Before publishing, choose a genre.";

    public void Edit(string title, Guid? genreId, Guid? subGenreId, DateTime now)
    {
        Title = title;
        GenreId = genreId;
        SubGenreId = subGenreId;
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

    /// <summary>
    /// Publishes a processed track. Requires complete provenance attested at a wording version that exists
    /// (risk-areas P2.2), with at least one part made by AI (PD38, the AI-only store), and a genre (D50 GS6, PD101);
    /// <paramref name="knownAttestationVersions"/> are the versions on record. The genre rule is part of this
    /// transition only: a track published before the rule stays published, and <see cref="Restore"/> and
    /// <see cref="RestoreTo"/> don't come through here.
    /// </summary>
    public void Publish(DateTime now, IReadOnlySet<int> knownAttestationVersions)
    {
        RequireStatus(TrackStatus.Processed, "be published");
        if (PublishBlockedReason is not null)
            throw new BusinessRuleViolationException(PublishBlockedReason);
        if (Provenance is null)
            throw new BusinessRuleViolationException("Before publishing, declare how this track was made (AI provenance).");
        if (!Provenance.IsComplete)
            throw new BusinessRuleViolationException("Before publishing, finish the AI provenance and accept the attestation.");
        if (!Provenance.MeetsAiOnlyRule)
            throw new BusinessRuleViolationException(ProvenanceRules.AiOnlyMessage);
        if (!knownAttestationVersions.Contains(Provenance.AttestationVersion))
            throw new BusinessRuleViolationException("The attestation you accepted is not on record. Accept the current attestation again.");
        if (GenreId is null)
            throw new BusinessRuleViolationException(GenreRequiredToPublishMessage);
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

    /// <summary>
    /// Moderation restore across stacked decisions (risk-areas P5.2): back to <paramref name="status"/>, the status the
    /// reversed decision replaced, remembering <paramref name="previous"/> when that status is itself Hidden or
    /// TakenDown (hidden, then taken down: reversing the takedown leaves it hidden, and reversing the hide then
    /// publishes it again).
    /// </summary>
    public void RestoreTo(TrackStatus status, TrackStatus? previous, DateTime now)
    {
        if (Status is not (TrackStatus.Hidden or TrackStatus.TakenDown))
            throw new BusinessRuleViolationException($"Only a hidden or taken-down track can be restored; it is {Status}.");
        Status = status;
        PreviousStatus = status is TrackStatus.Hidden or TrackStatus.TakenDown ? previous : null;
        if (status != TrackStatus.Hidden) HiddenReason = null;
        if (status != TrackStatus.TakenDown) TakenDownByDecisionId = null;
        UpdatedAt = now;
    }

    /// <summary>
    /// An earlier decision was reversed while a later one still applies: the later one, when reversed, must return the
    /// track to <paramref name="previous"/> instead of the status the reversed decision had set.
    /// </summary>
    public void ReplaceRememberedStatus(TrackStatus previous, DateTime now)
    {
        if (Status is not (TrackStatus.Hidden or TrackStatus.TakenDown)) return;
        PreviousStatus = previous;
        UpdatedAt = now;
    }

    private void RequireStatus(TrackStatus expected, string action)
    {
        if (Status != expected)
            throw new BusinessRuleViolationException($"A track can {action} only from {expected}; it is {Status}.");
    }
}
