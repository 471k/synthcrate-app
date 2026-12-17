using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Catalog.Covers;
using SynthCrate.Application.Catalog.Delete;
using SynthCrate.Application.Common.Images;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Jobs;

/// <summary>
/// Removes the stored files of catalog rows deleted more than <c>CatalogDelete:RestoreDays</c> (30) days ago (D19 DL3),
/// daily. Rows are never hard-deleted, and each row is saved on its own, so a failure leaves the others consistent.
/// <list type="bullet">
/// <item>Tracks that still have an original: delete the object through <see cref="IAudioStorage"/> (the private bucket;
/// a missing object counts as deleted), and its preview clip the same way (PD147; normally already removed by
/// <c>PreviewSyncJob</c> when the track was deleted), then clear the keys (<see cref="Track.PurgeStorage"/>).</item>
/// <item>Releases that still have a cover (added in D22, once D18's covers and this job were both on <c>main</c>): delete
/// the object on the public bucket through <see cref="IR2Service"/>, only under the release's own prefix (D18 CV3; a key
/// outside it is left to the orphan sweep, which no longer sees it referenced), then clear the key
/// (<see cref="Release.PurgeCover"/>). A restore afterwards brings the release back without a cover.</item>
/// </list>
/// One Information line per run (rows examined, purged, failed) and one Warning per failure, ids only: never a key or
/// URL.
/// </summary>
public class DeletedCatalogPurgeJob(
    IAppDbContext db,
    IAudioStorage audio,
    IR2Service images,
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
            .Where(t => t.DeletedAt != null && t.DeletedAt < cutoff && (t.OriginalObjectKey != null || t.PreviewObjectKey != null))
            .OrderBy(t => t.DeletedAt)
            .ToListAsync(ct);

        int deleted = 0;
        int failed = 0;
        foreach (Track track in due)
        {
            try
            {
                if (track.OriginalObjectKey is not null) await audio.DeleteAsync(track.OriginalObjectKey, ct);
                if (track.PreviewObjectKey is not null) await audio.DeleteAsync(track.PreviewObjectKey, ct);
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

        // IgnoreQueryFilters: approved usage (architecture.md); this job reads deleted rows only.
        List<Release> releasesDue = await db.Releases.IgnoreQueryFilters()
            .Where(r => r.DeletedAt != null && r.DeletedAt < cutoff && r.CoverObjectKey != null)
            .OrderBy(r => r.DeletedAt)
            .ToListAsync(ct);

        int coversPurged = 0;
        int coversFailed = 0;
        foreach (Release release in releasesDue)
        {
            try
            {
                await PublicImageUpload.DeleteIfUnderPrefixAsync(
                    images, ReleaseCoverKeys.OwnedPrefix(release.Id), release.CoverObjectKey, ct);
                release.PurgeCover(now);
                await db.SaveChangesAsync(ct);
                coversPurged++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                coversFailed++;
                logger.LogWarning(ex, "DeletedCatalogPurgeJob: cover of release {ReleaseId} not purged", release.Id);
            }
        }

        logger.LogInformation(
            "DeletedCatalogPurgeJob checked {Tracks} deleted tracks past the {Days}-day window: {Deleted} purged, {Failed} failed; " +
            "{Releases} deleted releases with a cover: {CoversPurged} covers purged, {CoversFailed} failed",
            due.Count, options.Value.RestoreDays, deleted, failed, releasesDue.Count, coversPurged, coversFailed);
    }
}
