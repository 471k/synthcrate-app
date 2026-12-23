using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using StackExchange.Redis;
using SynthCrate.Application.Previews;
using SynthCrate.Application.Uploads;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Jobs;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.Infrastructure.Services.Previews;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>Marks kept in a dictionary against a clock the test moves; <see cref="Now"/> decides what has expired.</summary>
internal sealed class FakeBackfillMarks : IPreviewBackfillMarks
{
    private readonly Dictionary<Guid, DateTime> _expiry = [];

    public DateTime Now { get; set; } = new(2026, 12, 23, 3, 50, 0, DateTimeKind.Utc);

    public Task<IReadOnlySet<Guid>> FindRecentAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<Guid>>(ids.Where(id => _expiry.TryGetValue(id, out DateTime until) && until > Now).ToHashSet());

    public Task MarkAsync(IReadOnlyCollection<Guid> ids, TimeSpan ttl, CancellationToken ct)
    {
        foreach (Guid id in ids) _expiry[id] = Now + ttl;
        return Task.CompletedTask;
    }
}

/// <summary>
/// PD154 on the real database: which tracks the daily sweep picks, in which order, and that a mark, a takedown in between
/// and the batch size are respected. The database is shared with other tests, so each test first marks every track that is
/// already there as tried: the sweep then sees only the test's own rows.
/// </summary>
[Collection("Database")]
public class PreviewBackfillJobTests(DatabaseFixture fixture)
{
    private static readonly DateTime Day = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly FakeBackfillMarks _marks = new();
    private readonly ListLogger<PreviewBackfillJob> _logger = new();

    private async Task HideOtherTestsTracksAsync()
    {
        await using AppDbContext db = fixture.CreateDbContext();
        List<Guid> others = await db.Tracks.IgnoreQueryFilters().Select(t => t.Id).ToListAsync();
        await _marks.MarkAsync(others, TimeSpan.FromDays(3650), default);
    }

    /// <summary>A track with an original and no preview, on a published release: eligible unless <paramref name="change"/> says otherwise.</summary>
    private async Task<Guid> SeedAsync(DateTime? publishedAt, Action<Track>? change = null)
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track seeded) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishTrack: publishedAt is not null);
        await using AppDbContext db = fixture.CreateDbContext();
        Track track = await db.Tracks.Include(t => t.Release).SingleAsync(t => t.Id == seeded.Id);
        Set(track, nameof(Track.OriginalObjectKey), $"audio/original/{track.Id:N}/x.wav");
        Set(track, nameof(Track.PublishedAt), publishedAt);
        change?.Invoke(track);
        await db.SaveChangesAsync();
        return track.Id;
    }

    private static void Set(Track track, string property, object? value) => typeof(Track).GetProperty(property)!.SetValue(track, value);

    /// <summary>One run; returns the ids it queued, in order (empty when it queued nothing).</summary>
    private async Task<Guid[]> SweepAsync(int batchSize = 25)
    {
        IAudioStorage audio = Substitute.For<IAudioStorage>();
        audio.IsConfigured.Returns(true);
        IPreviewRenderer renderer = Substitute.For<IPreviewRenderer>();
        renderer.IsAvailableAsync(Arg.Any<CancellationToken>()).Returns(true);
        List<Guid[]> queued = [];
        IJobScheduler jobs = Substitute.For<IJobScheduler>();
        jobs.EnqueuePreviewSync(Arg.Do<Guid[]>(queued.Add));
        await using AppDbContext db = fixture.CreateDbContext();
        await new PreviewBackfillJob(db, audio, renderer, _marks, jobs,
            Options.Create(new PreviewOptions { BackfillBatchSize = batchSize }), _logger).RunAsync();
        queued.Count.Should().BeLessThanOrEqualTo(1, "a run queues one batch");
        return queued.SingleOrDefault() ?? [];
    }

    [Fact]
    public async Task PicksOnlyTracksThatMayBeHeardAndLackAPreview_NewestPublishedFirst_NeverPublishedLast()
    {
        await HideOtherTestsTracksAsync();
        DateTime now = DateTime.UtcNow;
        Guid older = await SeedAsync(Day);
        Guid processed = await SeedAsync(null);
        Guid newest = await SeedAsync(Day.AddDays(2));
        Guid middle = await SeedAsync(Day.AddDays(1));

        // One row per reason to leave a track out, each published later than the eligible ones.
        DateTime late = Day.AddDays(9);
        await SeedAsync(late, t => Set(t, nameof(Track.Status), Domain.Enums.TrackStatus.Uploaded));
        await SeedAsync(late, t => Set(t, nameof(Track.Status), Domain.Enums.TrackStatus.Processing));
        await SeedAsync(late, t => Set(t, nameof(Track.Status), Domain.Enums.TrackStatus.Failed));
        await SeedAsync(late, t => t.Hide("moderation", now));
        await SeedAsync(late, t => t.TakeDown(Guid.NewGuid(), now));
        await SeedAsync(late, t => t.Delete(now));
        await SeedAsync(late, t => Set(t, nameof(Track.OriginalObjectKey), null));
        await SeedAsync(late, t => t.AttachPreview(AudioKeys.Preview(t.Id), 3, 0, 1000, 128, now));
        await SeedAsync(late, t => t.Release.Hide("moderation", now));
        await SeedAsync(late, t => t.Release.TakeDown(Guid.NewGuid(), now));
        await SeedAsync(late, t => t.Release.Delete(now));

        Guid[] queued = await SweepAsync();

        queued.Should().Equal(newest, middle, older, processed);
    }

    [Fact]
    public async Task StopsAtTheBatchSize_AndTheNextRunTakesTheNextOnes()
    {
        await HideOtherTestsTracksAsync();
        List<Guid> newestFirst = [];
        for (int i = 0; i < 5; i++) newestFirst.Add(await SeedAsync(Day.AddDays(-i)));

        (await SweepAsync(batchSize: 2)).Should().Equal(newestFirst[0], newestFirst[1]);
        // Nothing was rendered in between, so the first two are still without a preview: their marks move the sweep on.
        (await SweepAsync(batchSize: 2)).Should().Equal(newestFirst[2], newestFirst[3]);
        (await SweepAsync(batchSize: 2)).Should().Equal(newestFirst[4]);
        (await SweepAsync(batchSize: 2)).Should().BeEmpty();
    }

    [Fact]
    public async Task AMarkedTrackIsSkipped_AndComesBackWhenItsMarkExpires()
    {
        await HideOtherTestsTracksAsync();
        Guid track = await SeedAsync(Day);

        (await SweepAsync()).Should().Equal(track);
        _marks.Now += TimeSpan.FromHours(167);
        (await SweepAsync()).Should().BeEmpty("the default retry is 168 hours");
        _marks.Now += TimeSpan.FromHours(2);
        (await SweepAsync()).Should().Equal(track);
    }

    [Fact]
    public async Task ATrackTakenDownAfterItWasPicked_GetsNoRender()
    {
        await HideOtherTestsTracksAsync();
        Guid kept = await SeedAsync(Day);
        Guid takenDown = await SeedAsync(Day.AddDays(1));
        Guid[] queued = await SweepAsync();
        queued.Should().Equal(takenDown, kept);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track track = await db.Tracks.SingleAsync(t => t.Id == takenDown);
            track.TakeDown(Guid.NewGuid(), DateTime.UtcNow);
            await db.SaveChangesAsync();
        }

        IJobScheduler jobs = Substitute.For<IJobScheduler>();
        await using (AppDbContext db = fixture.CreateDbContext())
            await new PreviewSyncJob(db, new InMemoryAudioStorage(), jobs, Options.Create(new PreviewOptions()), TimeProvider.System,
                new ListLogger<PreviewSyncJob>()).RunAsync(queued);

        jobs.Received(1).EnqueuePreviewRender(kept);
        jobs.DidNotReceive().EnqueuePreviewRender(takenDown);
    }

    [Fact]
    public async Task TheLogLine_HasCountsOnly()
    {
        await HideOtherTestsTracksAsync();
        Guid first = await SeedAsync(Day.AddDays(1));
        Guid second = await SeedAsync(Day);

        await SweepAsync(batchSize: 1);

        string line = _logger.Entries.Should().ContainSingle().Which.Message;
        line.Should().Be("PreviewBackfillJob checked 1 track(s) without a preview: 0 skipped (tried recently), 1 queued");
        line.Should().NotContain("audio/").And.NotContain(first.ToString()).And.NotContain(second.ToString());
    }
}

/// <summary><see cref="RedisPreviewBackfillMarks"/> against a real Redis: the key, the value and the expiry.</summary>
public sealed class RedisPreviewBackfillMarksIntegrationTests(RedisContainerFixture fixture) : IClassFixture<RedisContainerFixture>
{
    private readonly RedisPreviewBackfillMarks _marks = new(fixture.Redis);

    [Fact]
    public async Task Mark_IsFoundForThatTrackOnly_UnderItsOwnExpiringKey()
    {
        Guid marked = Guid.NewGuid(), other = Guid.NewGuid();

        await _marks.MarkAsync([marked], TimeSpan.FromHours(168), CancellationToken.None);

        (await _marks.FindRecentAsync([other, marked], CancellationToken.None)).Should().BeEquivalentTo([marked]);
        IDatabase db = fixture.Redis.GetDatabase();
        (await db.StringGetAsync($"preview:backfill:{marked:N}")).ToString().Should().Be("1");
        (await db.KeyTimeToLiveAsync($"preview:backfill:{marked:N}")).Should().BeCloseTo(TimeSpan.FromHours(168), TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task AnExpiredMark_IsGone_AndNoIdsAskNothing()
    {
        Guid id = Guid.NewGuid();
        await _marks.MarkAsync([id], TimeSpan.FromHours(168), CancellationToken.None);

        // Redis drops the key when its time is up; ending it now is the same thing without the wait.
        await fixture.Redis.GetDatabase().KeyExpireAsync($"preview:backfill:{id:N}", TimeSpan.Zero);

        (await _marks.FindRecentAsync([id], CancellationToken.None)).Should().BeEmpty();
        (await _marks.FindRecentAsync([], CancellationToken.None)).Should().BeEmpty();
    }
}
