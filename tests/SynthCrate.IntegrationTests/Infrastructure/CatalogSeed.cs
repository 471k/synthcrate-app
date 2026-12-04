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
        if (publishTrack) track.Publish(Now, KnownVersions);
        db.Releases.Add(release);
        db.Tracks.Add(track);
        await db.SaveChangesAsync();
        return (release, track);
    }
}
