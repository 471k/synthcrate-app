using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Catalog.Covers;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Tracks;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Charts;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Provenance;

namespace SynthCrate.Application.Charts;

// ── Public chart read ────────────────────────────────────────────────────────

/// <summary>
/// One page of a current chart (risk-areas P4.6). Anonymous and cached. Reads the stored snapshot, never computes,
/// and applies <see cref="ChartEligibility"/> again on read, so a track taken down since the last computation is gone
/// at once (its rank stays empty until the rebuild job closes the gap). <c>GenreTop100</c> needs a genre slug.
/// <c>StaffPicks</c> reads the curated list. Paging is by rank: pass the last rank seen as <c>after</c>.
/// </summary>
public record GetChartQuery(ChartType ChartType, string? GenreSlug, int? After, int Limit = 50) : IRequest<ChartResponse>;

public class GetChartHandler(IAppDbContext db, IR2Service r2) : IRequestHandler<GetChartQuery, ChartResponse>
{
    public async Task<ChartResponse> Handle(GetChartQuery query, CancellationToken ct)
    {
        int after = query.After ?? 0;
        if (query.ChartType == ChartType.StaffPicks) return await StaffPicksAsync(after, query.Limit, ct);

        Guid? genreId = null;
        if (query.ChartType == ChartType.GenreTop100)
        {
            genreId = await db.Genres.AsNoTracking().Where(g => g.Slug == query.GenreSlug).Select(g => (Guid?)g.Id).FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException(nameof(Genre), query.GenreSlug ?? string.Empty);
        }

        ChartSnapshot? snapshot = await db.ChartSnapshots.AsNoTracking()
            .Where(s => s.ChartType == query.ChartType && s.GenreId == genreId && s.IsCurrent)
            .OrderByDescending(s => s.ComputedAt)
            .FirstOrDefaultAsync(ct);
        if (snapshot is null)
            return new ChartResponse(query.ChartType.ToString(), query.GenreSlug, null, null, null, null, [], null);

        IQueryable<Track> eligible = db.Tracks.AsNoTracking().WhereChartEligible();
        var rows = await db.ChartSnapshotEntries.AsNoTracking()
            .Where(e => e.SnapshotId == snapshot.Id && e.Rank > after)
            .Join(eligible, e => e.TrackId, t => t.Id, (e, t) => new { e.Rank, e.PreviousRank, Track = t })
            .OrderBy(x => x.Rank)
            .Take(query.Limit + 1)
            .Select(x => new
            {
                x.Rank,
                x.PreviousRank,
                x.Track.Id,
                x.Track.Title,
                x.Track.Slug,
                x.Track.Artist.FirstName,
                x.Track.Artist.LastName,
                ArtistSlug = x.Track.Artist.Slug,
                OtherName = x.Track.Provenance != null ? x.Track.Provenance.OtherGeneratorName : null,
                GeneratorName = x.Track.Provenance != null && x.Track.Provenance.Generator != null ? x.Track.Provenance.Generator.Name : null,
                // Chart-eligible tracks are publicly visible, so their release is too (D18 CV6).
                CoverKey = x.Track.Release.CoverObjectKey,
                x.Track.GenreId,
                x.Track.DurationMs,
                x.Track.PublishedAt,
                Vocals = x.Track.Provenance != null ? (VocalsMode?)x.Track.Provenance.VocalsMode : null,
                Classification = x.Track.Provenance != null ? x.Track.Provenance.AiClassification : null,
                // D58 (PD132): the five part origins, composed into the row's code below (same query, no extra trip).
                HasProvenance = x.Track.Provenance != null,
                Composition = x.Track.Provenance != null ? x.Track.Provenance.CompositionOrigin : PartOrigin.NotApplicable,
                Lyrics = x.Track.Provenance != null ? x.Track.Provenance.LyricsOrigin : PartOrigin.NotApplicable,
                VocalsPart = x.Track.Provenance != null ? x.Track.Provenance.VocalsOrigin : PartOrigin.NotApplicable,
                Instrumentation = x.Track.Provenance != null ? x.Track.Provenance.InstrumentationOrigin : PartOrigin.NotApplicable,
                PostProduction = x.Track.Provenance != null ? x.Track.Provenance.PostProductionOrigin : PartOrigin.NotApplicable,
                // D60 (PD149): Track.HasPreview, written out so EF translates it.
                HasPreview = x.Track.PreviewObjectKey != null && x.Track.PreviewBytes > 0,
            })
            .ToListAsync(ct);

        // D24 DP3: one genre query for the page, after the rows.
        IReadOnlyDictionary<Guid, (string Name, string Slug)> genres = await GenreLookup.ForAsync(db, rows.Select(r => r.GenreId), ct);
        List<ChartEntryResponse> entries = rows.Take(query.Limit)
            .Select(r => new ChartEntryResponse(r.Rank, r.PreviousRank,
                new ChartTrackResponse(r.Id, r.Title, r.Slug, $"{r.FirstName} {r.LastName}".Trim(), r.ArtistSlug, r.OtherName ?? r.GeneratorName,
                    CoverUrl: ReleaseCoverUrls.Of(r2, r.CoverKey),
                    DurationMs: r.DurationMs,
                    PublishedAt: r.PublishedAt,
                    GenreName: ChartTracks.GenreOf(genres, r.GenreId)?.Name,
                    GenreSlug: ChartTracks.GenreOf(genres, r.GenreId)?.Slug,
                    VocalsMode: r.Vocals?.ToString(),
                    AiClassification: r.Classification?.ToString(),
                    PartOrigins: r.HasProvenance
                        ? ProvenanceOriginCode.Of(r.Composition, r.Lyrics, r.VocalsPart, r.Instrumentation, r.PostProduction)
                        : null,
                    HasPreview: r.HasPreview)))
            .ToList();
        int? next = rows.Count > query.Limit ? entries[^1].Rank : null;
        return new ChartResponse(query.ChartType.ToString(), query.GenreSlug, snapshot.PeriodStart, snapshot.PeriodEnd,
            snapshot.Version, snapshot.ComputedAt, entries, next);
    }

    private async Task<ChartResponse> StaffPicksAsync(int after, int limit, CancellationToken ct)
    {
        List<ChartTrackResponse> visible = await ChartTracks.VisibleStaffPicksAsync(db, r2, ct);
        List<ChartEntryResponse> all = visible.Select((t, i) => new ChartEntryResponse(i + 1, null, t)).ToList();
        List<ChartEntryResponse> page = all.Where(e => e.Rank > after).Take(limit).ToList();
        int? next = page.Count > 0 && page[^1].Rank < all.Count ? page[^1].Rank : null;
        return new ChartResponse(nameof(ChartType.StaffPicks), null, null, null, null, null, page, next);
    }
}

public class GetChartValidator : AbstractValidator<GetChartQuery>
{
    public GetChartValidator()
    {
        RuleFor(x => x.ChartType).IsInEnum();
        RuleFor(x => x.GenreSlug).NotEmpty().MaximumLength(100).When(x => x.ChartType == ChartType.GenreTop100);
        RuleFor(x => x.After).GreaterThanOrEqualTo(0).When(x => x.After is not null);
        RuleFor(x => x.Limit).InclusiveBetween(1, 100);
    }
}

internal static class ChartTracks
{
    /// <summary>
    /// A track row. The track's <c>Artist</c>, <c>Release</c> and <c>Provenance</c> (with its generator) must be loaded
    /// (the cover is the release's, CV6); <paramref name="genres"/> comes from <see cref="GenreLookup.ForAsync"/> (D24 DP3).
    /// </summary>
    public static ChartTrackResponse Map(Track t, IR2Service r2, IReadOnlyDictionary<Guid, (string Name, string Slug)> genres)
    {
        (string Name, string Slug)? genre = GenreOf(genres, t.GenreId);
        return new ChartTrackResponse(t.Id, t.Title, t.Slug, PublicTrackMapping.CreatorName(t.Artist), t.Artist.Slug,
            t.Provenance is null ? null : t.Provenance.OtherGeneratorName ?? t.Provenance.Generator?.Name,
            CoverUrl: ReleaseCoverUrls.ForPublicTrack(r2, t),
            DurationMs: t.DurationMs,
            PublishedAt: t.PublishedAt,
            GenreName: genre?.Name,
            GenreSlug: genre?.Slug,
            VocalsMode: t.Provenance?.VocalsMode.ToString(),
            AiClassification: t.Provenance?.AiClassification?.ToString(),
            PartOrigins: ProvenanceOriginCode.Of(t.Provenance),
            HasPreview: t.HasPreview);
    }

    /// <summary>Maps a page of tracks with one genre query for the whole page (D24 DP3).</summary>
    public static async Task<List<ChartTrackResponse>> MapAllAsync(IAppDbContext db, IR2Service r2, IReadOnlyList<Track> tracks, CancellationToken ct)
    {
        IReadOnlyDictionary<Guid, (string Name, string Slug)> genres = await GenreLookup.ForAsync(db, tracks.Select(t => t.GenreId), ct);
        return tracks.Select(t => Map(t, r2, genres)).ToList();
    }

    public static (string Name, string Slug)? GenreOf(IReadOnlyDictionary<Guid, (string Name, string Slug)> genres, Guid? genreId) =>
        genreId is Guid id && genres.TryGetValue(id, out (string Name, string Slug) genre) ? genre : null;

    public static async Task<List<ChartTrackResponse>> VisibleStaffPicksAsync(IAppDbContext db, IR2Service r2, CancellationToken ct)
    {
        List<Guid> ids = await db.StaffPicks.AsNoTracking().OrderBy(p => p.SortOrder).Select(p => p.TrackId).ToListAsync(ct);
        List<Track> tracks = await db.Tracks.AsNoTracking().WhereChartEligible()
            .Where(t => ids.Contains(t.Id))
            .Include(t => t.Artist).Include(t => t.Release)
            .Include(t => t.Provenance).ThenInclude(p => p!.Generator)
            .ToListAsync(ct);
        Dictionary<Guid, Track> byId = tracks.ToDictionary(t => t.Id);
        IReadOnlyDictionary<Guid, (string Name, string Slug)> genres = await GenreLookup.ForAsync(db, tracks.Select(t => t.GenreId), ct);
        return ids.Where(byId.ContainsKey).Select(id => Map(byId[id], r2, genres)).ToList();
    }
}

// ── Admin: staff picks ───────────────────────────────────────────────────────

/// <summary>Admin: every staff pick, including any whose track is no longer visible (shown, flagged, not public).</summary>
public record GetStaffPicksQuery : IRequest<List<StaffPickResponse>>;

public class GetStaffPicksHandler(IAppDbContext db, IR2Service r2) : IRequestHandler<GetStaffPicksQuery, List<StaffPickResponse>>
{
    public async Task<List<StaffPickResponse>> Handle(GetStaffPicksQuery query, CancellationToken ct)
    {
        List<StaffPick> picks = await db.StaffPicks.AsNoTracking().OrderBy(p => p.SortOrder).ToListAsync(ct);
        List<Guid> ids = picks.Select(p => p.TrackId).ToList();
        List<Track> tracks = await db.Tracks.AsNoTracking()
            .Where(t => ids.Contains(t.Id))
            .Include(t => t.Artist).Include(t => t.Release)
            .Include(t => t.Provenance).ThenInclude(p => p!.Generator)
            .ToListAsync(ct);
        Dictionary<Guid, Track> byId = tracks.ToDictionary(t => t.Id);
        IReadOnlyDictionary<Guid, (string Name, string Slug)> genres = await GenreLookup.ForAsync(db, tracks.Select(t => t.GenreId), ct);
        return picks.Where(p => byId.ContainsKey(p.TrackId))
            .Select(p => new StaffPickResponse(p.Id, p.SortOrder, p.AddedAt, ChartTracks.Map(byId[p.TrackId], r2, genres),
                CatalogVisibility.IsPubliclyVisible(byId[p.TrackId])))
            .ToList();
    }
}

public class GetStaffPicksValidator : AbstractValidator<GetStaffPicksQuery>;

/// <summary>Admin: add a publicly visible track to the staff picks, at the end of the list. Audited.</summary>
public record AddStaffPickCommand(string TrackSlug) : IRequest<StaffPickResponse>, IAuditableCommand
{
    public string AuditAction => "chart.staff_pick_added";
    public string AuditTargetType => nameof(StaffPick);
    public Guid AuditTargetId => Guid.Empty;
}

public class AddStaffPickHandler(IAppDbContext db, ICurrentUser currentUser, TimeProvider clock, IR2Service r2)
    : IRequestHandler<AddStaffPickCommand, StaffPickResponse>
{
    public const string AlreadyPickedMessage = "This track is already a staff pick.";

    public async Task<StaffPickResponse> Handle(AddStaffPickCommand command, CancellationToken ct)
    {
        Track track = await db.Tracks.AsNoTracking().WherePubliclyVisible()
            .Include(t => t.Artist).Include(t => t.Release)
            .Include(t => t.Provenance).ThenInclude(p => p!.Generator)
            .FirstOrDefaultAsync(t => t.Slug == command.TrackSlug, ct)
            ?? throw new NotFoundException(nameof(Track), command.TrackSlug);
        if (await db.StaffPicks.AnyAsync(p => p.TrackId == track.Id, ct)) throw new ConflictException(AlreadyPickedMessage);

        int sortOrder = 1 + (await db.StaffPicks.Select(p => (int?)p.SortOrder).MaxAsync(ct) ?? 0);
        StaffPick pick = new(track.Id, currentUser.UserId, sortOrder, clock.GetUtcNow().UtcDateTime);
        db.StaffPicks.Add(pick);
        await db.SaveChangesAsync(ct);
        IReadOnlyDictionary<Guid, (string Name, string Slug)> genres = await GenreLookup.ForAsync(db, [track.GenreId], ct);
        return new StaffPickResponse(pick.Id, pick.SortOrder, pick.AddedAt, ChartTracks.Map(track, r2, genres), true);
    }
}

public class AddStaffPickValidator : AbstractValidator<AddStaffPickCommand>
{
    public AddStaffPickValidator() => RuleFor(x => x.TrackSlug).NotEmpty().MaximumLength(200);
}

/// <summary>Admin: remove a staff pick. Audited.</summary>
public record RemoveStaffPickCommand(Guid PickId) : IRequest<Unit>, IAuditableCommand
{
    public string AuditAction => "chart.staff_pick_removed";
    public string AuditTargetType => nameof(StaffPick);
    public Guid AuditTargetId => PickId;
}

public class RemoveStaffPickHandler(IAppDbContext db) : IRequestHandler<RemoveStaffPickCommand, Unit>
{
    public async Task<Unit> Handle(RemoveStaffPickCommand command, CancellationToken ct)
    {
        StaffPick pick = await db.StaffPicks.FirstOrDefaultAsync(p => p.Id == command.PickId, ct)
            ?? throw new NotFoundException(nameof(StaffPick), command.PickId);
        db.StaffPicks.Remove(pick);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public class RemoveStaffPickValidator : AbstractValidator<RemoveStaffPickCommand>
{
    public RemoveStaffPickValidator() => RuleFor(x => x.PickId).NotEmpty();
}
