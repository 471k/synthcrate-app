using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Extensions;

namespace SynthCrate.Infrastructure.Services;

/// <summary>
/// Deliberately uses two separate IAmazonS3 clients on two separate credentials — sourceS3
/// (the app's primary token, read-only here) and backupS3 (a dedicated token scoped only to
/// the backup bucket, injected via the "r2-backup" DI key) — rather than R2's server-side
/// CopyObject, which would need one credential with access to both buckets. See R2Options.
/// <para>
/// Two passes (PB3, private audio bucket 2026-11-30): the primary bucket to the backup bucket's root, then, when
/// CloudflareR2:AudioBucketName names a separate bucket, the private audio bucket (read through the "r2-audio" client)
/// to <c>audio-bucket/&lt;key&gt;</c> in the same backup bucket. Without the second pass, moving originals out of the
/// primary bucket would have silently stopped backing them up. One combined result; the job keeps its one log line.
/// </para>
/// </summary>
public class R2ExportService(
    IAmazonS3 sourceS3,
    [FromKeyedServices("r2-backup")] IAmazonS3 backupS3,
    IOptions<R2Options> options,
    ILogger<R2ExportService> logger,
    [FromKeyedServices(AudioStorageRegistration.AudioS3ClientKey)] IAmazonS3? audioS3 = null) : IR2ExportService
{
    /// <summary>Where the audio bucket's objects land inside the backup bucket.</summary>
    public const string AudioBackupPrefix = "audio-bucket/";

    private readonly R2Options _opts = options.Value;

    private sealed record PassResult(int Copied, int Skipped, int Failed)
    {
        /// <summary>Everything failed: a systemic problem (bucket missing, token lost access), not per-object flakiness.</summary>
        public bool AllFailed => Failed > 0 && Copied == 0 && Skipped == 0;
    }

    public async Task<R2ExportResult> RunAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_opts.BackupBucketName))
        {
            logger.LogWarning(
                "CloudflareR2:BackupBucketName not configured — skipping R2 export run. See docs/infra/backup-dr-runbook.md.");
            return new R2ExportResult(0, 0, 0);
        }

        PassResult primary = await CopyBucketAsync(sourceS3, _opts.BucketName, destinationPrefix: string.Empty, ct);
        PassResult audio = HasSeparateAudioBucket()
            ? await CopyBucketAsync(audioS3!, _opts.AudioBucketName.Trim(), AudioBackupPrefix, ct)
            : new PassResult(0, 0, 0);

        // Per-object failures are swallowed so one bad object never aborts the run — but
        // that means a systemic problem (backup bucket deleted, API token lost access) would
        // otherwise degrade to "every object fails, every night, forever" with nothing but
        // WARNING-level logs nobody watches. Throwing here when literally everything in a pass failed (as
        // opposed to occasional flakiness) surfaces it as a real Hangfire Failed job, which
        // HangfireJobOutcomeLogFilter logs and the alerting-runbook's Hangfire rule can page on. Checked per pass, after
        // both ran, so a broken audio token can't hide behind a healthy primary pass (or stop it).
        foreach ((string name, PassResult pass) in new[] { ("primary", primary), ("audio", audio) })
        {
            if (pass.AllFailed)
                throw new InvalidOperationException(
                    $"R2ExportService: all {pass.Failed} object(s) in the {name} bucket failed to copy — likely a systemic issue (backup bucket missing, credentials lost access), not per-object flakiness. See warning logs above for the underlying exceptions.");
        }

        return new R2ExportResult(primary.Copied + audio.Copied, primary.Skipped + audio.Skipped, primary.Failed + audio.Failed);
    }

    private bool HasSeparateAudioBucket() =>
        audioS3 is not null
        && !string.IsNullOrWhiteSpace(_opts.AudioBucketName)
        && !string.Equals(_opts.AudioBucketName.Trim(), _opts.BucketName.Trim(), StringComparison.OrdinalIgnoreCase);

    private async Task<PassResult> CopyBucketAsync(IAmazonS3 source, string sourceBucket, string destinationPrefix, CancellationToken ct)
    {
        int copied = 0, skipped = 0, failed = 0;
        string? continuationToken = null;

        do
        {
            ListObjectsV2Response page = await source.ListObjectsV2Async(new ListObjectsV2Request
            {
                BucketName = sourceBucket,
                ContinuationToken = continuationToken,
            }, ct);

            foreach (S3Object obj in page.S3Objects ?? [])
            {
                string destinationKey = destinationPrefix + obj.Key;
                try
                {
                    if (await NeedsCopyAsync(obj, destinationKey, ct))
                    {
                        await DownloadThenUploadAsync(source, sourceBucket, obj, destinationKey, ct);
                        copied++;
                    }
                    else
                    {
                        skipped++;
                    }
                }
                catch (Exception ex)
                {
                    // One object's copy failure must not abort the run — same reasoning as
                    // GuestPendingUploadCleanupJob's per-object try/catch. Retried next run
                    // since NeedsCopyAsync will still see it as missing/stale.
                    failed++;
                    logger.LogWarning(ex, "R2ExportService failed to copy object {@ObjectKey}; will retry next run", destinationKey);
                }
            }

            continuationToken = page.IsTruncated == true ? page.NextContinuationToken : null;
        } while (continuationToken is not null);

        return new PassResult(copied, skipped, failed);
    }

    private async Task<bool> NeedsCopyAsync(S3Object sourceObject, string destinationKey, CancellationToken ct)
    {
        try
        {
            GetObjectMetadataResponse dest = await backupS3.GetObjectMetadataAsync(new GetObjectMetadataRequest
            {
                BucketName = _opts.BackupBucketName,
                Key = destinationKey,
            }, ct);

            // ETag differing means the source object was overwritten since the last backup —
            // re-copy so the backup reflects the latest content, not just the latest key list.
            return dest.ETag != sourceObject.ETag;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return true;
        }
    }

    private async Task DownloadThenUploadAsync(IAmazonS3 source, string sourceBucket, S3Object sourceObject, string destinationKey, CancellationToken ct)
    {
        using GetObjectResponse getResponse = await source.GetObjectAsync(new GetObjectRequest
        {
            BucketName = sourceBucket,
            Key = sourceObject.Key,
        }, ct);

        using MemoryStream buffer = new();
        await getResponse.ResponseStream.CopyToAsync(buffer, ct);
        buffer.Position = 0;

        await backupS3.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _opts.BackupBucketName,
            Key = destinationKey,
            InputStream = buffer,
            ContentType = getResponse.Headers.ContentType,
            // R2 rejects aws-chunked streaming signatures ("STREAMING-AWS4-HMAC-SHA256-PAYLOAD not implemented");
            // UNSIGNED-PAYLOAD is allowed because the endpoint is HTTPS.
            DisablePayloadSigning = true,
        }, ct);
    }
}
