using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Charts;
using SynthCrate.Domain.Entities;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Application;

/// <summary>
/// Risk-areas P1.3 against a real database: the single visibility rule excludes one row per hiding level (track
/// hidden, release hidden, creator suspended, track/release/creator soft-deleted, taken down) and keeps a profile
/// detached from a deleted account visible.
/// </summary>
[Collection("Database")]
public class CatalogVisibilityIntegrationTests(DatabaseFixture fixture)
{
    private static readonly DateTime Now = new(2026, 11, 27, 13, 0, 0, DateTimeKind.Utc);

    private async Task<Guid[]> VisibleAmongAsync(params Guid[] trackIds)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.Tracks.AsNoTracking().WherePubliclyVisible()
            .Where(t => trackIds.Contains(t.Id)).Select(t => t.Id).ToArrayAsync();
    }

    private async Task MutateAsync(Guid trackId, Action<Track> change)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        Track track = await db.Tracks.Include(t => t.Release).Include(t => t.Artist).SingleAsync(t => t.Id == trackId);
        change(track);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task EachHidingLevel_IsExcluded_AndAPublishedTrackIsIncluded()
    {
        Artist visibleCreator = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track visible) = await CatalogSeed.PublishedTrackAsync(fixture, visibleCreator);
        (_, Track trackHidden) = await CatalogSeed.PublishedTrackAsync(fixture, visibleCreator);
        (_, Track releaseHidden) = await CatalogSeed.PublishedTrackAsync(fixture, visibleCreator);
        (_, Track trackDeleted) = await CatalogSeed.PublishedTrackAsync(fixture, visibleCreator);
        (_, Track releaseDeleted) = await CatalogSeed.PublishedTrackAsync(fixture, visibleCreator);
        (_, Track takenDown) = await CatalogSeed.PublishedTrackAsync(fixture, visibleCreator);
        (_, Track draftRelease) = await CatalogSeed.PublishedTrackAsync(fixture, visibleCreator, publishRelease: false);
        (_, Track unpublished) = await CatalogSeed.PublishedTrackAsync(fixture, visibleCreator, publishTrack: false);
        Artist suspended = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid(), suspended: true);
        (_, Track bySuspended) = await CatalogSeed.PublishedTrackAsync(fixture, suspended);
        Artist deletedCreator = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track byDeleted) = await CatalogSeed.PublishedTrackAsync(fixture, deletedCreator);

        await MutateAsync(trackHidden.Id, t => t.Hide("test", Now));
        await MutateAsync(releaseHidden.Id, t => t.Release.Hide("test", Now));
        await MutateAsync(trackDeleted.Id, t => t.DeletedAt = Now);
        await MutateAsync(releaseDeleted.Id, t => t.Release.DeletedAt = Now);
        await MutateAsync(takenDown.Id, t => t.TakeDown(Guid.NewGuid(), Now));
        await MutateAsync(byDeleted.Id, t => t.Artist.DeletedAt = Now);

        Guid[] result = await VisibleAmongAsync(visible.Id, trackHidden.Id, releaseHidden.Id, trackDeleted.Id,
            releaseDeleted.Id, takenDown.Id, draftRelease.Id, unpublished.Id, bySuspended.Id, byDeleted.Id);

        result.Should().Equal(visible.Id);
    }

    [Fact]
    public async Task ADetachedProfile_StaysVisible()
    {
        Artist creator = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (Release release, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, creator);
        await MutateAsync(track.Id, t => t.Artist.DetachFromAccount(Now));

        (await VisibleAmongAsync(track.Id)).Should().Equal(track.Id);
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.Releases.WherePubliclyVisible().AnyAsync(r => r.Id == release.Id)).Should().BeTrue();
        (await db.Artists.WherePubliclyVisible().AnyAsync(a => a.Id == creator.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task ReleaseAndCreatorRules_ExcludeSuspendedCreators()
    {
        Artist suspended = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid(), suspended: true);
        (Release release, _) = await CatalogSeed.PublishedTrackAsync(fixture, suspended);

        await using AppDbContext db = fixture.CreateDbContext();
        (await db.Releases.WherePubliclyVisible().AnyAsync(r => r.Id == release.Id)).Should().BeFalse();
        (await db.Artists.WherePubliclyVisible().AnyAsync(a => a.Id == suspended.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task ChartEligibility_ComposesTheVisibilityRule()
    {
        Artist creator = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track visible) = await CatalogSeed.PublishedTrackAsync(fixture, creator);
        (_, Track hidden) = await CatalogSeed.PublishedTrackAsync(fixture, creator);
        await MutateAsync(hidden.Id, t => t.Hide("test", Now));

        await using AppDbContext db = fixture.CreateDbContext();
        Guid[] eligible = await db.Tracks.WhereChartEligible()
            .Where(t => t.Id == visible.Id || t.Id == hidden.Id).Select(t => t.Id).ToArrayAsync();

        eligible.Should().Equal(visible.Id);
    }
}
