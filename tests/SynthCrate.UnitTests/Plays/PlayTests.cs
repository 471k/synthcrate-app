using System.Net;
using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.Application.Plays;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Plays;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Plays;

/// <summary>Seeds publicly visible tracks for the play and chart tests.</summary>
internal static class PlaySeed
{
    public static async Task<Track> VisibleTrackAsync(FakeDbContext db, DateTime now, Guid? creatorUserId = null, Guid? genreId = null, string? slug = null)
    {
        Artist artist = new() { UserId = creatorUserId ?? Guid.NewGuid(), FirstName = "Ada", LastName = "Synth", Email = "a@test.local" };
        Release release = new(artist.Id, "R", "r-" + Guid.NewGuid().ToString("N")[..8]);
        Track track = new(release.Id, artist.Id, "Track", slug ?? "t-" + Guid.NewGuid().ToString("N")[..8], genreId);
        track.BeginProcessing(now);
        track.MarkProcessed(now);
        track.WithAttestedProvenance(now);
        track.Publish(now, ProvenanceFakes.KnownVersions);
        release.Publish(now);
        db.Artists.Add(artist);
        db.Releases.Add(release);
        db.Tracks.Add(track);
        await db.SaveChangesAsync();
        return track;
    }

    public static PlayEvent Play(Guid trackId, DateTime receivedAt, Guid? user = null, string device = "dev-1", string ip = "ip-1",
        UaClass ua = UaClass.Browser, PlaySource source = PlaySource.Web, PlayExclusionReason? reason = null) =>
        new(trackId, user, device, ip, 1, ua, source, 60_000, 180_000, receivedAt.AddMinutes(-2), receivedAt, Guid.NewGuid(), reason);
}

public class PlayTokenTests
{
    private static readonly DateTime Now = new(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);
    private static readonly byte[] Key = RandomNumberGenerator.GetBytes(32);
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(2);

    private static PlayTokenClaims Claims() => new(Guid.NewGuid(), Now, "device", Guid.NewGuid(), PlaySource.Embed);

    [Fact]
    public void Verify_ReturnsTheClaims_ForAValidToken()
    {
        PlayTokenClaims claims = Claims();
        PlayTokens.Verify(PlayTokens.Issue(claims, Key), Key, Now.AddMinutes(5), Ttl).Should().Be(claims);
    }

    [Fact]
    public void Verify_RejectsATamperedPayload()
    {
        string token = PlayTokens.Issue(Claims(), Key);
        string other = PlayTokens.Issue(Claims(), Key);
        string forged = other.Split('.')[0] + "." + token.Split('.')[1];
        PlayTokens.Verify(forged, Key, Now, Ttl).Should().BeNull();
    }

    [Fact]
    public void Verify_RejectsAnotherKey_AndGarbage()
    {
        string token = PlayTokens.Issue(Claims(), Key);
        PlayTokens.Verify(token, RandomNumberGenerator.GetBytes(32), Now, Ttl).Should().BeNull();
        PlayTokens.Verify("not-a-token", Key, Now, Ttl).Should().BeNull();
        PlayTokens.Verify("a.b.c", Key, Now, Ttl).Should().BeNull();
    }

    [Fact]
    public void Verify_RejectsExpired_AndFarFutureTokens()
    {
        string token = PlayTokens.Issue(Claims(), Key);
        PlayTokens.Verify(token, Key, Now.Add(Ttl).AddSeconds(1), Ttl).Should().BeNull();
        PlayTokens.Verify(token, Key, Now.AddMinutes(-10), Ttl).Should().BeNull();
    }
}

public class PlayIdentityTests
{
    private static readonly byte[] Pepper = RandomNumberGenerator.GetBytes(32);

    [Fact]
    public void Ipv4_IsTruncatedToA24_BeforeHashing()
    {
        PlayIdentity.TruncatedPrefix(IPAddress.Parse("203.0.113.77")).Should().Be("203.0.113.0/24");
        PlayIdentity.IpPrefixHash(IPAddress.Parse("203.0.113.1"), Pepper)
            .Should().Be(PlayIdentity.IpPrefixHash(IPAddress.Parse("203.0.113.254"), Pepper));
    }

    [Fact]
    public void AddressesInTheSame23_ButDifferent24s_HashDifferently()
    {
        PlayIdentity.IpPrefixHash(IPAddress.Parse("198.51.100.10"), Pepper)
            .Should().NotBe(PlayIdentity.IpPrefixHash(IPAddress.Parse("198.51.101.10"), Pepper));
    }

    [Fact]
    public void Ipv6_IsTruncatedToA48_AndMappedIpv4IsTreatedAsIpv4()
    {
        PlayIdentity.IpPrefixHash(IPAddress.Parse("2001:db8:abcd:1::1"), Pepper)
            .Should().Be(PlayIdentity.IpPrefixHash(IPAddress.Parse("2001:db8:abcd:ffff::9"), Pepper));
        PlayIdentity.IpPrefixHash(IPAddress.Parse("2001:db8:abce::1"), Pepper)
            .Should().NotBe(PlayIdentity.IpPrefixHash(IPAddress.Parse("2001:db8:abcd::1"), Pepper));
        PlayIdentity.TruncatedPrefix(IPAddress.Parse("::ffff:203.0.113.9")).Should().Be("203.0.113.0/24");
    }

    [Fact]
    public void TheHash_NeverContainsTheAddress_AndDependsOnThePepper()
    {
        string hash = PlayIdentity.IpPrefixHash(IPAddress.Parse("203.0.113.77"), Pepper);
        // A lowercase hex digest never contains a dot, so the address check can't match by chance (the old
        // NotContain("203") hit about 1.5% of random peppers).
        hash.Should().MatchRegex("^[0-9a-f]{64}$").And.NotContain("203.0.113");
        PlayIdentity.IpPrefixHash(IPAddress.Parse("203.0.113.77"), RandomNumberGenerator.GetBytes(32)).Should().NotBe(hash);
    }

    [Fact]
    public void TheDeviceCookie_IsIgnoredWhileTheSwitchIsOff()
    {
        string ipHash = PlayIdentity.IpPrefixHash(IPAddress.Parse("203.0.113.77"), Pepper);
        string without = PlayIdentity.DeviceHash(ipHash, UaClass.Browser, Pepper, useDeviceCookie: false, cookieId: null);
        PlayIdentity.DeviceHash(ipHash, UaClass.Browser, Pepper, useDeviceCookie: false, cookieId: "cookie-1").Should().Be(without);
        PlayIdentity.DeviceHash(ipHash, UaClass.Browser, Pepper, useDeviceCookie: true, cookieId: "cookie-1").Should().NotBe(without);
        PlayIdentity.DeviceHash(ipHash, UaClass.Headless, Pepper, useDeviceCookie: false, cookieId: null).Should().NotBe(without);
    }

    [Theory]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0 Safari/537.36", UaClass.Browser)]
    [InlineData("Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 HeadlessChrome/131.0 Safari/537.36", UaClass.Headless)]
    [InlineData("Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)", UaClass.KnownBot)]
    [InlineData("curl/8.5.0", UaClass.KnownBot)]
    [InlineData("python-requests/2.32", UaClass.KnownBot)]
    [InlineData("", UaClass.Unknown)]
    [InlineData("SomethingElse/1.0", UaClass.Unknown)]
    public void Classify_StoresOnlyAClass(string userAgent, UaClass expected) =>
        PlayIdentity.Classify(userAgent).Should().Be(expected);
}

public class PlayIngestionTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly MutableTimeProvider _clock = new(Start);
    private readonly IPlayTokenReplayStore _replay = Substitute.For<IPlayTokenReplayStore>();
    private readonly IPlayClientContext _client = Substitute.For<IPlayClientContext>();
    private readonly ICurrentUser _anonymous = Substitute.For<ICurrentUser>();
    private readonly PlayOptions _options = new()
    {
        IngestionEnabled = true,
        TokenKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        HashPepper = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
    };

    public PlayIngestionTests()
    {
        _client.Describe().Returns(new PlayClient("iphash", "devicehash", UaClass.Browser, 1));
        _replay.TryConsumeAsync(Arg.Any<Guid>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    private StartPlayHandler Starter() => new(_db, _client, Options.Create(_options), _clock);
    private CompletePlayHandler Completer() => new(_db, _client, _replay, _anonymous, Options.Create(_options), _clock);

    private async Task<string> StartAsync(Guid trackId) =>
        (await Starter().Handle(new StartPlayCommand(trackId, PlaySource.Web), default)).PlayToken;

    [Fact]
    public async Task Start_ForAHiddenTrack_Is404_AndWritesNothing()
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Start.UtcDateTime);
        track.Hide("x", Start.UtcDateTime);
        await _db.SaveChangesAsync();

        await Starter().Invoking(s => s.Handle(new StartPlayCommand(track.Id, PlaySource.Web), default))
            .Should().ThrowAsync<NotFoundException>();
        (await _db.PlayEvents.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Start_WritesNothing_AndReturnsAnExpiringToken()
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Start.UtcDateTime);
        StartPlayResponse_Should(await Starter().Handle(new StartPlayCommand(track.Id, PlaySource.Web), default));
        (await _db.PlayEvents.CountAsync()).Should().Be(0);
    }

    private static void StartPlayResponse_Should(SynthCrate.Contracts.Responses.StartPlayResponse response)
    {
        response.PlayToken.Should().Contain(".");
        response.ExpiresAt.Should().Be(Start.UtcDateTime.AddHours(2));
    }

    [Fact]
    public async Task Complete_WritesExactlyOneCountablePlay()
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Start.UtcDateTime);
        string token = await StartAsync(track.Id);
        _clock.Advance(TimeSpan.FromSeconds(60));

        await Completer().Handle(new CompletePlayCommand(token, 45_000, Guid.NewGuid()), default);

        PlayEvent play = await _db.PlayEvents.SingleAsync();
        play.TrackId.Should().Be(track.Id);
        play.ExclusionReason.Should().BeNull();
        play.ListenerUserId.Should().BeNull();
        play.IsAuthenticated.Should().BeFalse();
        play.DeviceHash.Should().Be("devicehash");
        play.IpPrefixHash.Should().Be("iphash");
        play.ProcessedAt.Should().BeNull();
    }

    [Fact]
    public async Task Complete_ClaimingMoreListeningThanTimeElapsed_IsImplausibleTiming()
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Start.UtcDateTime);
        string token = await StartAsync(track.Id);
        _clock.Advance(TimeSpan.FromSeconds(10));

        await Completer().Handle(new CompletePlayCommand(token, 45_000, Guid.NewGuid()), default);

        (await _db.PlayEvents.SingleAsync()).ExclusionReason.Should().Be(PlayExclusionReason.ImplausibleTiming);
    }

    [Fact]
    public async Task Complete_UnderTheListeningThreshold_IsBelowThreshold()
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Start.UtcDateTime);
        string token = await StartAsync(track.Id);
        _clock.Advance(TimeSpan.FromSeconds(60));

        await Completer().Handle(new CompletePlayCommand(token, 10_000, Guid.NewGuid()), default);

        (await _db.PlayEvents.SingleAsync()).ExclusionReason.Should().Be(PlayExclusionReason.BelowThreshold);
    }

    [Fact]
    public async Task AReplay_OfTheSameEvent_WritesNothing_AndOfANewEvent_IsRecordedAsTokenReplay()
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Start.UtcDateTime);
        string token = await StartAsync(track.Id);
        _clock.Advance(TimeSpan.FromSeconds(60));
        _replay.TryConsumeAsync(Arg.Any<Guid>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns(true, false, false);
        Guid eventId = Guid.NewGuid();

        await Completer().Handle(new CompletePlayCommand(token, 45_000, eventId), default);
        await Completer().Handle(new CompletePlayCommand(token, 45_000, eventId), default);
        (await _db.PlayEvents.CountAsync()).Should().Be(1);

        await Completer().Handle(new CompletePlayCommand(token, 45_000, Guid.NewGuid()), default);
        List<PlayEvent> plays = await _db.PlayEvents.ToListAsync();
        plays.Should().HaveCount(2);
        plays.Count(p => p.ExclusionReason == PlayExclusionReason.TokenReplay).Should().Be(1);
    }

    [Fact]
    public async Task AnInvalidToken_Is422_AndWritesNothing()
    {
        await Completer().Invoking(c => c.Handle(new CompletePlayCommand("forged.token", 45_000, Guid.NewGuid()), default))
            .Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(CompletePlayHandler.InvalidTokenMessage);
        (await _db.PlayEvents.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task AnExpiredToken_IsRejected()
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Start.UtcDateTime);
        string token = await StartAsync(track.Id);
        _clock.Advance(TimeSpan.FromHours(3));

        await Completer().Invoking(c => c.Handle(new CompletePlayCommand(token, 45_000, Guid.NewGuid()), default))
            .Should().ThrowAsync<BusinessRuleViolationException>();
    }

    [Fact]
    public async Task WithIngestionOff_BothStepsAre404()
    {
        _options.IngestionEnabled = false;
        await Starter().Invoking(s => s.Handle(new StartPlayCommand(Guid.NewGuid(), PlaySource.Web), default))
            .Should().ThrowAsync<NotFoundException>();
        await Completer().Invoking(c => c.Handle(new CompletePlayCommand("x.y", 1, Guid.NewGuid()), default))
            .Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task WithoutAKeyOrPepper_ItIs503()
    {
        _options.TokenKey = null;
        await Starter().Invoking(s => s.Handle(new StartPlayCommand(Guid.NewGuid(), PlaySource.Web), default))
            .Should().ThrowAsync<ServiceUnavailableException>();

        _options.TokenKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        _client.Describe().Returns((PlayClient?)null);
        await Starter().Invoking(s => s.Handle(new StartPlayCommand(Guid.NewGuid(), PlaySource.Web), default))
            .Should().ThrowAsync<ServiceUnavailableException>();
    }

    [Fact]
    public void Validators_RejectBadInput()
    {
        new CompletePlayValidator().Validate(new CompletePlayCommand("", -1, Guid.Empty)).Errors.Should().HaveCount(3);
        new StartPlayValidator().Validate(new StartPlayCommand(Guid.Empty, (PlaySource)42)).Errors.Should().HaveCount(2);
    }
}

public class PlayFraudSweepTests
{
    private static readonly DateTime Now = new(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly PlayOptions _plays = new();
    private readonly ChartOptions _charts = new() { CountAnonymousPlays = true, CountEmbedPlays = true };

    private PlayFraudSweeper Sut() => new(_db, Options.Create(_plays), Options.Create(_charts), new MutableTimeProvider(Now.AddHours(1)));

    private async Task<List<PlayEvent>> SweepAsync(params PlayEvent[] plays)
    {
        _db.PlayEvents.AddRange(plays);
        await _db.SaveChangesAsync();
        await Sut().SweepAsync(default);
        return await _db.PlayEvents.OrderBy(p => p.ReceivedAt).ToListAsync();
    }

    [Fact]
    public async Task ACleanPlay_IsProcessedWithNoReason()
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Now);
        List<PlayEvent> plays = await SweepAsync(PlaySeed.Play(track.Id, Now, user: Guid.NewGuid()));
        plays.Single().ExclusionReason.Should().BeNull();
        plays.Single().ProcessedAt.Should().NotBeNull();
    }

    [Theory]
    [InlineData(UaClass.KnownBot, PlayExclusionReason.BotUserAgent)]
    [InlineData(UaClass.Headless, PlayExclusionReason.HeadlessClient)]
    public async Task AutomatedClients_AreExcluded(UaClass ua, PlayExclusionReason expected)
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Now);
        (await SweepAsync(PlaySeed.Play(track.Id, Now, ua: ua))).Single().ExclusionReason.Should().Be(expected);
    }

    [Fact]
    public async Task APlayOfAHiddenTrack_IsTrackNotVisible()
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Now);
        track.Hide("x", Now);
        await _db.SaveChangesAsync();
        (await SweepAsync(PlaySeed.Play(track.Id, Now))).Single().ExclusionReason.Should().Be(PlayExclusionReason.TrackNotVisible);
    }

    [Fact]
    public async Task TheCreatorPlayingTheirOwnTrack_IsSelfPlay()
    {
        Guid creator = Guid.NewGuid();
        Track track = await PlaySeed.VisibleTrackAsync(_db, Now, creatorUserId: creator);
        (await SweepAsync(PlaySeed.Play(track.Id, Now, user: creator))).Single().ExclusionReason.Should().Be(PlayExclusionReason.SelfPlay);
    }

    [Fact]
    public async Task ARepeatWithinTheWindow_IsADuplicate_ButAfterTheWindowCounts()
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Now);
        Guid user = Guid.NewGuid();
        List<PlayEvent> plays = await SweepAsync(
            PlaySeed.Play(track.Id, Now, user: user),
            PlaySeed.Play(track.Id, Now.AddMinutes(10), user: user, device: "other-device"),
            PlaySeed.Play(track.Id, Now.AddMinutes(45), user: user));
        plays.Select(p => p.ExclusionReason).Should().Equal(null, PlayExclusionReason.DuplicateWithinWindow, null);
    }

    [Fact]
    public async Task AnonymousRepeats_AreDedupedByDevice()
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Now);
        List<PlayEvent> plays = await SweepAsync(
            PlaySeed.Play(track.Id, Now, device: "a"),
            PlaySeed.Play(track.Id, Now.AddMinutes(5), device: "a"),
            PlaySeed.Play(track.Id, Now.AddMinutes(6), device: "b"));
        plays.Select(p => p.ExclusionReason).Should().Equal(null, PlayExclusionReason.DuplicateWithinWindow, null);
    }

    [Fact]
    public async Task VelocityPerAccount_IsEnforced()
    {
        _plays.Velocity.PerAccountPerHour = 2;
        Guid user = Guid.NewGuid();
        Track[] tracks = [await PlaySeed.VisibleTrackAsync(_db, Now), await PlaySeed.VisibleTrackAsync(_db, Now), await PlaySeed.VisibleTrackAsync(_db, Now)];
        List<PlayEvent> plays = await SweepAsync(tracks.Select((t, i) => PlaySeed.Play(t.Id, Now.AddMinutes(i), user: user, device: "d" + i, ip: "i" + i)).ToArray());
        plays[2].ExclusionReason.Should().Be(PlayExclusionReason.VelocityAccount);
    }

    [Fact]
    public async Task VelocityPerDevice_IsEnforced()
    {
        _plays.Velocity.PerDevicePerHour = 2;
        Track[] tracks = [await PlaySeed.VisibleTrackAsync(_db, Now), await PlaySeed.VisibleTrackAsync(_db, Now), await PlaySeed.VisibleTrackAsync(_db, Now)];
        List<PlayEvent> plays = await SweepAsync(tracks.Select((t, i) => PlaySeed.Play(t.Id, Now.AddMinutes(i), user: Guid.NewGuid(), device: "same", ip: "i" + i)).ToArray());
        plays[2].ExclusionReason.Should().Be(PlayExclusionReason.VelocityDevice);
    }

    [Fact]
    public async Task VelocityPerIpRange_IsEnforced()
    {
        _plays.Velocity.PerIpPrefixPerHour = 2;
        Track[] tracks = [await PlaySeed.VisibleTrackAsync(_db, Now), await PlaySeed.VisibleTrackAsync(_db, Now), await PlaySeed.VisibleTrackAsync(_db, Now)];
        List<PlayEvent> plays = await SweepAsync(tracks.Select((t, i) => PlaySeed.Play(t.Id, Now.AddMinutes(i), user: Guid.NewGuid(), device: "d" + i, ip: "same")).ToArray());
        plays[2].ExclusionReason.Should().Be(PlayExclusionReason.VelocityIpRange);
    }

    [Fact]
    public async Task ThePerTrackPerDeviceDailyCap_IsRecordedAsADuplicate()
    {
        _plays.MaxCountedPerTrackPerDevicePerDay = 2;
        Track track = await PlaySeed.VisibleTrackAsync(_db, Now);
        List<PlayEvent> plays = await SweepAsync(
            PlaySeed.Play(track.Id, Now.AddHours(-6), device: "d"),
            PlaySeed.Play(track.Id, Now.AddHours(-4), device: "d"),
            PlaySeed.Play(track.Id, Now.AddHours(-2), device: "d"));
        plays.Select(p => p.ExclusionReason).Should().Equal(null, null, PlayExclusionReason.DuplicateWithinWindow);
    }

    [Fact]
    public async Task WhileF7IsOff_AnonymousAndEmbedPlaysAreChartOnlyExclusions()
    {
        _charts.CountAnonymousPlays = false;
        _charts.CountEmbedPlays = false;
        Track track = await PlaySeed.VisibleTrackAsync(_db, Now);
        List<PlayEvent> plays = await SweepAsync(
            PlaySeed.Play(track.Id, Now, device: "a"),
            PlaySeed.Play(track.Id, Now.AddMinutes(1), user: Guid.NewGuid(), device: "b", source: PlaySource.Embed));
        plays.Select(p => p.ExclusionReason).Should().Equal(PlayExclusionReason.AnonymousNotCounted, PlayExclusionReason.EmbedNotCounted);
        plays.Should().OnlyContain(p => PlayEvent.CountsAsQualified(p.ExclusionReason));
    }

    [Fact]
    public async Task IngestionReasons_Stand_AndTheSweepIsIdempotent()
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Now);
        List<PlayEvent> first = await SweepAsync(
            PlaySeed.Play(track.Id, Now, reason: PlayExclusionReason.BelowThreshold),
            PlaySeed.Play(track.Id, Now.AddMinutes(1), ua: UaClass.KnownBot));
        first.Select(p => p.ExclusionReason).Should().Equal(PlayExclusionReason.BelowThreshold, PlayExclusionReason.BotUserAgent);
        List<DateTime?> processedAt = first.Select(p => p.ProcessedAt).ToList();

        PlaySweepResult again = await Sut().SweepAsync(default);
        again.Processed.Should().Be(0);
        (await _db.PlayEvents.OrderBy(p => p.ReceivedAt).Select(p => p.ProcessedAt).ToListAsync()).Should().Equal(processedAt);
    }
}

public class PlayAggregationAndRetentionTests
{
    private static readonly DateTime Now = new(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);
    private readonly FakeDbContext _db = FakeDbContext.Create();

    private static PlayEvent Processed(PlayEvent play)
    {
        play.Process(null, play.ReceivedAt.AddMinutes(1));
        return play;
    }

    [Fact]
    public async Task Aggregation_SeparatesQualified_ChartEligible_AndDistinctListeners()
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Now);
        Guid user = Guid.NewGuid();
        _db.PlayEvents.AddRange(
            Processed(PlaySeed.Play(track.Id, Now, user: user)),
            Processed(PlaySeed.Play(track.Id, Now.AddHours(1), user: user)),
            Processed(PlaySeed.Play(track.Id, Now.AddHours(2), device: "anon-1")),
            Processed(PlaySeed.Play(track.Id, Now.AddHours(3), device: "anon-1", reason: PlayExclusionReason.AnonymousNotCounted)),
            Processed(PlaySeed.Play(track.Id, Now.AddHours(4), reason: PlayExclusionReason.BotUserAgent)),
            Processed(PlaySeed.Play(track.Id, Now.AddHours(5), reason: PlayExclusionReason.BotUserAgent)),
            PlaySeed.Play(track.Id, Now.AddHours(6)));
        await _db.SaveChangesAsync();

        DateOnly day = DateOnly.FromDateTime(Now);
        await new PlayAggregator(_db).AggregateAsync(day, day, default);
        await new PlayAggregator(_db).AggregateAsync(day, day, default);

        TrackPlayDailyAggregate aggregate = await _db.TrackPlayDailyAggregates.SingleAsync();
        aggregate.QualifiedPlays.Should().Be(4);
        aggregate.ChartEligiblePlays.Should().Be(3);
        aggregate.DistinctChartEligibleListeners.Should().Be(2);
        PlayExclusionDailyAggregate[] exclusions = await _db.PlayExclusionDailyAggregates.OrderBy(a => a.Reason).ToArrayAsync();
        exclusions.Select(e => (e.Reason, e.Count)).Should().BeEquivalentTo(new[]
        {
            (PlayExclusionReason.BotUserAgent, 2), (PlayExclusionReason.AnonymousNotCounted, 1),
        });
    }

    [Fact]
    public async Task Retention_Unset_DeletesNothing()
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Now);
        _db.PlayEvents.Add(Processed(PlaySeed.Play(track.Id, Now.AddYears(-3))));
        await _db.SaveChangesAsync();

        int? deleted = await new PlayRetentionPurger(_db, Options.Create(new RetentionOptions()), new MutableTimeProvider(Now)).PurgeAsync(default);

        deleted.Should().BeNull();
        (await _db.PlayEvents.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Retention_Set_DeletesOnlyOldProcessedEvents()
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Now);
        _db.PlayEvents.AddRange(
            Processed(PlaySeed.Play(track.Id, Now.AddDays(-40))),
            PlaySeed.Play(track.Id, Now.AddDays(-41)),
            Processed(PlaySeed.Play(track.Id, Now.AddDays(-5))));
        await _db.SaveChangesAsync();

        int? deleted = await new PlayRetentionPurger(_db, Options.Create(new RetentionOptions { PlayEventDays = 30 }), new MutableTimeProvider(Now))
            .PurgeAsync(default);

        deleted.Should().Be(1);
        (await _db.PlayEvents.CountAsync()).Should().Be(2);
    }
}
