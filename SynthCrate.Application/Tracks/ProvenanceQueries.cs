using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SynthCrate.Application.AiDetection;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Catalog.Covers;
using SynthCrate.Application.Catalog.Delete;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Provenance;

namespace SynthCrate.Application.Tracks;

public static class ProvenanceQueries
{
    /// <summary>The wording creators accept now: the highest version on record (version 0 is seeded).</summary>
    public static async Task<AttestationWording> CurrentWordingAsync(IAppDbContext db, CancellationToken ct) =>
        await db.AttestationWordings.OrderByDescending(w => w.Version).FirstOrDefaultAsync(ct)
        ?? throw new InvalidOperationException("No attestation wording is on record; the seed migration did not run.");

    public static AdminAiGeneratorResponse ToAdmin(AiGenerator g) =>
        new(g.Id, g.Name, g.Slug, g.IsActive, g.SortOrder, g.IsOther);
}

// ── Public: the generator list ───────────────────────────────────────────────

/// <summary>Active AI generators, in display order (public read, risk-areas P2.3).</summary>
public record GetAiGeneratorsQuery : IRequest<List<AiGeneratorResponse>>;

public class GetAiGeneratorsHandler(IAppDbContext db) : IRequestHandler<GetAiGeneratorsQuery, List<AiGeneratorResponse>>
{
    public async Task<List<AiGeneratorResponse>> Handle(GetAiGeneratorsQuery query, CancellationToken ct)
    {
        List<AiGenerator> rows = await db.AiGenerators.AsNoTracking()
            .Where(g => g.IsActive)
            .OrderBy(g => g.SortOrder).ThenBy(g => g.Name)
            .ToListAsync(ct);
        return rows.Select(g => new AiGeneratorResponse(g.Id, g.Name, g.Slug, g.IsOther)).ToList();
    }
}

public class GetAiGeneratorsValidator : AbstractValidator<GetAiGeneratorsQuery>;

// ── Creator: a track's provenance ────────────────────────────────────────────

/// <summary>A track's provenance for its owner or an admin (non-public read through the guard: 404 for others).</summary>
public record GetTrackProvenanceQuery(Guid TrackId) : IRequest<CreatorTrackProvenanceResponse>;

public class GetTrackProvenanceHandler(IAppDbContext db, ICurrentUser currentUser)
    : IRequestHandler<GetTrackProvenanceQuery, CreatorTrackProvenanceResponse>
{
    public async Task<CreatorTrackProvenanceResponse> Handle(GetTrackProvenanceQuery query, CancellationToken ct)
    {
        Track track = await CatalogOwnershipGuard.LoadOwnedTrackAsync(db, query.TrackId, currentUser, ct);
        TrackProvenance? p = await db.TrackProvenances.AsNoTracking()
            .Include(x => x.Generator)
            .FirstOrDefaultAsync(x => x.TrackId == track.Id, ct);
        AttestationWording current = await ProvenanceQueries.CurrentWordingAsync(db, ct);
        return new CreatorTrackProvenanceResponse(
            track.Id,
            p is null ? null : ProvenanceText.ToResponse(p, p.Generator?.Name ?? string.Empty),
            ProvenanceText.ToResponse(current),
            p is not null && p.AttestedAt is not null && p.AttestationVersion == current.Version);
    }
}

public class GetTrackProvenanceValidator : AbstractValidator<GetTrackProvenanceQuery>
{
    public GetTrackProvenanceValidator() => RuleFor(x => x.TrackId).NotEmpty();
}

// ── Public: one track page ───────────────────────────────────────────────────

/// <summary>
/// A public track by slug, through the single visibility rule (risk-areas P2.3, P1.3). Anything not publicly
/// visible is 404 here; P5 distinguishes taken-down pages (410) at the public endpoint.
/// </summary>
public record GetPublicTrackQuery(string Slug) : IRequest<PublicTrackResponse>;

public class GetPublicTrackHandler(IAppDbContext db, IOptions<AiDetectionOptions> aiOptions, IR2Service r2) : IRequestHandler<GetPublicTrackQuery, PublicTrackResponse>
{
    public const string TakenDownMessage = "This content was removed.";

    public async Task<PublicTrackResponse> Handle(GetPublicTrackQuery query, CancellationToken ct)
    {
        Track? track = await db.Tracks.AsNoTracking()
            .WherePubliclyVisible()
            .Include(t => t.Release)
            .Include(t => t.Artist)
            .Include(t => t.Provenance!).ThenInclude(p => p.Generator)
            .FirstOrDefaultAsync(t => t.Slug == query.Slug, ct);
        if (track is null)
        {
            // D19 DL5: deleted by its creator answers 410 too (IgnoreQueryFilters: approved usage, the flag only).
            if (await db.Tracks.IgnoreQueryFilters().AnyAsync(t => t.Slug == query.Slug && t.DeletedAt != null, ct))
                throw new GoneException(CatalogDeleteMessages.TrackGone);
            // D11b (risk-areas P5.4): taken down by a moderation decision (the track or its release) answers 410 Gone;
            // anything else not visible stays 404, so a draft or a hidden track is indistinguishable from none.
            bool takenDown = await db.Tracks.AsNoTracking().AnyAsync(t => t.Slug == query.Slug
                && (t.Status == TrackStatus.TakenDown || t.Release.Status == ReleaseStatus.TakenDown), ct);
            if (takenDown) throw new GoneException(TakenDownMessage);
            throw new NotFoundException(nameof(Track), query.Slug);
        }

        string? genreName = track.GenreId is Guid gid
            ? await db.Genres.AsNoTracking().Where(g => g.Id == gid).Select(g => g.Name).FirstOrDefaultAsync(ct)
            : null;
        string? subGenreName = track.SubGenreId is Guid sid // D50: shown after the genre, "House › Deep House"
            ? await db.Genres.AsNoTracking().Where(g => g.Id == sid).Select(g => g.Name).FirstOrDefaultAsync(ct)
            : null;

        // AI detection P3.2: the latest completed scan only, so a pending rescan never blanks the result (AD2).
        // PD67: a human-made scan shows as under review / reviewed, never as a "Human-made" verdict.
        TrackAiScan? scan = await AiScanReads.LatestCompletedAsync(db, track.Id, ct);
        HumanScanReview review = await AiScanReads.HumanScanReviewAsync(db, track.Id, ct);
        return PublicTrackMapping.Map(track, genreName, AiDetectionText.ForListener(scan, track.AiScoreHiddenReason, review, aiOptions.Value),
            ReleaseCoverUrls.ForPublicTrack(r2, track), subGenreName);
    }
}

public class GetPublicTrackValidator : AbstractValidator<GetPublicTrackQuery>
{
    public GetPublicTrackValidator() => RuleFor(x => x.Slug).NotEmpty().MaximumLength(100);
}

public static class PublicTrackMapping
{
    public static string CreatorName(Artist a) => $"{a.FirstName} {a.LastName}".Trim();

    public static PublicTrackResponse Map(
        Track track, string? genreName, PublicAiDetectionResponse aiDetection, string? coverUrl, string? subGenreName = null) =>
        new(track.Id, track.Title, track.Slug, CreatorName(track.Artist), track.Artist.Slug,
            track.Release.Title, track.Release.Slug, genreName, track.DurationMs, track.PublishedAt,
            track.Provenance is null
                ? null
                : ProvenanceText.ToPublic(track.Provenance, track.Provenance.Generator?.Name ?? string.Empty),
            aiDetection,
            coverUrl,
            subGenreName,
            track.HasPreview);
}

// ── Admin: the full generator list and the wording history ───────────────────

public record GetAdminAiGeneratorsQuery : IRequest<List<AdminAiGeneratorResponse>>;

public class GetAdminAiGeneratorsHandler(IAppDbContext db) : IRequestHandler<GetAdminAiGeneratorsQuery, List<AdminAiGeneratorResponse>>
{
    public async Task<List<AdminAiGeneratorResponse>> Handle(GetAdminAiGeneratorsQuery query, CancellationToken ct)
    {
        List<AiGenerator> rows = await db.AiGenerators.AsNoTracking()
            .OrderBy(g => g.SortOrder).ThenBy(g => g.Name).ToListAsync(ct);
        return rows.Select(ProvenanceQueries.ToAdmin).ToList();
    }
}

public class GetAdminAiGeneratorsValidator : AbstractValidator<GetAdminAiGeneratorsQuery>;

public record GetAttestationWordingsQuery : IRequest<List<AttestationWordingResponse>>;

public class GetAttestationWordingsHandler(IAppDbContext db) : IRequestHandler<GetAttestationWordingsQuery, List<AttestationWordingResponse>>
{
    public async Task<List<AttestationWordingResponse>> Handle(GetAttestationWordingsQuery query, CancellationToken ct)
    {
        List<AttestationWording> rows = await db.AttestationWordings.AsNoTracking()
            .OrderByDescending(w => w.Version).ToListAsync(ct);
        return rows.Select(ProvenanceText.ToResponse).ToList();
    }
}

public class GetAttestationWordingsValidator : AbstractValidator<GetAttestationWordingsQuery>;
