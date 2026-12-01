using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Catalog.Delete;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Jobs;

/// <summary>
/// Removes the audio of tracks deleted more than <c>CatalogDelete:RestoreDays</c> (30) days ago (D19 DL3), daily. For each
/// such track that still has an original: delete the object through <see cref="IAudioStorage"/> (the private bucket; a
/// missing object counts as deleted), then clear the keys on the row (<see cref="Track.PurgeStorage"/>) and save, one
/// track at a time, so a failure leaves the others consistent. Rows are never hard-deleted. Release covers aren't
/// purged here: covers arrive with D18, which wasn't on <c>main</c> when this job was written (run report).
///
/// One Information line per run (tracks examined, objects deleted, failures) and one Warning per failure, ids only:
/// never a key or URL.
/// </summary>
public class DeletedCatalogPurgeJob(
    IAppDbContext db,
    IAudioStorage audio,
    IOptions<CatalogDeleteOptions> options,
    TimeProvider clock,
    ILogger<DeletedCatalogPurgeJob> logger)
{
    public async Task RunAsync(CancellationToken ct = default)
    {
        DateTime now = clock.GetUtcNow().UtcDateTime;
        DateTime cutoff = now.AddDays(-options.Value.RestoreDays);

        // IgnoreQueryFilters: approved usage (architecture.md); this job reads deleted rows only.
        List<Track> due = await db.Tracks.IgnoreQueryFilters()
            .Where(t => t.DeletedAt != null && t.DeletedAt < cutoff && t.OriginalObjectKey != null)
            .OrderBy(t => t.DeletedAt)
            .ToListAsync(ct);

        int deleted = 0;
        int failed = 0;
        foreach (Track track in due)
        {
            try
            {
                await audio.DeleteAsync(track.OriginalObjectKey!, ct);
                track.PurgeStorage(now);
                await db.SaveChangesAsync(ct);
                deleted++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed++;
                logger.LogWarning(ex, "DeletedCatalogPurgeJob: track {TrackId} not purged", track.Id);
            }
        }

        logger.LogInformation("DeletedCatalogPurgeJob checked {Tracks} deleted tracks past the {Days}-day window: {Deleted} purged, {Failed} failed",
            due.Count, options.Value.RestoreDays, deleted, failed);
    }
}
