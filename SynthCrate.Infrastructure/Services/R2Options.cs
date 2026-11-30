namespace SynthCrate.Infrastructure.Services;

public class R2Options
{
    public const string Section = "CloudflareR2";

    public string AccountId { get; init; } = string.Empty;
    public string AccessKeyId { get; init; } = string.Empty;
    public string SecretAccessKey { get; init; } = string.Empty;
    public string BucketName { get; init; } = string.Empty;
    public string PublicUrl { get; init; } = string.Empty;

    /// <summary>
    /// Addresses this bucket was served from before PublicUrl. The database stores full file
    /// URLs, so files uploaded before a move to a new address keep the old one; R2Service still
    /// recognises them (validation, signed read links, the guest-upload cleanup). New uploads
    /// always get PublicUrl. Blank entries are ignored, so an unset secret changes nothing.
    /// (The template this was extracted from moved its media host once; SynthCrate's is unset until E3.)
    /// </summary>
    public string[] LegacyPublicUrls { get; init; } = [];

    /// <summary>
    /// Destination bucket for R2ExportJob's daily backup copy (same Cloudflare account as
    /// BucketName, different bucket). Left unset until a dedicated backup bucket exists —
    /// R2ExportService degrades to a no-op when empty, same pattern as GeoIp:* being unset.
    /// See docs/infra/backup-dr-runbook.md.
    /// </summary>
    public string BackupBucketName { get; init; } = string.Empty;

    /// <summary>
    /// A SEPARATE R2 API token scoped only to BackupBucketName — deliberately not the same
    /// AccessKeyId/SecretAccessKey as the primary bucket above. R2's server-side CopyObject
    /// needs one credential with access to both source and destination bucket in the same
    /// request; rather than widen the app's live primary-bucket token (or grant it access to
    /// the backup bucket, expanding its blast radius), R2ExportService instead downloads via
    /// the primary credentials and uploads via these, so a misconfigured/compromised backup
    /// token can never touch the app's actual production storage path. See
    /// docs/infra/backup-dr-runbook.md.
    /// </summary>
    public string BackupAccessKeyId { get; init; } = string.Empty;
    public string BackupSecretAccessKey { get; init; } = string.Empty;

    /// <summary>
    /// The PRIVATE bucket for audio objects: incoming uploads and originals (PD4, 2026-11-30). Same Cloudflare
    /// account as BucketName, but with no custom domain and r2.dev disabled, so it has no public address at all;
    /// the app reaches it only through IAudioStorage (presigned URLs on the S3 endpoint, or server-side reads).
    /// Outside Development and Testing the app refuses to start when R2 is configured and this is empty (PD20); in
    /// Development and Testing an empty value falls back to BucketName with one Warning (PB1). See
    /// docs/infra/private-audio-bucket.md.
    /// </summary>
    public string AudioBucketName { get; init; } = string.Empty;

    /// <summary>
    /// An R2 API token scoped only to AudioBucketName (PB2), same reasoning as the backup token: the public bucket's
    /// token then can't read originals, and this one can't touch images. When both are empty the primary
    /// AccessKeyId/SecretAccessKey are used, so that token must then have access to both buckets.
    /// </summary>
    public string AudioAccessKeyId { get; init; } = string.Empty;
    public string AudioSecretAccessKey { get; init; } = string.Empty;
}
