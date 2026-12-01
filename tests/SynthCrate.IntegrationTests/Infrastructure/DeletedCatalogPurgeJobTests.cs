using Amazon.S3;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SynthCrate.Application.Catalog.Delete;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Jobs;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// D19 P2 (DL3): the purge job removes the audio of tracks deleted more than the restore window ago, under the real
/// query filters, never touches a track inside the window, is idempotent, and keeps going after one failure.
/// </summary>
[Collection("Database")]
public class DeletedCatalogPurgeJobTests(DatabaseFixture fixture)
{
    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(now, TimeSpan.Zero);
    }

    private static readonly DateTime Now = new(2026, 12, 31, 4, 30, 0, DateTimeKind.Utc);

    /// <summary>A deleted track with an original, deleted <paramref name="daysAgo"/> days before <see cref="Now"/>.</summary>
    private async Task<Track> DeletedTrackAsync(int daysAgo)
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (Release release, _) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        Track track = new(release.Id, artist.Id, "Deleted", CatalogSeed.Unique("track"), null);
        track.AttachOriginal($"audio/original/{track.Id:N}/{Guid.NewGuid():N}.wav", "audio/wav", 1000, false, Now.AddDays(-60));
        track.Delete(Now.AddDays(-daysAgo));
        await using AppDbContext db = fixture.CreateDbContext();
        db.Tracks.Add(track);
        await db.SaveChangesAsync();
        return track;
    }

    private async Task RunAsync(IAudioStorage audio, ListLogger<DeletedCatalogPurgeJob>? logger = null)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        await new DeletedCatalogPurgeJob(db, audio, Options.Create(new CatalogDeleteOptions()), new FixedClock(Now),
            logger ?? new ListLogger<DeletedCatalogPurgeJob>()).RunAsync();
    }

    private async Task<Track> ReloadAsync(Guid id)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.Tracks.IgnoreQueryFilters().SingleAsync(t => t.Id == id);
    }

    [Fact]
    public async Task PurgesOnlyTracksPastTheWindow_AndASecondRunChangesNothing()
    {
        Track old = await DeletedTrackAsync(daysAgo: 31);
        Track recent = await DeletedTrackAsync(daysAgo: 29);
        string oldKey = old.OriginalObjectKey!;
        string recentKey = recent.OriginalObjectKey!;
        IAudioStorage audio = Substitute.For<IAudioStorage>();
        ListLogger<DeletedCatalogPurgeJob> logger = new();

        await RunAsync(audio, logger);

        await audio.Received(1).DeleteAsync(oldKey, Arg.Any<CancellationToken>());
        await audio.DidNotReceive().DeleteAsync(recentKey, Arg.Any<CancellationToken>());
        Track purged = await ReloadAsync(old.Id);
        purged.OriginalObjectKey.Should().BeNull();
        purged.OriginalBytes.Should().BeNull();
        purged.StoragePurgedAt.Should().Be(Now);
        purged.DeletedAt.Should().NotBeNull("rows are never hard-deleted");
        (await ReloadAsync(recent.Id)).OriginalObjectKey.Should().Be(recentKey);
        logger.Messages(LogLevel.Information).Should().ContainSingle(m => m.Contains("DeletedCatalogPurgeJob checked"));
        logger.Messages(LogLevel.Information).Concat(logger.Messages(LogLevel.Warning)).Should().NotContain(m => m.Contains("audio/original"));

        audio.ClearReceivedCalls();
        await RunAsync(audio);
        await audio.DidNotReceive().DeleteAsync(oldKey, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OneFailure_IsLogged_AndTheOtherTracksAreStillPurged()
    {
        Track failing = await DeletedTrackAsync(daysAgo: 40);
        Track fine = await DeletedTrackAsync(daysAgo: 35);
        IAudioStorage audio = Substitute.For<IAudioStorage>();
        audio.DeleteAsync(failing.OriginalObjectKey!, Arg.Any<CancellationToken>()).ThrowsAsync(new AmazonS3Exception("boom"));
        ListLogger<DeletedCatalogPurgeJob> logger = new();

        await RunAsync(audio, logger);

        (await ReloadAsync(failing.Id)).OriginalObjectKey.Should().NotBeNull("its object may still exist");
        (await ReloadAsync(fine.Id)).OriginalObjectKey.Should().BeNull();
        logger.Messages(LogLevel.Warning).Should().ContainSingle(m => m.Contains(failing.Id.ToString()));
    }

    [Fact]
    public async Task APurgedTracksKey_IsNoLongerReferenced_ByTheOrphanSweep()
    {
        Track old = await DeletedTrackAsync(daysAgo: 45);
        string key = old.OriginalObjectKey!;
        IR2Service r2 = new R2Service(Substitute.For<IAmazonS3>(), Options.Create(new R2Options { BucketName = "b", PublicUrl = "https://media.example.com" }));
        await using (AppDbContext before = fixture.CreateDbContext())
            (await new StoredObjectReferenceReader(before, r2).ReadAsync(default)).IsReferenced(key).Should().BeTrue();

        await RunAsync(Substitute.For<IAudioStorage>());

        await using AppDbContext after = fixture.CreateDbContext();
        (await new StoredObjectReferenceReader(after, r2).ReadAsync(default)).IsReferenced(key).Should().BeFalse();
    }
}
