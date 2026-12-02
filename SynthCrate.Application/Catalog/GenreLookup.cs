using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;

namespace SynthCrate.Application.Catalog;

/// <summary>
/// Genre names and slugs for a page of track rows (D24 DP3). <c>Track</c> has no <c>Genre</c> navigation, so a row's
/// genre comes from one query over the page's distinct genre ids (none at all when no row has a genre).
/// </summary>
internal static class GenreLookup
{
    public static readonly IReadOnlyDictionary<Guid, (string Name, string Slug)> Empty = new Dictionary<Guid, (string Name, string Slug)>();

    public static async Task<IReadOnlyDictionary<Guid, (string Name, string Slug)>> ForAsync(
        IAppDbContext db, IEnumerable<Guid?> ids, CancellationToken ct)
    {
        List<Guid> distinct = ids.Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
        if (distinct.Count == 0) return Empty;
        var rows = await db.Genres.AsNoTracking()
            .Where(g => distinct.Contains(g.Id))
            .Select(g => new { g.Id, g.Name, g.Slug })
            .ToListAsync(ct);
        return rows.ToDictionary(r => r.Id, r => (r.Name, r.Slug));
    }
}
