using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Previews;
using SynthCrate.Application.Uploads;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Services.Previews;

namespace SynthCrate.Infrastructure.Jobs;

/// <summary>
/// The preview worker (PD140; spec desktop-spec-preview-rendition-2026-12-17 §4.2), run by Hangfire in the API process
/// (<c>Preview:Worker:Mode</c> <c>InProcess</c>). For one track:
/// <list type="number">
/// <item>No ffmpeg, or no configured audio storage: one Warning per process, and the track goes to
/// <see cref="AudioProcessingFallback"/> (the gateway it had before previews), so a missing worker never breaks upload
/// or publish.</item>
/// <item>An <c>Uploaded</c> track moves to <c>Processing</c>. The original is copied to a temp file through
/// <see cref="IAudioStorage.OpenReadAsync"/> (never a public URL); its duration is measured when none is known; the window is
/// <see cref="PreviewWindow.For"/>; ffmpeg renders to a temp file; the file goes to a new server-built key
/// (<see cref="AudioKeys.Preview"/>); <see cref="Track.AttachPreview"/>, then <c>Processed</c>.</item>
/// <item>Up to <c>Preview:Worker:MaxAttempts</c> (3) attempts, each ffmpeg run capped at 5 minutes. When every attempt
/// fails, a track being processed fails with a plain reason; a published track being given its preview again (after a
/// restore, PD147) keeps its status and stays without a preview.</item>
/// </list>
/// Temp files are deleted in every case; an uploaded object that could not be attached is deleted. Logs ids, outcomes and
/// counts only: never a key, a path or a URL. Hangfire retries are off: the attempts are counted here.
/// </summary>
[AutomaticRetry(Attempts = 0)]
public class PreviewRenderJob(
    IAppDbContext db,
    IAudioStorage audio,
    IPreviewRenderer renderer,
    IPreviewObjectWriter writer,
    AudioProcessingFallback fallback,
    IOptions<PreviewOptions> options,
    TimeProvider clock,
    ILogger<PreviewRenderJob> logger)
{
    public const string FailureReason =
        "We couldn't make a preview of this audio file. Upload it again, or try a different file.";

    public const string UnreadableReason =
        "We couldn't read this audio file's length, so no preview was made. Upload it again, or try a different file.";

    private static int _warnedUnavailable;

    public async Task RunAsync(Guid trackId, CancellationToken ct = default)
    {
        string outcome = await ProcessAsync(trackId, ct);
        logger.LogInformation("PreviewRenderJob {TrackId}: {Outcome}", trackId, outcome);
    }

    private async Task<string> ProcessAsync(Guid trackId, CancellationToken ct)
    {
        PreviewOptions o = options.Value;
        Track? track = await db.Tracks.FirstOrDefaultAsync(t => t.Id == trackId, ct);
        if (track?.OriginalObjectKey is null) return "skipped (no original)";

        bool processing = track.Status is TrackStatus.Uploaded or TrackStatus.Processing;
        bool again = track.Status is (TrackStatus.Processed or TrackStatus.Published) && !track.HasPreview;
        if (!processing && !again) return $"skipped ({track.Status}{(track.HasPreview ? ", has a preview" : "")})";

        if (o.EffectiveWorkerMode == PreviewWorkerMode.Off || !audio.IsConfigured || !await renderer.IsAvailableAsync(ct))
        {
            if (Interlocked.Exchange(ref _warnedUnavailable, 1) == 0)
                logger.LogWarning(
                    "Preview worker unavailable (ffmpeg not found, audio storage not configured, or the worker is off); " +
                    "tracks go to the fallback gateway with no preview (first: {TrackId})", trackId);
            if (track.Status == TrackStatus.Uploaded) await fallback.Gateway.SubmitAsync(track.Id, ct);
            return "worker unavailable, handed to the fallback gateway";
        }

        DateTime now = clock.GetUtcNow().UtcDateTime;
        if (track.Status == TrackStatus.Uploaded)
        {
            track.BeginProcessing(now);
            await db.SaveChangesAsync(ct);
        }

        string workDir = Path.Combine(Path.GetTempPath(), "synthcrate-preview", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        try
        {
            Attempt result = Attempt.Failed;
            int attempts = 0;
            while (attempts < o.Worker.MaxAttempts && result.Kind is AttemptKind.Failed)
            {
                attempts++;
                result = await TryOnceAsync(track, workDir, o, ct);
            }

            if (result.Kind is AttemptKind.Done) return result.Outcome!;
            return await GiveUpAsync(track, result.Kind is AttemptKind.Unreadable ? UnreadableReason : FailureReason,
                $"{attempts} attempt(s) failed, last: {result.Outcome}", ct);
        }
        finally
        {
            try { Directory.Delete(workDir, recursive: true); }
            catch (IOException) { /* best effort: the OS clears its temp folder */ }
            catch (UnauthorizedAccessException) { /* idem */ }
        }
    }

    private enum AttemptKind { Done, Failed, Unreadable }

    private sealed record Attempt(AttemptKind Kind, string? Outcome)
    {
        public static readonly Attempt Failed = new(AttemptKind.Failed, "not tried");
    }

    private async Task<Attempt> TryOnceAsync(Track track, string workDir, PreviewOptions o, CancellationToken ct)
    {
        string input = Path.Combine(workDir, "original" + Path.GetExtension(track.OriginalObjectKey));
        string output = Path.Combine(workDir, "preview.m4a");
        string? uploadedKey = null;
        try
        {
            if (!File.Exists(input))
            {
                await using Stream source = await audio.OpenReadAsync(track.OriginalObjectKey!, ct);
                await using FileStream target = File.Create(input);
                await source.CopyToAsync(target, ct);
            }

            int? measured = await renderer.MeasureDurationMsAsync(input, ct);
            int? durationMs = track.DurationMs ?? measured;
            if (durationMs is null or <= 0) return new Attempt(AttemptKind.Unreadable, "duration unreadable");

            PreviewWindow window = PreviewWindow.For(durationMs.Value, o.ClipSeconds, o.ShortTrackFullSeconds);
            if (File.Exists(output)) File.Delete(output);
            PreviewRenderResult rendered = await renderer.RenderAsync(input, output, window.StartMs, window.DurationMs, o.BitrateKbps, ct);
            if (rendered.Outcome != PreviewRenderOutcome.Rendered) return new Attempt(AttemptKind.Failed, rendered.Detail ?? rendered.Outcome.ToString());
            if (!File.Exists(output) || new FileInfo(output).Length == 0) return new Attempt(AttemptKind.Failed, "ffmpeg wrote no output");

            string key = AudioKeys.Preview(track.Id);
            long bytes = await writer.WriteAsync(key, output, ct);
            uploadedKey = key;
            if (bytes != new FileInfo(output).Length) return new Attempt(AttemptKind.Failed, "stored size differs from the rendered file");

            // The track may have been taken down, hidden or deleted while ffmpeg ran: read its status again before attaching.
            TrackStatus? current = await CurrentStatusAsync(track.Id, ct);
            if (current != track.Status)
            {
                await DeleteQuietlyAsync(key, ct);
                uploadedKey = null;
                return new Attempt(AttemptKind.Done, $"discarded (the track is now {current?.ToString() ?? "deleted"})");
            }

            DateTime now = clock.GetUtcNow().UtcDateTime;
            if (measured is int m) track.RecordMeasuredDuration(m, now);
            string? replaced = track.PreviewObjectKey;
            track.AttachPreview(key, bytes, window.StartMs, window.DurationMs, o.BitrateKbps, now);
            bool finished = track.Status == TrackStatus.Processing;
            if (finished) track.MarkProcessed(now);
            await db.SaveChangesAsync(ct);
            uploadedKey = null;
            if (replaced is not null && replaced != key) await DeleteQuietlyAsync(replaced, ct);
            return new Attempt(AttemptKind.Done,
                $"preview attached ({window.DurationMs} ms from {window.StartMs} ms){(finished ? ", track processed" : "")}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The type only: messages from storage or IO can quote a key or a path.
            return new Attempt(AttemptKind.Failed, ex.GetType().Name);
        }
        finally
        {
            if (uploadedKey is not null) await DeleteQuietlyAsync(uploadedKey, ct);
        }
    }

    private async Task<string> GiveUpAsync(Track track, string reason, string outcome, CancellationToken ct)
    {
        TrackStatus? current = await CurrentStatusAsync(track.Id, ct);
        if (current == track.Status && track.Status is (TrackStatus.Uploaded or TrackStatus.Processing))
        {
            track.MarkFailed(reason, clock.GetUtcNow().UtcDateTime);
            await db.SaveChangesAsync(ct);
            logger.LogWarning("PreviewRenderJob {TrackId}: no preview, the track failed ({Outcome})", track.Id, outcome);
            return $"failed: {outcome}";
        }
        logger.LogWarning("PreviewRenderJob {TrackId}: no preview made again, status kept ({Outcome})", track.Id, outcome);
        return $"no preview, status kept: {outcome}";
    }

    /// <summary>The track's status in the database now, or null when it was deleted (the soft-delete filter hides it).</summary>
    private async Task<TrackStatus?> CurrentStatusAsync(Guid trackId, CancellationToken ct) =>
        await db.Tracks.AsNoTracking().Where(t => t.Id == trackId).Select(t => (TrackStatus?)t.Status).FirstOrDefaultAsync(ct);

    private async Task DeleteQuietlyAsync(string key, CancellationToken ct)
    {
        try { await audio.DeleteAsync(key, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Left for PreviewOrphanCleanupJob, which removes unreferenced preview objects.
            logger.LogWarning("PreviewRenderJob could not delete an unused preview object ({Error})", ex.GetType().Name);
        }
    }
}

/// <summary>
/// Keeps previews in line with what the public may hear (PD147), enqueued by <c>CatalogChangeEffects</c> after every
/// takedown, hide, delete and restore (and their release-level versions):
/// <list type="bullet">
/// <item>A track that is deleted, Hidden or TakenDown, or whose release is deleted, Hidden or TakenDown: its preview object
/// is deleted through <see cref="IAudioStorage.DeleteAsync"/> (the private bucket, like the original in
/// <see cref="DeletedCatalogPurgeJob"/>) and the row forgets it. The public endpoint already answers 404 through the
/// visibility rule; URLs issued before live out their 5-minute TTL.</item>
/// <item>A Processed or Published track that has an original but no preview, while the worker is on: a new preview is
/// enqueued (a restore brings the preview back).</item>
/// </list>
/// Reads soft-deleted tracks (IgnoreQueryFilters, approved usage in architecture.md). Hangfire's default retries apply: a
/// failed delete keeps the row's key, so the next attempt finds it. Logs ids and counts only.
/// </summary>
public class PreviewSyncJob(
    IAppDbContext db,
    IAudioStorage audio,
    IJobScheduler jobs,
    IOptions<PreviewOptions> options,
    TimeProvider clock,
    ILogger<PreviewSyncJob> logger)
{
    public async Task RunAsync(Guid[] trackIds, CancellationToken ct = default)
    {
        // IgnoreQueryFilters: approved usage (architecture.md); a deleted track must lose its preview too.
        List<Track> tracks = await db.Tracks.IgnoreQueryFilters()
            .Include(t => t.Release)
            .Where(t => trackIds.Contains(t.Id))
            .ToListAsync(ct);

        int dropped = 0, rendered = 0;
        bool workerOn = options.Value.EffectiveWorkerMode == PreviewWorkerMode.InProcess;
        foreach (Track track in tracks)
        {
            if (MustNotBeHeard(track))
            {
                if (track.PreviewObjectKey is null) continue;
                await audio.DeleteAsync(track.PreviewObjectKey, ct);
                track.DropPreview(clock.GetUtcNow().UtcDateTime);
                await db.SaveChangesAsync(ct);
                dropped++;
            }
            else if (workerOn && !track.HasPreview && track.OriginalObjectKey is not null
                     && track.Status is (TrackStatus.Processed or TrackStatus.Published))
            {
                jobs.EnqueuePreviewRender(track.Id);
                rendered++;
            }
        }

        logger.LogInformation("PreviewSyncJob checked {Tracks} track(s): {Dropped} preview(s) removed, {Rendered} preview(s) to make again",
            tracks.Count, dropped, rendered);
    }

    /// <summary>Deleted, hidden or taken down, the track itself or its release.</summary>
    internal static bool MustNotBeHeard(Track track) =>
        track.DeletedAt is not null
        || track.Status is TrackStatus.Hidden or TrackStatus.TakenDown
        || track.Release is { } release && (release.DeletedAt is not null || release.Status is ReleaseStatus.Hidden or ReleaseStatus.TakenDown);
}

/// <summary>
/// Gives tracks that have none a preview (PD154), daily, <c>Preview:BackfillBatchSize</c> (25) at a time: tracks uploaded
/// before previews existed, and tracks whose render failed after they were processed. It only chooses ids, the newest
/// published first: <see cref="PreviewSyncJob"/> reads each track again and queues the render, so a takedown in between
/// still wins and there is one render path.
/// <list type="bullet">
/// <item>Does nothing unless the worker is on, audio storage is configured and ffmpeg answers: without them every render
/// would fail, and the tracks would be marked as tried for nothing.</item>
/// <item>Marks the batch before queueing it (<see cref="IPreviewBackfillMarks"/>), so a track that fails again waits
/// <c>Preview:BackfillRetryHours</c> (168) while the ones behind it get their turn.</item>
/// <item>The soft-delete filter stays on, for the track and for its release. A <c>Failed</c> track is not picked: its
/// creator was asked to upload again.</item>
/// </list>
/// One Information line with counts, or with the reason it did nothing; never an id, a key or a path.
/// </summary>
[AutomaticRetry(Attempts = 0)]
[DisableConcurrentExecution(timeoutInSeconds: 120)]
public class PreviewBackfillJob(
    IAppDbContext db,
    IAudioStorage audio,
    IPreviewRenderer renderer,
    IPreviewBackfillMarks marks,
    IJobScheduler jobs,
    IOptions<PreviewOptions> options,
    ILogger<PreviewBackfillJob> logger)
{
    public async Task RunAsync(CancellationToken ct = default)
    {
        PreviewOptions o = options.Value;
        if (await ReasonNotToRunAsync(o, ct) is { } reason)
        {
            logger.LogInformation("PreviewBackfillJob did nothing: {Reason}", reason);
            return;
        }

        // A page is as long as the batch. Marks bound how far it reads: a run adds at most one batch of them.
        List<Guid> batch = [];
        int looked = 0, recent = 0;
        for (int skip = 0; batch.Count < o.BackfillBatchSize; skip += o.BackfillBatchSize)
        {
            List<Guid> page = await WithoutAPreview().Skip(skip).Take(o.BackfillBatchSize).ToListAsync(ct);
            IReadOnlySet<Guid> tried = await marks.FindRecentAsync(page, ct);
            foreach (Guid id in page)
            {
                if (batch.Count == o.BackfillBatchSize) break;
                looked++;
                if (tried.Contains(id)) recent++;
                else batch.Add(id);
            }
            if (page.Count < o.BackfillBatchSize) break;
        }

        if (batch.Count > 0)
        {
            await marks.MarkAsync(batch, TimeSpan.FromHours(o.BackfillRetryHours), ct);
            jobs.EnqueuePreviewSync(batch.ToArray());
        }
        logger.LogInformation(
            "PreviewBackfillJob checked {Checked} track(s) without a preview: {Recent} skipped (tried recently), {Queued} queued",
            looked, recent, batch.Count);
    }

    private async Task<string?> ReasonNotToRunAsync(PreviewOptions o, CancellationToken ct)
    {
        if (o.BackfillBatchSize == 0) return "the sweep is off (batch size 0)";
        if (o.EffectiveWorkerMode != PreviewWorkerMode.InProcess) return "the preview worker is off";
        if (!audio.IsConfigured) return "audio storage is not configured";
        return await renderer.IsAvailableAsync(ct) ? null : "ffmpeg is not available";
    }

    /// <summary>Newest published first; MySQL sorts null last when descending, so never-published tracks come at the end.</summary>
    private IQueryable<Guid> WithoutAPreview() =>
        db.Tracks.AsNoTracking()
            .Where(t => (t.Status == TrackStatus.Processed || t.Status == TrackStatus.Published)
                        && t.OriginalObjectKey != null
                        && t.PreviewObjectKey == null
                        && t.Release.DeletedAt == null
                        && t.Release.Status != ReleaseStatus.Hidden
                        && t.Release.Status != ReleaseStatus.TakenDown)
            .OrderByDescending(t => t.PublishedAt).ThenBy(t => t.Id)
            .Select(t => t.Id);
}

/// <summary>
/// Removes preview objects no track points at (<c>audio/preview/</c> in the private audio bucket), daily: an upload whose
/// attach failed, a preview replaced by a new one, a delete that failed. Objects younger than 24 hours are left alone (a
/// render in flight uploads before it saves). The reference read includes soft-deleted tracks (IgnoreQueryFilters,
/// approved usage). Listing first and references second, as <see cref="OrphanedObjectSweepJob"/> does, so a row saved in
/// between can only protect more. One Information line; never a key.
/// </summary>
[AutomaticRetry(Attempts = 0)]
public class PreviewOrphanCleanupJob(IAppDbContext db, IAudioStorage audio, TimeProvider clock, ILogger<PreviewOrphanCleanupJob> logger)
{
    internal static readonly TimeSpan MinimumAge = TimeSpan.FromHours(24);

    public async Task RunAsync(CancellationToken ct = default)
    {
        if (!audio.IsConfigured) return;
        IReadOnlyList<R2ObjectInfo> listed = await audio.ListByPrefixAsync(AudioKeys.PreviewPrefix, ct);
        // IgnoreQueryFilters: approved usage (architecture.md); a soft-deleted track's preview is still referenced.
        HashSet<string> referenced = (await db.Tracks.IgnoreQueryFilters()
            .Where(t => t.PreviewObjectKey != null)
            .Select(t => t.PreviewObjectKey!)
            .ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);

        DateTime cutoff = clock.GetUtcNow().UtcDateTime - MinimumAge;
        int tooYoung = 0, kept = 0, deleted = 0, failed = 0;
        foreach (R2ObjectInfo obj in listed)
        {
            if (obj.LastModified >= cutoff) { tooYoung++; continue; }
            if (referenced.Contains(obj.Key)) { kept++; continue; }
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

        logger.LogInformation(
            "PreviewOrphanCleanupJob listed {Listed} preview object(s): {TooYoung} younger than 24 hours, {Kept} referenced, {Deleted} deleted, {Failed} failed",
            listed.Count, tooYoung, kept, deleted, failed);
    }
}
