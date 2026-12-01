using Amazon.S3;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Catalog.Covers;
using SynthCrate.Application.Catalog.Delete;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Jobs;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// D19 P2 (DL3): the purge job removes the audio of tracks deleted more than the restore window ago, under the real
/// query filters, never touches a track inside the window, is idempotent, and keeps going after one failure. Since D22
/// it does the same for the covers of deleted releases (public bucket, release's own prefix only), and a restore after
/// that brings the release back without a cover.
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

    /// <summary>A deleted release (no tracks) with a cover key, deleted <paramref name="daysAgo"/> days before <see cref="Now"/>.</summary>
    private async Task<Release> DeletedReleaseWithCoverAsync(int daysAgo, string? key = null)
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Release release = new(artist.Id, "Deleted release", CatalogSeed.Unique("release"));
        release.SetCover(key ?? ReleaseCoverKeys.Final(release.Id, "jpg"), Now.AddDays(-60));
        release.Delete(Now.AddDays(-daysAgo));
        await using AppDbContext db = fixture.CreateDbContext();
        db.Releases.Add(release);
        await db.SaveChangesAsync();
        return release;
    }

    private async Task RunAsync(IAudioStorage audio, ListLogger<DeletedCatalogPurgeJob>? logger = null, IR2Service? images = null)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        await new DeletedCatalogPurgeJob(db, audio, images ?? new InMemoryR2Service(rejectAudioKeys: true),
            Options.Create(new CatalogDeleteOptions()), new FixedClock(Now),
            logger ?? new ListLogger<DeletedCatalogPurgeJob>()).RunAsync();
    }

    private async Task<Release> ReloadReleaseAsync(Guid id)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.Releases.IgnoreQueryFilters().SingleAsync(r => r.Id == id);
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

    [Fact]
    public async Task PurgesOnlyCoversOfReleasesPastTheWindow_AndASecondRunChangesNothing()
    {
        Release old = await DeletedReleaseWithCoverAsync(daysAgo: 31);
        Release recent = await DeletedReleaseWithCoverAsync(daysAgo: 29);
        string oldKey = old.CoverObjectKey!;
        string recentKey = recent.CoverObjectKey!;
        InMemoryR2Service images = new(rejectAudioKeys: true);
        images.Put(oldKey, [1, 2, 3]);
        images.Put(recentKey, [1, 2, 3]);
        ListLogger<DeletedCatalogPurgeJob> logger = new();

        await RunAsync(Substitute.For<IAudioStorage>(), logger, images);

        images.Exists(oldKey).Should().BeFalse();
        images.Exists(recentKey).Should().BeTrue("a release inside the window keeps its cover");
        Release purged = await ReloadReleaseAsync(old.Id);
        purged.CoverObjectKey.Should().BeNull();
        purged.DeletedAt.Should().NotBeNull("rows are never hard-deleted");
        (await ReloadReleaseAsync(recent.Id)).CoverObjectKey.Should().Be(recentKey);
        logger.Messages(LogLevel.Information).Should().ContainSingle(m => m.Contains("covers purged"));
        logger.Messages(LogLevel.Information).Concat(logger.Messages(LogLevel.Warning)).Should().NotContain(m => m.Contains("images/releases"));

        // Idempotent: the cleared key isn't selected again, so nothing is deleted the second time.
        IR2Service spy = Substitute.For<IR2Service>();
        await RunAsync(Substitute.For<IAudioStorage>(), images: spy);
        await spy.DidNotReceive().DeleteAsync(oldKey, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AMissingCoverObject_CountsAsDeleted()
    {
        Release old = await DeletedReleaseWithCoverAsync(daysAgo: 33);

        await RunAsync(Substitute.For<IAudioStorage>(), images: new InMemoryR2Service(rejectAudioKeys: true));

        (await ReloadReleaseAsync(old.Id)).CoverObjectKey.Should().BeNull();
    }

    [Fact]
    public async Task ACoverKeyOutsideTheReleasesPrefix_IsClearedButNotDeleted()
    {
        string foreignKey = ReleaseCoverKeys.Final(Guid.NewGuid(), "jpg");
        Release old = await DeletedReleaseWithCoverAsync(daysAgo: 34, key: foreignKey);
        InMemoryR2Service images = new(rejectAudioKeys: true);
        images.Put(foreignKey, [1]);

        await RunAsync(Substitute.For<IAudioStorage>(), images: images);

        images.Exists(foreignKey).Should().BeTrue("only keys under the release's own prefix are deleted (CV3)");
        (await ReloadReleaseAsync(old.Id)).CoverObjectKey.Should().BeNull();
    }

    [Fact]
    public async Task OneCoverFailure_IsLogged_AndTheOtherCoversAreStillPurged()
    {
        Release failing = await DeletedReleaseWithCoverAsync(daysAgo: 40);
        Release fine = await DeletedReleaseWithCoverAsync(daysAgo: 35);
        IR2Service images = Substitute.For<IR2Service>();
        images.DeleteAsync(failing.CoverObjectKey!, Arg.Any<CancellationToken>()).ThrowsAsync(new AmazonS3Exception("boom"));
        ListLogger<DeletedCatalogPurgeJob> logger = new();

        await RunAsync(Substitute.For<IAudioStorage>(), logger, images);

        (await ReloadReleaseAsync(failing.Id)).CoverObjectKey.Should().NotBeNull("its object may still exist");
        (await ReloadReleaseAsync(fine.Id)).CoverObjectKey.Should().BeNull();
        logger.Messages(LogLevel.Warning).Should().ContainSingle(m => m.Contains(failing.Id.ToString()));
    }

    [Fact]
    public async Task APurgedCoverKey_IsNoLongerReferenced_ByTheOrphanSweep()
    {
        Release old = await DeletedReleaseWithCoverAsync(daysAgo: 45);
        string key = old.CoverObjectKey!;
        IR2Service r2 = new R2Service(Substitute.For<IAmazonS3>(), Options.Create(new R2Options { BucketName = "b", PublicUrl = "https://media.example.com" }));
        await using (AppDbContext before = fixture.CreateDbContext())
            (await new StoredObjectReferenceReader(before, r2).ReadAsync(default)).IsReferenced(key).Should().BeTrue();

        await RunAsync(Substitute.For<IAudioStorage>());

        await using AppDbContext after = fixture.CreateDbContext();
        (await new StoredObjectReferenceReader(after, r2).ReadAsync(default)).IsReferenced(key).Should().BeFalse();
    }

    [Fact]
    public async Task ARestoredRelease_WhoseCoverWasPurged_ComesBackWithoutACover()
    {
        Release old = await DeletedReleaseWithCoverAsync(daysAgo: 50);
        await RunAsync(Substitute.For<IAudioStorage>());

        await using (AppDbContext db = fixture.CreateDbContext())
        {
            CatalogChangeEffects effects = new(db, Substitute.For<IJobScheduler>(), Substitute.For<ICatalogCache>());
            await new RestoreDeletedReleaseHandler(db, new FixedClock(Now), effects)
                .Handle(new RestoreDeletedReleaseCommand(old.Id), default);
        }

        Release restored = await ReloadReleaseAsync(old.Id);
        restored.DeletedAt.Should().BeNull("covers never block a restore (no 409)");
        restored.CoverObjectKey.Should().BeNull();
    }
}
