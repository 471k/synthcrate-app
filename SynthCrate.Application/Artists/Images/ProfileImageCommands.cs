using System.Globalization;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Artists.Images;

// The profile photo and header image (PD29, D16), on the public image bucket through IR2Service. Same shape as the
// audio upload (D11c, Application/Uploads): start (presign to an ids-only staging key) → browser PUT → complete (size
// from a HEAD, type from the first bytes, EXIF refused, copy to the final key, delete the staging object). Ownership:
// OwnershipGuard (404 for anyone else, admin passes); a suspended creator is refused (403, CP7).

/// <summary>Audit names for profile image changes (CP8).</summary>
public static class ProfileImageAudit
{
    public const string SetAction = "creator.profile_image.set";
    public const string RemovedAction = "creator.profile_image.removed";
    public const string TargetType = "CreatorProfile";
}

// ── Start ────────────────────────────────────────────────────────────────────

public record StartProfileImageUploadCommand(Guid ArtistId, ProfileImageKind Kind, string ContentType)
    : IRequest<StartProfileImageUploadResponse>;

public class StartProfileImageUploadHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IR2Service r2,
    IOptions<ProfileImageOptions> options,
    TimeProvider clock) : IRequestHandler<StartProfileImageUploadCommand, StartProfileImageUploadResponse>
{
    private static readonly TimeSpan UrlLifetime = TimeSpan.FromMinutes(15); // matches R2Service's presign expiry

    public async Task<StartProfileImageUploadResponse> Handle(StartProfileImageUploadCommand command, CancellationToken ct)
    {
        Artist artist = await OwnershipGuard.LoadOwnedArtistAsync(db.Artists, command.ArtistId, currentUser, ct);
        CatalogOwnershipGuard.EnsureNotSuspended(artist, currentUser);

        // The validator refuses any other type first; this keeps the handler safe on its own.
        SniffedImage type = ImageSniffer.ForContentType(command.ContentType)
            ?? throw new BusinessRuleViolationException(ProfileImageMessages.UnsupportedType);
        string uploadId = ProfileImageKeys.NewUploadId(type.Extension);
        string incomingKey = ProfileImageKeys.Incoming(artist.Id, uploadId);
        (string uploadUrl, _) = await r2.GeneratePresignedUploadUrlAsync(incomingKey, type.ContentType, ct);

        return new StartProfileImageUploadResponse(
            uploadUrl, uploadId, type.ContentType, clock.GetUtcNow().UtcDateTime + UrlLifetime, options.Value.MaxBytes);
    }
}

// ── Complete ─────────────────────────────────────────────────────────────────

public record CompleteProfileImageUploadCommand(Guid ArtistId, ProfileImageKind Kind, string UploadId)
    : IRequest<ArtistResponse>, IAuditableCommand
{
    public string AuditAction => ProfileImageAudit.SetAction;
    public string AuditTargetType => ProfileImageAudit.TargetType;
    public Guid AuditTargetId => ArtistId;
}

public class CompleteProfileImageUploadHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IR2Service r2,
    IOptions<ProfileImageOptions> options,
    TimeProvider clock,
    ILogger<CompleteProfileImageUploadHandler> logger) : IRequestHandler<CompleteProfileImageUploadCommand, ArtistResponse>
{
    public async Task<ArtistResponse> Handle(CompleteProfileImageUploadCommand command, CancellationToken ct)
    {
        Artist artist = await OwnershipGuard.LoadOwnedArtistAsync(db.Artists, command.ArtistId, currentUser, ct);
        CatalogOwnershipGuard.EnsureNotSuspended(artist, currentUser);

        string incomingKey = ProfileImageKeys.Incoming(artist.Id, command.UploadId);
        R2ObjectStat? stat = await r2.HeadAsync(incomingKey, ct);
        if (stat is null)
        {
            LogRefusal(artist.Id, command.Kind, "not_received");
            throw new BusinessRuleViolationException(ProfileImageMessages.NotReceived);
        }

        long maxBytes = options.Value.MaxBytes;
        if (stat.SizeBytes == 0)
            await RefuseAsync(incomingKey, artist.Id, command.Kind, "empty", ProfileImageMessages.UnsupportedType, ct);
        if (stat.SizeBytes > maxBytes)
            await RefuseAsync(incomingKey, artist.Id, command.Kind, "too_big", ProfileImageMessages.TooBig(stat.SizeBytes, maxBytes), ct);

        byte[] head = await r2.ReadPrefixAsync(incomingKey, ImageSniffer.PrefixLength, ct);
        SniffedImage? type = ImageSniffer.Sniff(head);
        string declaredExtension = command.UploadId[(command.UploadId.LastIndexOf('.') + 1)..];
        if (type is null)
            await RefuseAsync(incomingKey, artist.Id, command.Kind, "unsupported_type", ProfileImageMessages.UnsupportedType, ct);
        if (type!.Extension != declaredExtension) // RefuseAsync always throws, so type is set here
            await RefuseAsync(incomingKey, artist.Id, command.Kind, "type_mismatch", ProfileImageMessages.UnsupportedType, ct);
        if (ImageSniffer.ContainsLocationOrCameraMetadata(head))
            await RefuseAsync(incomingKey, artist.Id, command.Kind, "exif", ProfileImageMessages.HasMetadata, ct);

        string finalKey = ProfileImageKeys.Final(artist.Id, command.Kind, type.Extension);
        await r2.CopyAsync(incomingKey, finalKey, ct);
        await r2.DeleteAsync(incomingKey, ct);

        string? replacedUrl = ProfileImageColumn.Get(artist, command.Kind);
        ProfileImageColumn.Set(artist, command.Kind, r2.GetPublicUrl(finalKey));
        artist.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);

        await ProfileImageColumn.DeleteIfOwnedAsync(r2, artist.Id, replacedUrl, ct);
        logger.LogInformation("Profile image set: artist {ArtistId}, {Kind}, {SizeBytes} bytes, {Format}",
            artist.Id, command.Kind, stat.SizeBytes, type.Format);
        return ArtistMapping.Map(artist);
    }

    /// <summary>Deletes the staging object, logs the reason (no key, no URL) and throws the creator's message.</summary>
    private async Task RefuseAsync(string incomingKey, Guid artistId, ProfileImageKind kind, string reason, string message, CancellationToken ct)
    {
        await r2.DeleteAsync(incomingKey, ct);
        LogRefusal(artistId, kind, reason);
        throw new BusinessRuleViolationException(message);
    }

    private void LogRefusal(Guid artistId, ProfileImageKind kind, string reason) =>
        logger.LogWarning("Profile image refused: artist {ArtistId}, {Kind}, {Reason}", artistId, kind, reason);
}

// ── Remove ───────────────────────────────────────────────────────────────────

public record RemoveProfileImageCommand(Guid ArtistId, ProfileImageKind Kind) : IRequest<ArtistResponse>, IAuditableCommand
{
    public string AuditAction => ProfileImageAudit.RemovedAction;
    public string AuditTargetType => ProfileImageAudit.TargetType;
    public Guid AuditTargetId => ArtistId;

    /// <summary>Set by the handler: false when there was no image to remove (a no-op, recorded as such).</summary>
    public bool HadImage { get; set; }
}

public class RemoveProfileImageHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IR2Service r2,
    TimeProvider clock) : IRequestHandler<RemoveProfileImageCommand, ArtistResponse>
{
    public async Task<ArtistResponse> Handle(RemoveProfileImageCommand command, CancellationToken ct)
    {
        Artist artist = await OwnershipGuard.LoadOwnedArtistAsync(db.Artists, command.ArtistId, currentUser, ct);
        CatalogOwnershipGuard.EnsureNotSuspended(artist, currentUser);

        string? currentUrl = ProfileImageColumn.Get(artist, command.Kind);
        command.HadImage = currentUrl is not null;
        if (currentUrl is null) return ArtistMapping.Map(artist);

        ProfileImageColumn.Set(artist, command.Kind, null);
        artist.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        await ProfileImageColumn.DeleteIfOwnedAsync(r2, artist.Id, currentUrl, ct);
        return ArtistMapping.Map(artist);
    }
}

// ── Shared ───────────────────────────────────────────────────────────────────

/// <summary>The column each kind lives in (CP1: the photo is ProfileImageUrl), and the CP5 delete rule.</summary>
public static class ProfileImageColumn
{
    public static string? Get(Artist artist, ProfileImageKind kind) =>
        kind == ProfileImageKind.Photo ? artist.ProfileImageUrl : artist.HeaderImageUrl;

    public static void Set(Artist artist, ProfileImageKind kind, string? url)
    {
        if (kind == ProfileImageKind.Photo) artist.ProfileImageUrl = url;
        else artist.HeaderImageUrl = url;
    }

    /// <summary>
    /// CP5: deletes the replaced or removed object at once, but only when its key is under this creator's own image
    /// prefix. Any other value (an external URL, another creator's key, an older layout) is left to the orphan sweep.
    /// </summary>
    public static async Task DeleteIfOwnedAsync(IR2Service r2, Guid artistId, string? url, CancellationToken ct)
    {
        if (url is null) return;
        string? key = r2.TryGetObjectKey(url);
        if (ProfileImageKeys.IsOwnedBy(artistId, key)) await r2.DeleteAsync(key!, ct);
    }
}

/// <summary>What the creator is told when an image is refused (D16 P3).</summary>
public static class ProfileImageMessages
{
    public const string NotReceived = "We didn't receive the image. Try again.";
    public const string UnsupportedType = "Only JPEG, PNG or WebP images can be used.";
    public const string HasMetadata =
        "This image contains camera or location data. Upload it through SynthCrate's photo button, which removes that data.";

    public static string TooBig(long sizeBytes, long maxBytes) =>
        $"That image is {FormatMb(sizeBytes)}; the most allowed is {FormatMb(maxBytes)}.";

    private static string FormatMb(long bytes) =>
        $"{(bytes / (1024d * 1024d)).ToString("0.#", CultureInfo.InvariantCulture)} MB";
}
