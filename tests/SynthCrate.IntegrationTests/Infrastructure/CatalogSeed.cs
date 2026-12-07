using Microsoft.EntityFrameworkCore;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Provenance;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Persistence.Configurations;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>Catalog rows for the risk-areas integration tests, each with unique slugs and emails.</summary>
public static class CatalogSeed
{
    private static readonly DateTime Now = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

    public static readonly IReadOnlySet<int> KnownVersions = new HashSet<int> { 0 };

    /// <summary>Complete provenance on a seeded generator, attested at the seeded placeholder wording (version 0).</summary>
    public static void AttachProvenance(Track track, Guid attestedBy)
    {
        TrackProvenance p = track.EnsureProvenance(Now);
        p.Declare(new ProvenanceDetails(AiGeneratorSeed.Suno, false, "v5", null,
            ProvenanceParts.FromV1(VocalsMode.SyntheticVocals, HumanEditing.Edited), "Pro", DownloadChannel.GeneratorWebsite, null), Now);
        p.Attest(0, attestedBy, Now);
    }

    /// <summary>
    /// Publishes the track as it stands. A track with no genre ends up published without one, as tracks published
    /// before the genre rule are (D50 GS6, PD101): the rule is part of the publish transition only.
    /// </summary>
    public static void Publish(Track track, DateTime now)
    {
        bool withoutGenre = track.GenreId is null;
        if (withoutGenre) track.Edit(track.Title, GenreSeed.Electronica, null, now);
        track.Publish(now, KnownVersions);
        if (withoutGenre) track.Edit(track.Title, null, null, now);
    }

    public static string Unique(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..30];

    public static async Task<Artist> ArtistAsync(DatabaseFixture fixture, Guid? userId, bool suspended = false)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        Artist artist = new() { UserId = userId, FirstName = "Seed", LastName = "Creator", Email = $"{Guid.NewGuid():N}@test.local" };
        artist.SetSlug(Unique("creator"));
        if (suspended) artist.Suspend("seed", Now);
        db.Artists.Add(artist);
        await db.SaveChangesAsync();
        return artist;
    }

    /// <summary>A release and one track on it, both published unless told otherwise.</summary>
    public static async Task<(Release Release, Track Track)> PublishedTrackAsync(
        DatabaseFixture fixture, Artist artist, bool publishRelease = true, bool publishTrack = true)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        Release release = new(artist.Id, "Seed Release", Unique("release"));
        if (publishRelease) release.Publish(Now);
        Track track = new(release.Id, artist.Id, "Seed Track", Unique("track"), null);
        track.BeginProcessing(Now);
        track.MarkProcessed(Now);
        AttachProvenance(track, artist.UserId ?? Guid.NewGuid());
        if (publishTrack) Publish(track, Now);
        db.Releases.Add(release);
        db.Tracks.Add(track);
        await db.SaveChangesAsync();
        return (release, track);
    }

    /// <summary>Gives a seeded track a genre (a family) and, optionally, one of that family's sub-genres (D50).</summary>
    public static async Task SetGenreAsync(DatabaseFixture fixture, Guid trackId, Guid? genreId, Guid? subGenreId = null)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        Track track = await db.Tracks.SingleAsync(t => t.Id == trackId);
        track.Edit(track.Title, genreId, subGenreId, DateTime.UtcNow);
        await db.SaveChangesAsync();
    }
}
