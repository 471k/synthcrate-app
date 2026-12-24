namespace SynthCrate.Application.Previews;

/// <summary>
/// Remembers which tracks the daily preview sweep has queued lately (PD154), so a track whose render keeps failing is
/// tried again only after <see cref="PreviewOptions.BackfillRetryHours"/> and never holds up the tracks behind it. A mark
/// is a hint, not a record: losing one only means an earlier retry.
/// </summary>
public interface IPreviewBackfillMarks
{
    /// <summary>The ones among <paramref name="ids"/> that carry a mark that has not expired.</summary>
    Task<IReadOnlySet<Guid>> FindRecentAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);

    /// <summary>Marks every one of <paramref name="ids"/> for <paramref name="ttl"/>.</summary>
    Task MarkAsync(IReadOnlyCollection<Guid> ids, TimeSpan ttl, CancellationToken ct);
}
