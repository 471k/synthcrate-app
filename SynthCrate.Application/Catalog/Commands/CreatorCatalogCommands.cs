using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Uploads;

namespace SynthCrate.Application.Catalog.Commands;

// ── Create a release ─────────────────────────────────────────────────────────

/// <summary>A draft release on the caller's own creator profile. A suspended creator is refused (403).</summary>
public record CreateReleaseCommand(CreateReleaseRequest Request) : IRequest<CreatorReleaseResponse>;

public class CreateReleaseHandler(IAppDbContext db, ICurrentUser currentUser, TimeProvider clock)
    : IRequestHandler<CreateReleaseCommand, CreatorReleaseResponse>
{
    public async Task<CreatorReleaseResponse> Handle(CreateReleaseCommand command, CancellationToken ct)
    {
        Artist artist = await CatalogOwnershipGuard.LoadCallersWritableArtistAsync(db, currentUser, ct);
        string title = command.Request.Title.Trim();
        Guid id = Guid.NewGuid();
        Release release = new(artist.Id, title, await CatalogSlugs.ForNewReleaseAsync(db, title, id, ct))
        {
            Id = id,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
            UpdatedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.Releases.Add(release);
        await db.SaveChangesAsync(ct);
        return CreatorCatalogMapping.Map(release, coverUrl: null); // a new release has no cover yet
    }
}

public class CreateReleaseValidator : AbstractValidator<CreateReleaseCommand>
{
    public CreateReleaseValidator() => RuleFor(x => x.Request.Title).NotEmpty().MaximumLength(200);
}

// ── Edit a release ───────────────────────────────────────────────────────────

/// <summary>
/// The owner or an admin edits a release; anyone else gets 404; a suspended owner gets 403; a taken-down release is
/// locked for its owner (409, PD75).
/// </summary>
public record UpdateReleaseCommand(Guid Id, UpdateReleaseRequest Request) : IRequest<CreatorReleaseResponse>;

public class UpdateReleaseHandler(IAppDbContext db, ICurrentUser currentUser, TimeProvider clock, IR2Service r2)
    : IRequestHandler<UpdateReleaseCommand, CreatorReleaseResponse>
{
    public async Task<CreatorReleaseResponse> Handle(UpdateReleaseCommand command, CancellationToken ct)
    {
        Release release = await CatalogOwnershipGuard.LoadOwnedReleaseAsync(db, command.Id, currentUser, ct);
        CatalogOwnershipGuard.EnsureNotSuspended(release.Artist, currentUser);
        CatalogModerationLock.EnsureNotTakenDown(release, track: null, currentUser); // PD75
        release.Rename(command.Request.Title.Trim(), clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        return CreatorCatalogMapping.Map(release, r2);
    }
}

public class UpdateReleaseValidator : AbstractValidator<UpdateReleaseCommand>
{
    public UpdateReleaseValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Request.Title).NotEmpty().MaximumLength(200);
    }
}

// ── Create a track ───────────────────────────────────────────────────────────

/// <summary>
/// A track on one of the caller's releases, in <c>Uploaded</c> (its audio file arrives through P3's upload flow).
/// Another creator's release answers 404; a suspended owner gets 403.
/// </summary>
public record CreateTrackCommand(CreateTrackRequest Request) : IRequest<CreatorTrackResponse>;

public class CreateTrackHandler(IAppDbContext db, ICurrentUser currentUser, TimeProvider clock, IPlanLimitService limits)
    : IRequestHandler<CreateTrackCommand, CreatorTrackResponse>
{
    public async Task<CreatorTrackResponse> Handle(CreateTrackCommand command, CancellationToken ct)
    {
        CreateTrackRequest req = command.Request;
        Release release = await CatalogOwnershipGuard.LoadOwnedReleaseAsync(db, req.ReleaseId, currentUser, ct);
        CatalogOwnershipGuard.EnsureNotSuspended(release.Artist, currentUser);
        CatalogModerationLock.EnsureNotTakenDown(release, track: null, currentUser); // PD75: no new track on it
        await EnsureGenreExistsAsync(db, req.GenreId, ct);
        await limits.EnsureCreatorWithinLimitAsync(release.ArtistId, CreatorQuota.TracksTotal, 1, ct); // tracks_total (P3.3)

        string title = req.Title.Trim();
        Guid id = Guid.NewGuid();
        DateTime now = clock.GetUtcNow().UtcDateTime;
        Track track = new(release.Id, release.ArtistId, title, await CatalogSlugs.ForNewTrackAsync(db, title, id, ct), req.GenreId)
        {
            Id = id,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Tracks.Add(track);
        await db.SaveChangesAsync(ct);
        return CreatorCatalogMapping.Map(track);
    }

    internal static async Task EnsureGenreExistsAsync(IAppDbContext db, Guid? genreId, CancellationToken ct)
    {
        if (genreId is Guid id && !await db.Genres.AnyAsync(g => g.Id == id, ct))
            throw new BusinessRuleViolationException("That genre doesn't exist.");
    }
}

public class CreateTrackValidator : AbstractValidator<CreateTrackCommand>
{
    public CreateTrackValidator()
    {
        RuleFor(x => x.Request.ReleaseId).NotEmpty();
        RuleFor(x => x.Request.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Request.GenreId).NotEqual(Guid.Empty).When(x => x.Request.GenreId is not null);
    }
}

// ── Edit a track ─────────────────────────────────────────────────────────────

/// <summary>
/// The owner or an admin edits a track's details; anyone else gets 404; a suspended owner gets 403; a taken-down track,
/// or a track on a taken-down release, is locked for its owner (409, PD75).
/// </summary>
public record UpdateTrackCommand(Guid Id, UpdateTrackRequest Request) : IRequest<CreatorTrackResponse>;

public class UpdateTrackHandler(IAppDbContext db, ICurrentUser currentUser, TimeProvider clock)
    : IRequestHandler<UpdateTrackCommand, CreatorTrackResponse>
{
    public async Task<CreatorTrackResponse> Handle(UpdateTrackCommand command, CancellationToken ct)
    {
        Track track = await CatalogOwnershipGuard.LoadOwnedTrackAsync(db, command.Id, currentUser, ct);
        CatalogOwnershipGuard.EnsureNotSuspended(track.Artist, currentUser);
        CatalogModerationLock.EnsureNotTakenDown(track, currentUser); // PD75
        await CreateTrackHandler.EnsureGenreExistsAsync(db, command.Request.GenreId, ct);
        track.Edit(command.Request.Title.Trim(), command.Request.GenreId, track.SubGenreId, clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        return CreatorCatalogMapping.Map(track);
    }
}

public class UpdateTrackValidator : AbstractValidator<UpdateTrackCommand>
{
    public UpdateTrackValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Request.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Request.GenreId).NotEqual(Guid.Empty).When(x => x.Request.GenreId is not null);
    }
}
