using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Application.Catalog.Genres;

/// <summary>Genre order (D50 GS4): alphabetical by name, culture-invariant, case ignored; the slug breaks a tie.</summary>
internal static class GenreOrder
{
    public static readonly StringComparer Names = StringComparer.InvariantCultureIgnoreCase;

    public static IOrderedEnumerable<Genre> Alphabetical(this IEnumerable<Genre> genres) =>
        genres.OrderBy(g => g.Name, Names).ThenBy(g => g.Slug, StringComparer.Ordinal);
}

/// <summary>Track counts per genre. A family is counted through <c>Track.GenreId</c>, a sub-genre through <c>Track.SubGenreId</c>.</summary>
internal static class GenreCounts
{
    private sealed record Row(Guid GenreId, int Tracks);

    public static Task<Dictionary<Guid, int>> ByFamilyAsync(IQueryable<Track> tracks, CancellationToken ct) =>
        ToDictionaryAsync(tracks.Where(t => t.GenreId != null).GroupBy(t => t.GenreId!.Value).Select(g => new Row(g.Key, g.Count())), ct);

    public static Task<Dictionary<Guid, int>> BySubGenreAsync(IQueryable<Track> tracks, CancellationToken ct) =>
        ToDictionaryAsync(tracks.Where(t => t.SubGenreId != null).GroupBy(t => t.SubGenreId!.Value).Select(g => new Row(g.Key, g.Count())), ct);

    private static async Task<Dictionary<Guid, int>> ToDictionaryAsync(IQueryable<Row> rows, CancellationToken ct) =>
        (await rows.ToListAsync(ct)).ToDictionary(r => r.GenreId, r => r.Tracks);
}

// ── The public options list ──────────────────────────────────────────────────

/// <summary>
/// Every family with its sub-genres (D50, <c>GET /api/v1/catalog/genres</c>), alphabetical (GS4), active and inactive:
/// the caller filters. Anonymous: names, slugs and counts of publicly visible tracks only.
/// </summary>
public record GetGenreOptionsQuery : IRequest<GenreOptionsResponse>;

public class GetGenreOptionsHandler(IAppDbContext db) : IRequestHandler<GetGenreOptionsQuery, GenreOptionsResponse>
{
    public async Task<GenreOptionsResponse> Handle(GetGenreOptionsQuery query, CancellationToken ct)
    {
        List<Genre> genres = await db.Genres.AsNoTracking().ToListAsync(ct);
        Dictionary<Guid, int> visible = await GenreCounts.ByFamilyAsync(db.Tracks.AsNoTracking().WherePubliclyVisible(), ct);
        ILookup<Guid?, Genre> subGenres = genres.Where(g => !g.IsFamily).ToLookup(g => g.ParentGenreId);

        List<GenreOptionResponse> items = genres.Where(g => g.IsFamily).Alphabetical()
            .Select(family => new GenreOptionResponse(family.Id, family.Name, family.Slug, family.IsActive,
                visible.GetValueOrDefault(family.Id),
                subGenres[family.Id].Alphabetical().Select(s => new SubGenreOptionResponse(s.Id, s.Name, s.Slug, s.IsActive)).ToList()))
            .ToList();
        return new GenreOptionsResponse(items);
    }
}

public class GetGenreOptionsValidator : AbstractValidator<GetGenreOptionsQuery>;

// ── The admin list ───────────────────────────────────────────────────────────

/// <summary>
/// Every genre for the admin page (D50): each family, alphabetical, followed by its sub-genres, alphabetical, with how
/// many tracks have it (all statuses; deleted tracks are left out by the soft-delete filter) and how many of those are
/// publicly visible.
/// </summary>
public record GetAdminGenresQuery : IRequest<List<AdminGenreResponse>>;

public class GetAdminGenresHandler(IAppDbContext db) : IRequestHandler<GetAdminGenresQuery, List<AdminGenreResponse>>
{
    public async Task<List<AdminGenreResponse>> Handle(GetAdminGenresQuery query, CancellationToken ct)
    {
        List<Genre> genres = await db.Genres.AsNoTracking().ToListAsync(ct);
        IQueryable<Track> all = db.Tracks.AsNoTracking();
        IQueryable<Track> visible = db.Tracks.AsNoTracking().WherePubliclyVisible();
        Dictionary<Guid, int> familyTracks = await GenreCounts.ByFamilyAsync(all, ct);
        Dictionary<Guid, int> familyVisible = await GenreCounts.ByFamilyAsync(visible, ct);
        Dictionary<Guid, int> subTracks = await GenreCounts.BySubGenreAsync(all, ct);
        Dictionary<Guid, int> subVisible = await GenreCounts.BySubGenreAsync(visible, ct);
        ILookup<Guid?, Genre> subGenres = genres.Where(g => !g.IsFamily).ToLookup(g => g.ParentGenreId);

        List<AdminGenreResponse> rows = [];
        foreach (Genre family in genres.Where(g => g.IsFamily).Alphabetical())
        {
            rows.Add(AdminGenres.Map(family, familyTracks.GetValueOrDefault(family.Id), familyVisible.GetValueOrDefault(family.Id)));
            rows.AddRange(subGenres[family.Id].Alphabetical()
                .Select(s => AdminGenres.Map(s, subTracks.GetValueOrDefault(s.Id), subVisible.GetValueOrDefault(s.Id))));
        }
        return rows;
    }
}

public class GetAdminGenresValidator : AbstractValidator<GetAdminGenresQuery>;

internal static class AdminGenres
{
    public static AdminGenreResponse Map(Genre g, int trackCount, int visibleTrackCount) =>
        new(g.Id, g.Name, g.Slug, g.ParentGenreId, g.IsActive, trackCount, visibleTrackCount);

    /// <summary>One genre with its own counts, for the answer to a create or an update.</summary>
    public static async Task<AdminGenreResponse> MapWithCountsAsync(IAppDbContext db, Genre g, CancellationToken ct)
    {
        IQueryable<Track> tracks = g.IsFamily
            ? db.Tracks.AsNoTracking().Where(t => t.GenreId == g.Id)
            : db.Tracks.AsNoTracking().Where(t => t.SubGenreId == g.Id);
        return Map(g, await tracks.CountAsync(ct), await tracks.WherePubliclyVisible().CountAsync(ct));
    }
}
