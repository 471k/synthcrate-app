using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Application.AiDetection;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Uploads;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Moderation;

namespace SynthCrate.Infrastructure.Jobs;

/// <summary>
/// Identical-file detection (risk-areas P3.2). Streams the stored original through SHA-256 (never loading the whole
/// file), stores the hash, then applies the rules:
/// - the same creator already has a track with identical bytes: the new upload is rejected (the track fails with a
///   message naming the existing track) and its object deleted;
/// - a different creator has identical bytes: <c>Upload:DuplicateAcrossCreatorsAction</c> decides: <c>Allow</c>,
///   <c>FlagForReview</c> (default: a <c>DuplicateAudio</c> moderation flag) or <c>BlockPublish</c> (the flag, and
///   publishing held until an admin reviews it).
/// A file that passes goes on to audio processing (<see cref="IAudioProcessingGateway"/>) and, while
/// <c>AiDetection:Enabled</c> is on, gets an <c>Upload</c> AI-detection scan request in the same save (AI detection
/// P2.1). A rejected or skipped file requests no scan.
/// Near-duplicates (re-encodes, trimmed copies) are not detected: that is decision F9.
///
/// Idempotent: a track that has no original is skipped, and one whose hash is already stored is not hashed again. If
/// that track is still <c>Uploaded</c> (the hash was saved but handing it to processing failed, so Hangfire retried),
/// it is handed to processing again; otherwise it is skipped. Exactly one Information line per run, ids and outcome
/// only.
/// </summary>
public class HashOriginalJob(
    IAppDbContext db,
    IAudioStorage audio,
    IAudioProcessingGateway processing,
    IOptions<UploadOptions> options,
    IAiScanRequester aiScans,
    IOptions<AiDetectionOptions> aiOptions,
    TimeProvider clock,
    ILogger<HashOriginalJob> logger)
{
    public async Task RunAsync(Guid trackId, CancellationToken ct = default)
    {
        string outcome = await ProcessAsync(trackId, ct);
        logger.LogInformation("HashOriginalJob {TrackId}: {Outcome}", trackId, outcome);
    }

    private async Task<string> ProcessAsync(Guid trackId, CancellationToken ct)
    {
        Track? track = await db.Tracks.FirstOrDefaultAsync(t => t.Id == trackId, ct);
        if (track?.OriginalObjectKey is null) return "skipped (no original)";
        if (track.OriginalSha256 is not null)
        {
            if (track.Status != TrackStatus.Uploaded) return "skipped (already hashed)";
            await processing.SubmitAsync(track.Id, ct);
            return "already hashed, handed to processing again";
        }

        string sha256;
        await using (Stream stream = await audio.OpenReadAsync(track.OriginalObjectKey, ct))
            sha256 = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));

        DateTime now = clock.GetUtcNow().UtcDateTime;
        track.RecordOriginalHash(sha256, now);

        string? ownTwin = await db.Tracks.AsNoTracking()
            .Where(t => t.Id != track.Id && t.ArtistId == track.ArtistId && t.OriginalSha256 == sha256)
            .Select(t => t.Title)
            .FirstOrDefaultAsync(ct);
        if (ownTwin is not null)
        {
            string key = track.OriginalObjectKey;
            track.RejectOriginal($"This file is identical to your track \"{ownTwin}\". Upload a different file.", now);
            await db.SaveChangesAsync(ct);
            await audio.DeleteAsync(key, ct);
            return "rejected (identical to the creator's own track)";
        }

        Guid otherTrackId = await db.Tracks.AsNoTracking()
            .Where(t => t.ArtistId != track.ArtistId && t.OriginalSha256 == sha256)
            .Select(t => t.Id)
            .FirstOrDefaultAsync(ct);
        string result = "hashed";
        if (otherTrackId != Guid.Empty)
        {
            DuplicateAcrossCreatorsAction action = options.Value.DuplicateAcrossCreatorsAction;
            if (action != DuplicateAcrossCreatorsAction.Allow)
                db.ModerationFlags.Add(new ModerationFlag(ModerationFlagType.DuplicateAudio, ModerationTargetType.Track, track.Id,
                    $"Identical audio (SHA-256) to track {otherTrackId}.", now));
            if (action == DuplicateAcrossCreatorsAction.BlockPublish)
                track.BlockPublish("This audio is identical to another creator's track, so publishing is on hold until an admin reviews it.", now);
            result = $"hashed, identical to another creator's track ({action})";
        }

        if (aiOptions.Value.Enabled)
        {
            await aiScans.RequestAsync(track.Id, AiScanTrigger.Upload, now, ct);
            result += ", AI scan requested";
        }

        await db.SaveChangesAsync(ct);
        await processing.SubmitAsync(track.Id, ct);
        return result;
    }
}

/// <summary>
/// Removes abandoned uploads (risk-areas P3.1): objects under <c>audio/incoming/</c> older than 24 hours, whose
/// completion step never ran. Incoming objects are never referenced by a row, so nothing else keeps them.
/// Idempotent; one Information line per run.
/// </summary>
public class IncomingAudioCleanupJob(IAudioStorage audio, TimeProvider clock, ILogger<IncomingAudioCleanupJob> logger)
{
    internal static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);

    public async Task RunAsync(CancellationToken ct = default)
    {
        IReadOnlyList<R2ObjectInfo> incoming = await audio.ListByPrefixAsync(AudioKeys.IncomingPrefix, ct);
        DateTime cutoff = clock.GetUtcNow().UtcDateTime - MaxAge;
        int deleted = 0, failed = 0;
        foreach (R2ObjectInfo obj in incoming.Where(o => o.LastModified < cutoff))
        {
            try
            {
                await audio.DeleteAsync(obj.Key, ct);
                deleted++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed++;
            }
        }
        logger.LogInformation("IncomingAudioCleanupJob checked {Checked} incoming upload(s): {Deleted} deleted, {Failed} failed",
            incoming.Count, deleted, failed);
    }
}
