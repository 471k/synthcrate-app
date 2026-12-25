using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Uploads;

namespace SynthCrate.Application.Uploads;

// ── Start an upload ──────────────────────────────────────────────────────────

/// <summary>
/// Step 1 of the upload flow (risk-areas P3.1, design choice D11c "staging → sniff → copy"): the owner asks to
/// upload a track's original; the server checks ownership, suspension and the quotas, builds the incoming key from
/// ids only, records the start and returns a presigned PUT. The request names nothing but the track.
/// </summary>
public record StartOriginalUploadCommand(Guid TrackId) : IRequest<StartOriginalUploadResponse>, IRequiresConfirmedEmail;

public class StartOriginalUploadHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IAudioStorage audio,
    IPlanLimitService limits,
    IOptions<UploadOptions> options,
    TimeProvider clock) : IRequestHandler<StartOriginalUploadCommand, StartOriginalUploadResponse>
{
    public const string SignedContentType = "application/octet-stream";
    public static readonly IReadOnlyList<string> AcceptedFormats = ["WAV", "FLAC", "AIFF", "MP3"];
    private static readonly TimeSpan UrlLifetime = TimeSpan.FromMinutes(15); // matches the audio storage's presign expiry

    public async Task<StartOriginalUploadResponse> Handle(StartOriginalUploadCommand command, CancellationToken ct)
    {
        Track track = await CatalogOwnershipGuard.LoadOwnedTrackAsync(db, command.TrackId, currentUser, ct);
        CatalogOwnershipGuard.EnsureNotSuspended(track.Artist, currentUser);
        CatalogModerationLock.EnsureNotTakenDown(track, currentUser); // PD75, before today's status rule
        if (track.Status is not (TrackStatus.Uploaded or TrackStatus.Failed))
            throw new BusinessRuleViolationException("This track's audio is already processed, so it can't be replaced.");

        await limits.EnsureCreatorWithinLimitAsync(track.ArtistId, CreatorQuota.UploadsPerDay, 1, ct);
        bool alreadyPending = track.OriginalObjectKey is not null && track.Status == TrackStatus.Uploaded;
        await limits.EnsureCreatorWithinLimitAsync(track.ArtistId, CreatorQuota.PendingUploads, alreadyPending ? 0 : 1, ct);
        // A first upload needs some room left; a replacement is checked on completion for the storage it adds.
        if (track.OriginalBytes is null or 0)
            await limits.EnsureCreatorWithinLimitAsync(track.ArtistId, CreatorQuota.StorageBytesTotal, 1, ct);

        string incomingKey = AudioKeys.Incoming(track.Id);
        DateTime now = clock.GetUtcNow().UtcDateTime;
        string uploadUrl = await audio.GeneratePresignedUploadUrlAsync(incomingKey, SignedContentType, ct);
        db.UploadStarts.Add(new UploadStart(track.ArtistId, track.Id, incomingKey, now));
        await db.SaveChangesAsync(ct);

        return new StartOriginalUploadResponse(uploadUrl, SignedContentType, now + UrlLifetime, options.Value.MaxBytes, AcceptedFormats);
    }
}

public class StartOriginalUploadValidator : AbstractValidator<StartOriginalUploadCommand>
{
    public StartOriginalUploadValidator() => RuleFor(x => x.TrackId).NotEmpty();
}

// ── Complete an upload ───────────────────────────────────────────────────────

/// <summary>
/// Step 2 (risk-areas P3.1): checks the object the server issued. Size from a HEAD (R2 is not trusted to have
/// enforced anything), type from the first bytes. A file that fails either check, or would pass the storage quota,
/// is deleted and refused. An accepted file is copied to its permanent key, the incoming object deleted, the track
/// updated and <c>HashOriginalJob</c> enqueued (identical-file rules, then processing).
/// </summary>
public record CompleteOriginalUploadCommand(Guid TrackId) : IRequest<CreatorTrackResponse>, IRequiresConfirmedEmail;

public class CompleteOriginalUploadHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IAudioStorage audio,
    IPlanLimitService limits,
    IAudioInspector inspector,
    IJobScheduler jobs,
    IOptions<UploadOptions> options,
    TimeProvider clock) : IRequestHandler<CompleteOriginalUploadCommand, CreatorTrackResponse>
{
    public const string NoUploadMessage = "There is no upload in progress for this track. Start the upload again.";
    public const string NotReceivedMessage = "The file didn't arrive. Upload it again.";
    public const string UnsupportedMessage = "That file isn't a WAV, FLAC, AIFF or MP3 audio file, so it was not accepted.";

    public async Task<CreatorTrackResponse> Handle(CompleteOriginalUploadCommand command, CancellationToken ct)
    {
        Track track = await CatalogOwnershipGuard.LoadOwnedTrackAsync(db, command.TrackId, currentUser, ct);
        CatalogOwnershipGuard.EnsureNotSuspended(track.Artist, currentUser);
        CatalogModerationLock.EnsureNotTakenDown(track, currentUser); // PD75, before today's status rule

        UploadStart start = await db.UploadStarts
            .Where(u => u.TrackId == track.Id && u.CompletedAt == null)
            .OrderByDescending(u => u.StartedAt)
            .FirstOrDefaultAsync(ct)
            ?? throw new BusinessRuleViolationException(NoUploadMessage);

        R2ObjectStat stat = await audio.HeadAsync(start.IncomingKey, ct)
            ?? throw new BusinessRuleViolationException(NotReceivedMessage);

        long maxBytes = options.Value.MaxBytes;
        if (stat.SizeBytes > maxBytes)
            await RefuseAsync(start, new BusinessRuleViolationException(
                $"That file is {FormatMb(stat.SizeBytes)}; the most allowed is {FormatMb(maxBytes)}. It was not accepted."), ct);
        if (stat.SizeBytes == 0)
            await RefuseAsync(start, new BusinessRuleViolationException(UnsupportedMessage), ct);

        // A replacement frees the current original once it is accepted, and usage already counts that original, so
        // only the growth is checked; a file no larger than the one it replaces never fails the storage quota.
        long growth = stat.SizeBytes - (track.OriginalBytes ?? 0);
        if (growth > 0)
        {
            try
            {
                await limits.EnsureCreatorWithinLimitAsync(track.ArtistId, CreatorQuota.StorageBytesTotal, growth, ct);
            }
            catch (QuotaExceededException ex)
            {
                await RefuseAsync(start, ex, ct);
            }
        }

        byte[] head = await audio.ReadPrefixAsync(start.IncomingKey, AudioSniffer.PrefixLength, ct);
        SniffedAudio? type = AudioSniffer.Sniff(head);
        if (type is null)
            await RefuseAsync(start, new BusinessRuleViolationException(UnsupportedMessage), ct);

        string originalKey = AudioKeys.Original(track.Id, type!); // RefuseAsync always throws, so type is set here
        await audio.CopyAsync(start.IncomingKey, originalKey, ct);
        await audio.DeleteAsync(start.IncomingKey, ct);

        AudioInspectionResult inspection = await inspector.InspectAsync(originalKey, ct);
        DateTime now = clock.GetUtcNow().UtcDateTime;
        string? replacedKey = track.OriginalObjectKey;
        track.AttachOriginal(originalKey, type!.ContentType, stat.SizeBytes, inspectionPending: !inspection.Available, now);
        start.Complete(now);
        await db.SaveChangesAsync(ct);

        if (replacedKey is not null && replacedKey != originalKey) await audio.DeleteAsync(replacedKey, ct);
        jobs.EnqueueHashOriginal(track.Id);
        return CreatorCatalogMapping.Map(track);
    }

    /// <summary>Deletes the incoming object, closes the start, and throws <paramref name="refusal"/>.</summary>
    private async Task RefuseAsync(UploadStart start, Exception refusal, CancellationToken ct)
    {
        await audio.DeleteAsync(start.IncomingKey, ct);
        start.Complete(clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        throw refusal;
    }

    private static string FormatMb(long bytes) => $"{bytes / (1024.0 * 1024):0.#} MB";
}

public class CompleteOriginalUploadValidator : AbstractValidator<CompleteOriginalUploadCommand>
{
    public CompleteOriginalUploadValidator() => RuleFor(x => x.TrackId).NotEmpty();
}

// ── Quota reads ──────────────────────────────────────────────────────────────

public static class QuotaMapping
{
    public static string Label(string key) => key switch
    {
        CreatorQuotaKeys.UploadsPerDay => "Uploads today",
        CreatorQuotaKeys.TracksTotal => "Tracks",
        CreatorQuotaKeys.StorageBytesTotal => "Storage (bytes)",
        CreatorQuotaKeys.PendingUploads => "Uploads waiting to be processed",
        _ => key,
    };

    public static CreatorQuotaResponse Map(CreatorQuotaSnapshot s, long? maxFileBytes = null) =>
        new(s.Tier.ToString(),
            s.Items.Select(i => new CreatorQuotaItemResponse(i.Key, Label(i.Key), i.Used, i.Limit, i.Overridden)).ToList(),
            s.UploadsPerDayResetsAt,
            maxFileBytes);
}

/// <summary>The caller's own upload limits ("3 of 5 uploads today"). A caller without a creator profile gets 404.</summary>
public record GetMyUploadQuotaQuery : IRequest<CreatorQuotaResponse>;

public class GetMyUploadQuotaHandler(IAppDbContext db, ICurrentUser currentUser, IPlanLimitService limits, IOptions<UploadOptions> options)
    : IRequestHandler<GetMyUploadQuotaQuery, CreatorQuotaResponse>
{
    public async Task<CreatorQuotaResponse> Handle(GetMyUploadQuotaQuery query, CancellationToken ct)
    {
        Guid artistId = await db.Artists.Where(a => a.UserId == currentUser.UserId).Select(a => a.Id).FirstOrDefaultAsync(ct);
        if (artistId == Guid.Empty) throw new NotFoundException(nameof(Artist), currentUser.UserId);
        return QuotaMapping.Map(await limits.GetCreatorQuotaAsync(artistId, ct), options.Value.MaxBytes);
    }
}

public class GetMyUploadQuotaValidator : AbstractValidator<GetMyUploadQuotaQuery>;

/// <summary>Admin: any creator's upload limits.</summary>
public record GetCreatorUploadQuotaQuery(Guid ArtistId) : IRequest<CreatorQuotaResponse>;

public class GetCreatorUploadQuotaHandler(IAppDbContext db, IPlanLimitService limits)
    : IRequestHandler<GetCreatorUploadQuotaQuery, CreatorQuotaResponse>
{
    public async Task<CreatorQuotaResponse> Handle(GetCreatorUploadQuotaQuery query, CancellationToken ct)
    {
        if (!await db.Artists.AnyAsync(a => a.Id == query.ArtistId, ct))
            throw new NotFoundException(nameof(Artist), query.ArtistId);
        return QuotaMapping.Map(await limits.GetCreatorQuotaAsync(query.ArtistId, ct));
    }
}

public class GetCreatorUploadQuotaValidator : AbstractValidator<GetCreatorUploadQuotaQuery>
{
    public GetCreatorUploadQuotaValidator() => RuleFor(x => x.ArtistId).NotEmpty();
}

// ── Admin: trust tier and per-creator overrides ──────────────────────────────

public record SetUploadTrustTierCommand(Guid ArtistId, SetUploadTrustTierRequest Request)
    : IRequest<CreatorQuotaResponse>, IAuditableCommand
{
    public string AuditAction => "creator.upload_tier_set";
    public string AuditTargetType => nameof(Artist);
    public Guid AuditTargetId => ArtistId;
}

public class SetUploadTrustTierHandler(IAppDbContext db, IPlanLimitService limits, TimeProvider clock)
    : IRequestHandler<SetUploadTrustTierCommand, CreatorQuotaResponse>
{
    public async Task<CreatorQuotaResponse> Handle(SetUploadTrustTierCommand command, CancellationToken ct)
    {
        Artist artist = await db.Artists.FirstOrDefaultAsync(a => a.Id == command.ArtistId, ct)
            ?? throw new NotFoundException(nameof(Artist), command.ArtistId);
        artist.SetUploadTrustTier(Enum.Parse<UploadTrustTier>(command.Request.Tier), clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        return QuotaMapping.Map(await limits.GetCreatorQuotaAsync(artist.Id, ct));
    }
}

public class SetUploadTrustTierValidator : AbstractValidator<SetUploadTrustTierCommand>
{
    public SetUploadTrustTierValidator()
    {
        RuleFor(x => x.ArtistId).NotEmpty();
        RuleFor(x => x.Request.Tier)
            .Must(t => t is nameof(UploadTrustTier.New) or nameof(UploadTrustTier.Standard) or nameof(UploadTrustTier.Trusted))
            .WithMessage("The tier must be New, Standard or Trusted.");
    }
}

public record SetCreatorLimitOverrideCommand(Guid ArtistId, SetCreatorLimitOverrideRequest Request)
    : IRequest<CreatorQuotaResponse>, IAuditableCommand
{
    public string AuditAction => "creator.upload_limit_override_set";
    public string AuditTargetType => nameof(Artist);
    public Guid AuditTargetId => ArtistId;
}

public class SetCreatorLimitOverrideHandler(IAppDbContext db, ICurrentUser currentUser, IPlanLimitService limits, TimeProvider clock)
    : IRequestHandler<SetCreatorLimitOverrideCommand, CreatorQuotaResponse>
{
    public async Task<CreatorQuotaResponse> Handle(SetCreatorLimitOverrideCommand command, CancellationToken ct)
    {
        if (!await db.Artists.AnyAsync(a => a.Id == command.ArtistId, ct))
            throw new NotFoundException(nameof(Artist), command.ArtistId);

        string key = command.Request.LimitKey;
        CreatorLimitOverride? existing = await db.CreatorLimitOverrides
            .FirstOrDefaultAsync(o => o.ArtistId == command.ArtistId && o.LimitKey == key, ct);
        DateTime now = clock.GetUtcNow().UtcDateTime;

        if (command.Request.Value is null)
        {
            if (existing is not null) db.CreatorLimitOverrides.Remove(existing);
        }
        else if (existing is null)
        {
            db.CreatorLimitOverrides.Add(new CreatorLimitOverride(command.ArtistId, key, command.Request.Value.Value, currentUser.UserId, now));
        }
        else
        {
            existing.Change(command.Request.Value.Value, currentUser.UserId, now);
        }

        await db.SaveChangesAsync(ct);
        return QuotaMapping.Map(await limits.GetCreatorQuotaAsync(command.ArtistId, ct));
    }
}

public class SetCreatorLimitOverrideValidator : AbstractValidator<SetCreatorLimitOverrideCommand>
{
    public SetCreatorLimitOverrideValidator()
    {
        RuleFor(x => x.ArtistId).NotEmpty();
        RuleFor(x => x.Request.LimitKey)
            .Must(k => CreatorQuotaKeys.Parse(k) is not null)
            .WithMessage("Unknown limit. Use uploads_per_day, tracks_total, storage_bytes_total or pending_uploads.");
        RuleFor(x => x.Request.Value).GreaterThanOrEqualTo(0).When(x => x.Request.Value is not null);
    }
}
