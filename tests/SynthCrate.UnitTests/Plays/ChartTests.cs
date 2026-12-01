using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.Application.Charts;
using SynthCrate.Application.Plays;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Charts;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Plays;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Plays;

/// <summary>Risk-areas P4.6–P4.7: chart computation and versioning, chart reads, creator stats and staff picks.</summary>
public class ChartTests
{
    // Wednesday; the week runs Monday 2026-11-23 to Sunday 2026-11-29.
    private static readonly DateTime Now = new(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Week = new(2026, 11, 23);
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly ChartOptions _options = new();

    private ChartComputer Computer() => new(_db, Options.Create(_options), new MutableTimeProvider(Now));

    private async Task PlaysAsync(Track track, int listeners, int playsEach = 1, DateTime? at = null)
    {
        DateTime when = at ?? Now;
        for (int l = 0; l < listeners; l++)
        {
            Guid user = Guid.NewGuid();
            for (int p = 0; p < playsEach; p++)
            {
                PlayEvent play = PlaySeed.Play(track.Id, when.AddMinutes(l * 10 + p), user: user);
                play.Process(null, when);
                _db.PlayEvents.Add(play);
            }
        }
        await _db.SaveChangesAsync();
    }

    private async Task<List<ChartSnapshotEntry>> CurrentEntriesAsync(ChartType type, Guid? genreId = null)
    {
        ChartSnapshot snapshot = await _db.ChartSnapshots.SingleAsync(s => s.ChartType == type && s.GenreId == genreId && s.IsCurrent);
        return await _db.ChartSnapshotEntries.Where(e => e.SnapshotId == snapshot.Id).OrderBy(e => e.Rank).ToListAsync();
    }

    [Fact]
    public void WeekStart_IsMonday()
    {
        ChartComputer.WeekStart(new DateOnly(2026, 11, 29)).Should().Be(Week);
        ChartComputer.WeekStart(Week).Should().Be(Week);
        Computer().CurrentWeekStart().Should().Be(Week);
    }

    [Fact]
    public async Task Ranks_ByDistinctListeners_ThenPlays()
    {
        Track a = await PlaySeed.VisibleTrackAsync(_db, Now);
        Track b = await PlaySeed.VisibleTrackAsync(_db, Now);
        Track c = await PlaySeed.VisibleTrackAsync(_db, Now);
        await PlaysAsync(a, listeners: 3);
        await PlaysAsync(b, listeners: 2, playsEach: 3);
        await PlaysAsync(c, listeners: 2);

        await Computer().ComputeAsync(Week, default);

        List<ChartSnapshotEntry> entries = await CurrentEntriesAsync(ChartType.OverallTop100);
        entries.Select(e => e.TrackId).Should().Equal(a.Id, b.Id, c.Id);
        entries[0].Score.Should().Be(3);
        entries[1].ChartEligiblePlays.Should().Be(6);
    }

    [Fact]
    public async Task ExcludedPlays_AndHiddenTracks_StayOffTheChart()
    {
        Track a = await PlaySeed.VisibleTrackAsync(_db, Now);
        Track hidden = await PlaySeed.VisibleTrackAsync(_db, Now);
        await PlaysAsync(hidden, listeners: 5);
        PlayEvent bot = PlaySeed.Play(a.Id, Now, ua: UaClass.KnownBot, reason: PlayExclusionReason.BotUserAgent);
        bot.Process(null, Now);
        PlayEvent anonymous = PlaySeed.Play(a.Id, Now, reason: PlayExclusionReason.AnonymousNotCounted);
        anonymous.Process(null, Now);
        _db.PlayEvents.AddRange(bot, anonymous);
        hidden.Hide("x", Now);
        await _db.SaveChangesAsync();

        await Computer().ComputeAsync(Week, default);

        (await CurrentEntriesAsync(ChartType.OverallTop100)).Should().BeEmpty();
    }

    [Fact]
    public async Task Recomputing_WritesVersionNPlusOne_AndSupersedesTheCurrentSnapshot()
    {
        Track a = await PlaySeed.VisibleTrackAsync(_db, Now);
        await PlaysAsync(a, listeners: 1);

        await Computer().ComputeAsync(Week, default);
        await Computer().ComputeAsync(Week, default);

        List<ChartSnapshot> overall = await _db.ChartSnapshots.Where(s => s.ChartType == ChartType.OverallTop100).OrderBy(s => s.Version).ToListAsync();
        overall.Select(s => s.Version).Should().Equal(1, 2);
        overall.Select(s => s.IsCurrent).Should().Equal(false, true);
        overall.Should().OnlyContain(s => s.PeriodStart == Week && s.PeriodEnd == Week.AddDays(6));
    }

    [Fact]
    public async Task PreviousRank_ComesFromLastWeek()
    {
        Track a = await PlaySeed.VisibleTrackAsync(_db, Now.AddDays(-14));
        Track b = await PlaySeed.VisibleTrackAsync(_db, Now.AddDays(-14));
        await PlaysAsync(a, listeners: 2, at: Now.AddDays(-7));
        await PlaysAsync(b, listeners: 1, at: Now.AddDays(-7));
        await PlaysAsync(b, listeners: 3);
        await PlaysAsync(a, listeners: 1);

        await Computer().ComputeAsync(Week.AddDays(-7), default);
        await Computer().ComputeAsync(Week, default);

        List<ChartSnapshotEntry> entries = await CurrentEntriesAsync(ChartType.OverallTop100);
        entries.Select(e => (e.TrackId, e.Rank, e.PreviousRank)).Should().Equal((b.Id, 1, 2), (a.Id, 2, 1));
    }

    [Fact]
    public async Task GenreAndHypeCharts_AreFiltered()
    {
        Guid genre = Guid.NewGuid();
        Track inGenre = await PlaySeed.VisibleTrackAsync(_db, Now, genreId: genre); // Standard tier, few plays: emerging
        Track established = await PlaySeed.VisibleTrackAsync(_db, Now);
        await PlaysAsync(inGenre, listeners: 1);
        await PlaysAsync(established, listeners: 2);
        Track newTierVeteran = await PlaySeed.VisibleTrackAsync(_db, Now);
        await PlaysAsync(newTierVeteran, listeners: 3);
        _db.TrackPlayDailyAggregates.AddRange(
            new TrackPlayDailyAggregate(established.Id, new DateOnly(2026, 1, 1), 5000, 5000, 4000),
            new TrackPlayDailyAggregate(newTierVeteran.Id, new DateOnly(2026, 1, 1), 5000, 5000, 4000));
        // Over the play cap and no longer on the New tier: not emerging. Over the cap but still New: emerging.
        (await _db.Artists.SingleAsync(a => a.Id == established.ArtistId)).SetUploadTrustTier(UploadTrustTier.Standard, Now);
        (await _db.Artists.SingleAsync(a => a.Id == inGenre.ArtistId)).SetUploadTrustTier(UploadTrustTier.Standard, Now);
        await _db.SaveChangesAsync();

        await Computer().ComputeAsync(Week, default);

        (await CurrentEntriesAsync(ChartType.GenreTop100, genre)).Select(e => e.TrackId).Should().Equal(inGenre.Id);
        (await CurrentEntriesAsync(ChartType.Hype)).Select(e => e.TrackId).Should().Equal(newTierVeteran.Id, inGenre.Id);
        (await CurrentEntriesAsync(ChartType.OverallTop100)).Should().HaveCount(3);
    }

    [Fact]
    public async Task RebuildForTrack_RecomputesThePeriodWithoutIt()
    {
        Track a = await PlaySeed.VisibleTrackAsync(_db, Now);
        Track b = await PlaySeed.VisibleTrackAsync(_db, Now);
        await PlaysAsync(a, listeners: 2);
        await PlaysAsync(b, listeners: 1);
        await Computer().ComputeAsync(Week, default);

        a.Hide("taken down", Now);
        await _db.SaveChangesAsync();
        int written = await Computer().RebuildForTrackAsync(a.Id, default);

        written.Should().BeGreaterThan(0);
        List<ChartSnapshotEntry> entries = await CurrentEntriesAsync(ChartType.OverallTop100);
        entries.Select(e => (e.TrackId, e.Rank)).Should().Equal((b.Id, 1));
    }

    [Fact]
    public async Task RecomputingAnOlderWeek_KeepsTheNewerLiveChartCurrent()
    {
        Track lastWeek = await PlaySeed.VisibleTrackAsync(_db, Now.AddDays(-14));
        Track thisWeek = await PlaySeed.VisibleTrackAsync(_db, Now.AddDays(-14));
        await PlaysAsync(lastWeek, listeners: 2, at: Now.AddDays(-7));
        await PlaysAsync(thisWeek, listeners: 1);
        await Computer().ComputeAsync(Week.AddDays(-7), default);
        await Computer().ComputeAsync(Week, default);

        await Computer().ComputeAsync(Week.AddDays(-7), default);

        ChartSnapshot live = await _db.ChartSnapshots.SingleAsync(s => s.ChartType == ChartType.OverallTop100 && s.IsCurrent);
        live.PeriodStart.Should().Be(Week);
        List<ChartSnapshot> older = await _db.ChartSnapshots
            .Where(s => s.ChartType == ChartType.OverallTop100 && s.PeriodStart == Week.AddDays(-7)).OrderBy(s => s.Version).ToListAsync();
        older.Select(s => (s.Version, s.IsCurrent)).Should().Equal((1, false), (2, false));
    }

    [Fact]
    public async Task RebuildForATrackOnAnOlderGenreChart_LeavesTheLiveOverallChartInPlace_AndEmptiesTheGenreChart()
    {
        Guid genre = Guid.NewGuid();
        Track inGenre = await PlaySeed.VisibleTrackAsync(_db, Now.AddDays(-14), genreId: genre);
        Track other = await PlaySeed.VisibleTrackAsync(_db, Now.AddDays(-14));
        await PlaysAsync(inGenre, listeners: 1, at: Now.AddDays(-7));
        await PlaysAsync(other, listeners: 1);
        await Computer().ComputeAsync(Week.AddDays(-7), default);
        await Computer().ComputeAsync(Week, default); // the genre had no plays this week: its live chart is last week's

        inGenre.TakeDown(Guid.NewGuid(), Now);
        await _db.SaveChangesAsync();
        await Computer().RebuildForTrackAsync(inGenre.Id, default);

        ChartSnapshot overall = await _db.ChartSnapshots.SingleAsync(s => s.ChartType == ChartType.OverallTop100 && s.IsCurrent);
        overall.PeriodStart.Should().Be(Week);
        (await CurrentEntriesAsync(ChartType.OverallTop100)).Select(e => e.TrackId).Should().Equal(other.Id);
        (await CurrentEntriesAsync(ChartType.GenreTop100, genre)).Should().BeEmpty();
    }

    [Fact]
    public async Task RebuildAfterARestore_PutsTheTrackBackOnTheLiveChart()
    {
        Track a = await PlaySeed.VisibleTrackAsync(_db, Now);
        Track b = await PlaySeed.VisibleTrackAsync(_db, Now);
        await PlaysAsync(a, listeners: 2);
        await PlaysAsync(b, listeners: 1);
        await Computer().ComputeAsync(Week, default);
        a.TakeDown(Guid.NewGuid(), Now);
        await _db.SaveChangesAsync();
        await Computer().RebuildForTrackAsync(a.Id, default);

        a.Restore(Now);
        await _db.SaveChangesAsync();
        await Computer().RebuildForTrackAsync(a.Id, default);

        (await CurrentEntriesAsync(ChartType.OverallTop100)).Select(e => (e.TrackId, e.Rank)).Should().Equal((a.Id, 1), (b.Id, 2));
    }

    [Fact]
    public void LiveWeek_IsTheWeekInProgress_OrOnMondaysTheWeekJustEnded()
    {
        Computer().LiveWeekStart().Should().Be(Week);
        new ChartComputer(_db, Options.Create(_options), new MutableTimeProvider(new DateTime(2026, 11, 30, 3, 15, 0, DateTimeKind.Utc)))
            .LiveWeekStart().Should().Be(Week);
    }

    [Fact]
    public async Task ChartRead_EachRowCarriesItsReleasesCover()
    {
        Track withCover = await PlaySeed.VisibleTrackAsync(_db, Now);
        Track without = await PlaySeed.VisibleTrackAsync(_db, Now);
        Release release = await _db.Releases.SingleAsync(r => r.Id == withCover.ReleaseId);
        release.SetCover("images/releases/r/cover/c.jpg", Now);
        await PlaysAsync(withCover, listeners: 2);
        await PlaysAsync(without, listeners: 1);
        await Computer().ComputeAsync(Week, default);
        IR2Service r2 = Substitute.For<IR2Service>();
        r2.GetPublicUrl("images/releases/r/cover/c.jpg").Returns("https://cdn/images/releases/r/cover/c.jpg");

        ChartResponse chart = await new GetChartHandler(_db, r2).Handle(new GetChartQuery(ChartType.OverallTop100, null, null), default);

        chart.Entries.Select(e => (e.Track.Id, e.Track.CoverUrl)).Should().Equal(
            (withCover.Id, "https://cdn/images/releases/r/cover/c.jpg"), (without.Id, (string?)null));
    }

    [Fact]
    public async Task ChartRead_FiltersVisibilityOnRead_AndPagesByRank()
    {
        Track a = await PlaySeed.VisibleTrackAsync(_db, Now);
        Track b = await PlaySeed.VisibleTrackAsync(_db, Now);
        Track c = await PlaySeed.VisibleTrackAsync(_db, Now);
        await PlaysAsync(a, listeners: 3);
        await PlaysAsync(b, listeners: 2);
        await PlaysAsync(c, listeners: 1);
        await Computer().ComputeAsync(Week, default);

        GetChartHandler sut = new(_db, Substitute.For<IR2Service>());
        ChartResponse page1 = await sut.Handle(new GetChartQuery(ChartType.OverallTop100, null, null, 2), default);
        page1.Entries.Select(e => e.Track.Id).Should().Equal(a.Id, b.Id);
        page1.NextCursor.Should().Be(2);
        page1.Version.Should().Be(1);
        page1.PeriodStart.Should().Be(Week);
        ChartResponse page2 = await sut.Handle(new GetChartQuery(ChartType.OverallTop100, null, 2, 2), default);
        page2.Entries.Select(e => e.Track.Id).Should().Equal(c.Id);
        page2.NextCursor.Should().BeNull();

        b.Hide("x", Now);
        await _db.SaveChangesAsync();
        ChartResponse afterHide = await sut.Handle(new GetChartQuery(ChartType.OverallTop100, null, null, 50), default);
        afterHide.Entries.Select(e => e.Track.Id).Should().Equal(a.Id, c.Id);
        afterHide.Entries[0].Track.CreatorName.Should().Be("Ada Synth");
    }

    [Fact]
    public async Task ChartRead_WithNoSnapshot_IsEmpty_AndAnUnknownGenreIs404()
    {
        ChartResponse empty = await new GetChartHandler(_db, Substitute.For<IR2Service>()).Handle(new GetChartQuery(ChartType.Hype, null, null), default);
        empty.Entries.Should().BeEmpty();
        empty.Version.Should().BeNull();

        await new GetChartHandler(_db, Substitute.For<IR2Service>()).Invoking(h => h.Handle(new GetChartQuery(ChartType.GenreTop100, "nope", null), default))
            .Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task CreatorStats_UseCoarseCategories_AndAnotherCreatorGets404()
    {
        FakeCurrentUser owner = FakeCurrentUser.Artist();
        Track track = await PlaySeed.VisibleTrackAsync(_db, Now, creatorUserId: owner.UserId);
        DateOnly day = DateOnly.FromDateTime(Now);
        _db.TrackPlayDailyAggregates.Add(new TrackPlayDailyAggregate(track.Id, day, 10, 7, 5));
        _db.PlayExclusionDailyAggregates.AddRange(
            new PlayExclusionDailyAggregate(track.Id, day, PlayExclusionReason.BotUserAgent, 4),
            new PlayExclusionDailyAggregate(track.Id, day, PlayExclusionReason.VelocityIpRange, 2),
            new PlayExclusionDailyAggregate(track.Id, day, PlayExclusionReason.SelfPlay, 1),
            new PlayExclusionDailyAggregate(track.Id, day, PlayExclusionReason.AnonymousNotCounted, 3));
        await _db.SaveChangesAsync();

        TrackStatsResponse stats = await new GetTrackStatsHandler(_db, owner).Handle(new GetTrackStatsQuery(track.Id), default);
        stats.QualifiedPlays.Should().Be(10);
        stats.ChartEligiblePlays.Should().Be(7);
        stats.FilteredAsAutomated.Should().Be(6);
        stats.OwnPlays.Should().Be(1);
        stats.NotCountedTowardCharts.Should().Be(3);
        stats.FirstDay.Should().Be(day);

        await new GetTrackStatsHandler(_db, FakeCurrentUser.Artist()).Invoking(h => h.Handle(new GetTrackStatsQuery(track.Id), default))
            .Should().ThrowAsync<NotFoundException>();

        TrackPlayExclusionsResponse admin = await new GetTrackPlayExclusionsHandler(_db).Handle(new GetTrackPlayExclusionsQuery(track.Id), default);
        admin.Exclusions.Select(e => e.Reason).Should().Equal("BotUserAgent", "AnonymousNotCounted", "VelocityIpRange", "SelfPlay");
    }

    [Fact]
    public async Task StaffPicks_AddOnlyVisibleTracks_RejectDuplicates_AndShowInTheChart()
    {
        FakeCurrentUser admin = FakeCurrentUser.Admin();
        Track a = await PlaySeed.VisibleTrackAsync(_db, Now, slug: "alpha");
        Track hidden = await PlaySeed.VisibleTrackAsync(_db, Now, slug: "hidden");
        hidden.Hide("x", Now);
        await _db.SaveChangesAsync();
        AddStaffPickHandler add = new(_db, admin, new MutableTimeProvider(Now), Substitute.For<IR2Service>());

        StaffPickResponse pick = await add.Handle(new AddStaffPickCommand("alpha"), default);
        pick.SortOrder.Should().Be(1);
        await add.Invoking(h => h.Handle(new AddStaffPickCommand("alpha"), default)).Should().ThrowAsync<ConflictException>();
        await add.Invoking(h => h.Handle(new AddStaffPickCommand("hidden"), default)).Should().ThrowAsync<NotFoundException>();

        ChartResponse chart = await new GetChartHandler(_db, Substitute.For<IR2Service>()).Handle(new GetChartQuery(ChartType.StaffPicks, null, null), default);
        chart.Entries.Select(e => e.Track.Id).Should().Equal(a.Id);

        await new RemoveStaffPickHandler(_db).Handle(new RemoveStaffPickCommand(pick.Id), default);
        (await new GetStaffPicksHandler(_db, Substitute.For<IR2Service>()).Handle(new GetStaffPicksQuery(), default)).Should().BeEmpty();
    }
}
