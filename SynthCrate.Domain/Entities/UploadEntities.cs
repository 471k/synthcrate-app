namespace SynthCrate.Domain.Entities;

/// <summary>
/// One audio upload started by a creator (risk-areas P3.1): the presigned incoming key the server built, so the
/// completion step acts only on a key it issued, and the rolling-24-hour count behind <c>uploads_per_day</c>.
/// </summary>
public class UploadStart
{
    private UploadStart() { }

    public UploadStart(Guid artistId, Guid trackId, string incomingKey, DateTime startedAt)
    {
        ArtistId = artistId;
        TrackId = trackId;
        IncomingKey = incomingKey;
        StartedAt = startedAt;
    }

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ArtistId { get; private set; }
    public Guid TrackId { get; private set; }
    public string IncomingKey { get; private set; } = string.Empty;
    public DateTime StartedAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }

    public void Complete(DateTime now) => CompletedAt = now;
}

/// <summary>
/// An admin's per-creator override of one upload limit (risk-areas P3.3). Replaces the tier-multiplied value for
/// that limit; audit-logged through the command that sets it.
/// </summary>
public class CreatorLimitOverride
{
    private CreatorLimitOverride() { }

    public CreatorLimitOverride(Guid artistId, string limitKey, long value, Guid setByUserId, DateTime setAt)
    {
        ArtistId = artistId;
        LimitKey = limitKey;
        Value = value;
        SetByUserId = setByUserId;
        SetAt = setAt;
    }

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ArtistId { get; private set; }
    public string LimitKey { get; private set; } = string.Empty;
    public long Value { get; private set; }
    public Guid SetByUserId { get; private set; }
    public DateTime SetAt { get; private set; }

    public void Change(long value, Guid setByUserId, DateTime now)
    {
        Value = value;
        SetByUserId = setByUserId;
        SetAt = now;
    }
}
