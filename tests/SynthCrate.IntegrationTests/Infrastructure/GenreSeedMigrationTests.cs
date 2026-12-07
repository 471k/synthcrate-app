using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Domain.Entities;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Persistence.Configurations;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// D50 P1 (PD108): the migration <c>AddGenreIsActiveSubGenreAndSeed</c> applies to an empty MySQL database (the fixture
/// runs every migration) and leaves the approved list in <c>genres</c>: 15 families, 37 sub-genres, each sub-genre under
/// its family, all active. <c>tracks</c> only gains the nullable <c>SubGenreId</c>.
/// </summary>
[Collection("Database")]
public class GenreSeedMigrationTests(DatabaseFixture fixture)
{
    [Fact]
    public async Task TheMigration_SeedsFifteenFamiliesAndThirtySevenSubGenres_UnderTheRightParents()
    {
        await using AppDbContext db = fixture.CreateDbContext();
        HashSet<Guid> seedIds = GenreSeed.All.Select(g => g.Id).ToHashSet();
        List<Genre> rows = await db.Genres.AsNoTracking().Where(g => seedIds.Contains(g.Id)).ToListAsync();

        rows.Should().HaveCount(52);
        rows.Count(g => g.ParentGenreId == null).Should().Be(15);
        rows.Count(g => g.ParentGenreId != null).Should().Be(37);
        rows.Should().OnlyContain(g => g.IsActive);

        Dictionary<Guid, Genre> byId = rows.ToDictionary(g => g.Id);
        foreach (GenreSeed.Row seeded in GenreSeed.All)
        {
            Genre row = byId[seeded.Id];
            row.Name.Should().Be(seeded.Name);
            row.Slug.Should().Be(seeded.Slug);
            row.ParentGenreId.Should().Be(seeded.ParentGenreId);
        }

        // One level only (GS1): every sub-genre's parent is a family.
        foreach (Genre sub in rows.Where(g => g.ParentGenreId != null))
            byId[sub.ParentGenreId!.Value].ParentGenreId.Should().BeNull($"{sub.Name} must hang under a family");

        byId[GenreSeed.SubGenre("house-deep-house")].ParentGenreId.Should().Be(GenreSeed.House);
        byId[GenreSeed.SubGenre("techno-raw-deep-hypnotic")].ParentGenreId.Should().Be(GenreSeed.Techno);
        byId[GenreSeed.SubGenre("trance-raw-deep-hypnotic")].ParentGenreId.Should().Be(GenreSeed.Trance);
    }

    [Fact]
    public async Task IsActive_DefaultsToTrue_ForARowInsertedWithoutIt()
    {
        Guid id = Guid.NewGuid();
        string slug = CatalogSeed.Unique("raw-genre");
        await using AppDbContext db = fixture.CreateDbContext();
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO genres (Id, Name, Slug) VALUES ({id}, {"Raw insert"}, {slug})");

        (await db.Genres.AsNoTracking().SingleAsync(g => g.Id == id)).IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task ATrack_KeepsItsSubGenre_AndAReferencedSubGenreCannotBeDeleted()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        Genre family = new("Seed Check", CatalogSeed.Unique("seed-check"));
        Genre sub = new("Seed Check Sub", CatalogSeed.Unique("seed-check-sub"), family.Id);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            db.Genres.AddRange(family, sub);
            Track row = await db.Tracks.SingleAsync(t => t.Id == track.Id);
            row.Edit(row.Title, family.Id, sub.Id, DateTime.UtcNow);
            await db.SaveChangesAsync();
        }

        await using AppDbContext check = fixture.CreateDbContext();
        Track saved = await check.Tracks.AsNoTracking().SingleAsync(t => t.Id == track.Id);
        saved.GenreId.Should().Be(family.Id);
        saved.SubGenreId.Should().Be(sub.Id);

        // Restrict (GS2): a genre is switched off, never deleted, so a track never loses its sub-genre this way.
        Func<Task> delete = () => check.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM genres WHERE Id = {sub.Id}");
        await delete.Should().ThrowAsync<Exception>();
        (await check.Genres.AsNoTracking().AnyAsync(g => g.Id == sub.Id)).Should().BeTrue();
    }
}
