using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Common.Images;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Catalog.Covers;

// Release cover art (PD33, D18), on the public image bucket through IR2Service, reusing D16's pipeline
// (Common/Images/PublicImageUpload, CV2): start (presign to an ids-only staging key) → browser PUT → complete (HEAD,
// sniff, EXIF refused, copy to the final key) → the key is stored in Release.CoverObjectKey (CV1). Ownership:
// CatalogOwnershipGuard (404 for anyone else, admin passes); a suspended owner is refused (403). While the release is
// taken down, its owner can neither change nor remove the cover (409, PD75 a, Phi 2026-12-05; it supersedes the
// 2026-12-01 rule that allowed it): CatalogModerationLock runs before any storage call, so nothing is staged.

/// <summary>Audit names for cover changes (CV8). Metadata: <c>hadCover</c> only.</summary>
public static class ReleaseCoverAudit
{
    public const string SetAction = "release.cover.set";
    public const string RemovedAction = "release.cover.removed";
    public const string TargetType = "Release";
}

// ── Start ────────────────────────────────────────────────────────────────────

public record StartReleaseCoverUploadCommand(Guid ReleaseId, string ContentType) : IRequest<StartReleaseCoverUploadResponse>;

public class StartReleaseCoverUploadHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IR2Service r2,
    IOptions<ReleaseCoverOptions> options,
    TimeProvider clock) : IRequestHandler<StartReleaseCoverUploadCommand, StartReleaseCoverUploadResponse>
{
    private static readonly TimeSpan UrlLifetime = TimeSpan.FromMinutes(15); // matches R2Service's presign expiry

    public async Task<StartReleaseCoverUploadResponse> Handle(StartReleaseCoverUploadCommand command, CancellationToken ct)
    {
        Release release = await CatalogOwnershipGuard.LoadOwnedReleaseAsync(db, command.ReleaseId, currentUser, ct);
        CatalogOwnershipGuard.EnsureNotSuspended(release.Artist, currentUser);
        CatalogModerationLock.EnsureNotTakenDown(release, track: null, currentUser); // PD75

        // The validator refuses any other type first; this keeps the handler safe on its own.
        SniffedImage type = ImageSniffer.ForContentType(command.ContentType)
            ?? throw new BusinessRuleViolationException(ImageUploadMessages.UnsupportedType);
        string uploadId = ReleaseCoverKeys.NewUploadId(type.Extension);
        string incomingKey = ReleaseCoverKeys.Incoming(release.Id, uploadId);
        (string uploadUrl, _) = await r2.GeneratePresignedUploadUrlAsync(incomingKey, type.ContentType, ct);

        return new StartReleaseCoverUploadResponse(
            uploadUrl, uploadId, type.ContentType, clock.GetUtcNow().UtcDateTime + UrlLifetime, options.Value.MaxBytes);
    }
}

public class StartReleaseCoverUploadValidator : AbstractValidator<StartReleaseCoverUploadCommand>
{
    public StartReleaseCoverUploadValidator()
    {
        RuleFor(x => x.ReleaseId).NotEmpty();
        RuleFor(x => x.ContentType)
            .Must(t => ImageSniffer.ForContentType(t) is not null)
            .WithMessage(ImageUploadMessages.UnsupportedType);
    }
}

// ── Complete ─────────────────────────────────────────────────────────────────

public record CompleteReleaseCoverUploadCommand(Guid ReleaseId, string UploadId) : IRequest<CreatorReleaseResponse>, IAuditableCommand
{
    public string AuditAction => ReleaseCoverAudit.SetAction;
    public string AuditTargetType => ReleaseCoverAudit.TargetType;
    public Guid AuditTargetId => ReleaseId;

    /// <summary>Set by the handler: true when this upload replaced an earlier cover.</summary>
    public bool HadCover { get; set; }
}

public class CompleteReleaseCoverUploadHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IR2Service r2,
    CatalogChangeEffects effects,
    IOptions<ReleaseCoverOptions> options,
    TimeProvider clock,
    ILogger<CompleteReleaseCoverUploadHandler> logger) : IRequestHandler<CompleteReleaseCoverUploadCommand, CreatorReleaseResponse>
{
    public async Task<CreatorReleaseResponse> Handle(CompleteReleaseCoverUploadCommand command, CancellationToken ct)
    {
        Release release = await CatalogOwnershipGuard.LoadOwnedReleaseAsync(db, command.ReleaseId, currentUser, ct);
        CatalogOwnershipGuard.EnsureNotSuspended(release.Artist, currentUser);
        CatalogModerationLock.EnsureNotTakenDown(release, track: null, currentUser); // PD75

        VerifiedImage image = await PublicImageUpload.VerifyAndPromoteAsync(
            r2,
            ReleaseCoverKeys.Incoming(release.Id, command.UploadId),
            PublicImageUpload.ExtensionOf(command.UploadId),
            options.Value.MaxBytes,
            extension => ReleaseCoverKeys.Final(release.Id, extension),
            reason => logger.LogWarning("Release cover refused: release {ReleaseId}, {Reason}", release.Id, reason),
            ct);

        string? replacedKey = release.CoverObjectKey;
        command.HadCover = replacedKey is not null;
        release.SetCover(image.FinalKey, clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);

        await PublicImageUpload.DeleteIfUnderPrefixAsync(r2, ReleaseCoverKeys.OwnedPrefix(release.Id), replacedKey, ct);
        await effects.InvalidateReleaseCoverAsync(release.Id, ct);
        logger.LogInformation("Release cover set: release {ReleaseId}, {SizeBytes} bytes, {Format}",
            release.Id, image.SizeBytes, image.Type.Format);
        return CreatorCatalogMapping.Map(release, r2);
    }
}

/// <summary>
/// The upload id is exactly what the start returned: 32 lowercase hex characters and a known extension. That is the
/// only part of a storage key a client ever sends, so nothing else (no slash, no dots, no user text) can reach a key.
/// </summary>
public class CompleteReleaseCoverUploadValidator : AbstractValidator<CompleteReleaseCoverUploadCommand>
{
    public const string UploadIdPattern = @"^[0-9a-f]{32}\.(jpg|png|webp)$";

    public CompleteReleaseCoverUploadValidator()
    {
        RuleFor(x => x.ReleaseId).NotEmpty();
        RuleFor(x => x.UploadId).NotEmpty().Matches(UploadIdPattern).WithMessage(ImageUploadMessages.InvalidUploadId);
    }
}

// ── Remove ───────────────────────────────────────────────────────────────────

public record RemoveReleaseCoverCommand(Guid ReleaseId) : IRequest<CreatorReleaseResponse>, IAuditableCommand
{
    public string AuditAction => ReleaseCoverAudit.RemovedAction;
    public string AuditTargetType => ReleaseCoverAudit.TargetType;
    public Guid AuditTargetId => ReleaseId;

    /// <summary>Set by the handler: false when there was no cover to remove (a no-op, recorded as such).</summary>
    public bool HadCover { get; set; }
}

public class RemoveReleaseCoverHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IR2Service r2,
    CatalogChangeEffects effects,
    TimeProvider clock) : IRequestHandler<RemoveReleaseCoverCommand, CreatorReleaseResponse>
{
    public async Task<CreatorReleaseResponse> Handle(RemoveReleaseCoverCommand command, CancellationToken ct)
    {
        Release release = await CatalogOwnershipGuard.LoadOwnedReleaseAsync(db, command.ReleaseId, currentUser, ct);
        CatalogOwnershipGuard.EnsureNotSuspended(release.Artist, currentUser);
        CatalogModerationLock.EnsureNotTakenDown(release, track: null, currentUser); // PD75

        string? currentKey = release.CoverObjectKey;
        command.HadCover = currentKey is not null;
        if (currentKey is null) return CreatorCatalogMapping.Map(release, r2);

        release.SetCover(null, clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        await PublicImageUpload.DeleteIfUnderPrefixAsync(r2, ReleaseCoverKeys.OwnedPrefix(release.Id), currentKey, ct);
        await effects.InvalidateReleaseCoverAsync(release.Id, ct);
        return CreatorCatalogMapping.Map(release, r2);
    }
}

public class RemoveReleaseCoverValidator : AbstractValidator<RemoveReleaseCoverCommand>
{
    public RemoveReleaseCoverValidator() => RuleFor(x => x.ReleaseId).NotEmpty();
}
