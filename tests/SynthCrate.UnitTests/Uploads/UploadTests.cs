using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.Application.AiDetection;
using SynthCrate.Application.Files.Validators;
using SynthCrate.Application.Uploads;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Moderation;
using SynthCrate.Domain.Uploads;
using SynthCrate.Infrastructure.Jobs;
using SynthCrate.Infrastructure.Services;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Uploads;

/// <summary>Risk-areas P3: sniffing, keys, quota arithmetic and the upload flow.</summary>
public class AudioSnifferTests
{
    private static byte[] Bytes(string ascii, int pad = 16) =>
        Encoding.ASCII.GetBytes(ascii).Concat(new byte[Math.Max(0, pad - ascii.Length)]).ToArray();

    [Fact] public void Wav() => AudioSniffer.Sniff(Bytes("RIFF\0\0\0\0WAVEfmt ")).Should().Be(AudioSniffer.Wav);
    [Fact] public void Flac() => AudioSniffer.Sniff(Bytes("fLaC")).Should().Be(AudioSniffer.Flac);
    [Fact] public void Aiff() => AudioSniffer.Sniff(Bytes("FORM\0\0\0\0AIFF")).Should().Be(AudioSniffer.Aiff);
    [Fact] public void Aifc() => AudioSniffer.Sniff(Bytes("FORM\0\0\0\0AIFC")).Should().Be(AudioSniffer.Aiff);
    [Fact] public void Mp3WithId3Tag() => AudioSniffer.Sniff(Bytes("ID3\u0004")).Should().Be(AudioSniffer.Mp3);

    [Fact]
    public void Mp3FrameSync_Layer3_128kbps_44kHz() =>
        AudioSniffer.Sniff(new byte[] { 0xFF, 0xFB, 0x90, 0x64, 0, 0, 0, 0 }).Should().Be(AudioSniffer.Mp3);

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xFB, 0xF0, 0x64 })] // bad bitrate index
    [InlineData(new byte[] { 0xFF, 0xFB, 0x9C, 0x64 })] // reserved sample rate
    [InlineData(new byte[] { 0xFF, 0xFD, 0x90, 0x64 })] // layer II, not III
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })] // PNG
    [InlineData(new byte[] { })]
    public void Refuses_NonAudio(byte[] head) => AudioSniffer.Sniff(head).Should().BeNull();

    [Fact]
    public void RiffThatIsNotWave_IsRefused() => AudioSniffer.Sniff(Bytes("RIFF\0\0\0\0AVI LIST")).Should().BeNull();

    [Fact]
    public void AWavNamedMp3_IsAWav_TheNameIsNeverRead()
    {
        // The sniffer receives bytes only; a "track.mp3" holding WAV bytes is stored as .wav.
        SniffedAudio? type = AudioSniffer.Sniff(Bytes("RIFF\0\0\0\0WAVEfmt "));
        type!.Extension.Should().Be("wav");
        AudioKeys.Original(Guid.NewGuid(), type).Should().EndWith(".wav");
    }

    [Fact]
    public void Keys_AreBuiltFromIdsOnly()
    {
        Guid trackId = Guid.NewGuid();
        AudioKeys.Incoming(trackId).Should().MatchRegex($"^audio/incoming/{trackId:N}/[0-9a-f]{{32}}$");
        AudioKeys.Original(trackId, AudioSniffer.Flac).Should().MatchRegex($"^audio/original/{trackId:N}/[0-9a-f]{{32}}\\.flac$");
    }
}

public class CreatorLimitMathTests
{
    [Theory]
    [InlineData(5, 1.0, null, 5)]
    [InlineData(5, 2.0, null, 10)]
    [InlineData(5, 4.0, null, 20)]
    [InlineData(3, 1.5, null, 4)] // rounded down
    [InlineData(5, 4.0, 2L, 2)]   // an override replaces, it does not multiply
    public void Effective(long plan, double multiplier, long? overrideValue, long expected) =>
        CreatorLimitMath.Effective(plan, (decimal)multiplier, overrideValue).Should().Be(expected);

    [Fact]
    public void WouldExceed_IsStrictlyOverTheLimit()
    {
        CreatorLimitMath.WouldExceed(4, 1, 5).Should().BeFalse();
        CreatorLimitMath.WouldExceed(5, 1, 5).Should().BeTrue();
        CreatorLimitMath.WouldExceed(5, 0, 5).Should().BeFalse();
    }

    [Fact]
    public void Multipliers_FollowTheTier()
    {
        UploadOptions o = new();
        o.MultiplierFor(UploadTrustTier.New).Should().Be(1m);
        o.MultiplierFor(UploadTrustTier.Standard).Should().Be(2m);
        o.MultiplierFor(UploadTrustTier.Trusted).Should().Be(4m);
    }
}

public class CreatorQuotaServiceTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly MutableTimeProvider _clock = new(new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.Zero));
    private readonly IDistributedCache _cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));

    private PlanLimitService Sut() => new(_db, Substitute.For<IDormantStudioContext>(), _cache, NullLogger<PlanLimitService>.Instance,
        Options.Create(new UploadOptions()), _clock);

    private async Task<Artist> SeedArtistAsync(UploadTrustTier tier = UploadTrustTier.New)
    {
        Artist a = new() { UserId = Guid.NewGuid(), FirstName = "A", LastName = "B", Email = "a@test.local" };
        a.SetUploadTrustTier(tier, _clock.GetUtcNow().UtcDateTime);
        _db.Artists.Add(a);
        await _db.SaveChangesAsync();
        return a;
    }

    [Fact]
    public async Task UploadsPerDay_CountsTheRolling24Hours_AndCarriesRetryAfter()
    {
        Artist a = await SeedArtistAsync();
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        _db.UploadStarts.Add(new UploadStart(a.Id, Guid.NewGuid(), "k0", now.AddHours(-25))); // outside the window
        for (int i = 0; i < 5; i++) _db.UploadStarts.Add(new UploadStart(a.Id, Guid.NewGuid(), $"k{i + 1}", now.AddHours(-20 + i)));
        await _db.SaveChangesAsync();

        Func<Task> act = () => Sut().EnsureCreatorWithinLimitAsync(a.Id, CreatorQuota.UploadsPerDay);

        QuotaExceededException ex = (await act.Should().ThrowAsync<QuotaExceededException>()).Which;
        ex.RetryAfter.Should().Be(TimeSpan.FromHours(4)); // the oldest counted start (20 h ago) leaves the window in 4 h
        ex.Message.Should().Contain("5 of your 5 uploads");
    }

    [Fact]
    public async Task TrustedTier_MultipliesTheLimit()
    {
        Artist a = await SeedArtistAsync(UploadTrustTier.Trusted);
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        for (int i = 0; i < 5; i++) _db.UploadStarts.Add(new UploadStart(a.Id, Guid.NewGuid(), $"k{i}", now.AddMinutes(-i)));
        await _db.SaveChangesAsync();

        await Sut().EnsureCreatorWithinLimitAsync(a.Id, CreatorQuota.UploadsPerDay); // 5 of 20: fine
        (await Sut().GetCreatorQuotaAsync(a.Id)).Items.Single(i => i.Key == CreatorQuotaKeys.UploadsPerDay).Limit.Should().Be(20);
    }

    [Fact]
    public async Task Override_ReplacesTheTierValue()
    {
        Artist a = await SeedArtistAsync(UploadTrustTier.Trusted);
        _db.CreatorLimitOverrides.Add(new CreatorLimitOverride(a.Id, CreatorQuotaKeys.TracksTotal, 1, Guid.NewGuid(), DateTime.UtcNow));
        _db.Tracks.Add(new Track(Guid.NewGuid(), a.Id, "T", "t", null));
        await _db.SaveChangesAsync();

        Func<Task> act = () => Sut().EnsureCreatorWithinLimitAsync(a.Id, CreatorQuota.TracksTotal);
        QuotaExceededException ex = (await act.Should().ThrowAsync<QuotaExceededException>()).Which;
        ex.RetryAfter.Should().BeNull("tracks_total is not time-based, so it answers 403");
        CreatorQuotaUsage usage = (await Sut().GetCreatorQuotaAsync(a.Id)).Items.Single(i => i.Key == CreatorQuotaKeys.TracksTotal);
        usage.Overridden.Should().BeTrue();
        usage.Limit.Should().Be(1);
    }

    [Fact]
    public async Task Storage_AddsTheIncomingBytes()
    {
        Artist a = await SeedArtistAsync();
        Track t = new(Guid.NewGuid(), a.Id, "T", "t", null);
        t.AttachOriginal("audio/original/x/y.wav", "audio/wav", 5L * 1024 * 1024 * 1024 - 10, true, DateTime.UtcNow);
        _db.Tracks.Add(t);
        await _db.SaveChangesAsync();

        await Sut().EnsureCreatorWithinLimitAsync(a.Id, CreatorQuota.StorageBytesTotal, 10);
        Func<Task> act = () => Sut().EnsureCreatorWithinLimitAsync(a.Id, CreatorQuota.StorageBytesTotal, 11);
        await act.Should().ThrowAsync<QuotaExceededException>();
    }

    [Fact]
    public async Task PendingUploads_CountsOnlyTracksWithAnOriginalAwaitingProcessing()
    {
        Artist a = await SeedArtistAsync();
        for (int i = 0; i < 3; i++)
        {
            Track pending = new(Guid.NewGuid(), a.Id, "P", $"p{i}", null);
            pending.AttachOriginal($"k{i}", "audio/wav", 10, true, DateTime.UtcNow);
            _db.Tracks.Add(pending);
        }
        _db.Tracks.Add(new Track(Guid.NewGuid(), a.Id, "No audio yet", "n", null));
        await _db.SaveChangesAsync();

        (await Sut().GetCreatorQuotaAsync(a.Id)).Items.Single(i => i.Key == CreatorQuotaKeys.PendingUploads).Used.Should().Be(3);
        Func<Task> act = () => Sut().EnsureCreatorWithinLimitAsync(a.Id, CreatorQuota.PendingUploads);
        await act.Should().ThrowAsync<QuotaExceededException>();
    }
}

public class UploadFlowTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly FakeCurrentUser _creator = FakeCurrentUser.Artist();
    private readonly IR2Service _r2 = Substitute.For<IR2Service>();
    private readonly IPlanLimitService _limits = Substitute.For<IPlanLimitService>();
    private readonly IJobScheduler _jobs = Substitute.For<IJobScheduler>();
    private readonly IAudioInspector _inspector = new NotConfiguredAudioInspector();
    private readonly UploadOptions _options = new() { MaxBytes = 1000 };

    public UploadFlowTests() =>
        _r2.GeneratePresignedUploadUrlAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(c => ($"https://r2.test/{c.ArgAt<string>(0)}?sig", $"https://cdn.test/{c.ArgAt<string>(0)}"));

    private async Task<Track> SeedAsync(Guid ownerUserId, string title = "T", bool suspended = false)
    {
        Artist artist = new() { UserId = ownerUserId, FirstName = "A", LastName = "B", Email = "a@test.local" };
        if (suspended) artist.Suspend("x", DateTime.UtcNow);
        Release release = new(artist.Id, "R", "r");
        Track track = new(release.Id, artist.Id, title, "t", null);
        _db.Artists.Add(artist);
        _db.Releases.Add(release);
        _db.Tracks.Add(track);
        await _db.SaveChangesAsync();
        return track;
    }

    private StartOriginalUploadHandler Start(FakeCurrentUser user) => new(_db, user, _r2, _limits, Options.Create(_options), TimeProvider.System);
    private CompleteOriginalUploadHandler Complete() => new(_db, _creator, _r2, _limits, _inspector, _jobs, Options.Create(_options), TimeProvider.System);

    [Fact]
    public async Task Start_HostileTitle_NeverReachesTheKey()
    {
        Track track = await SeedAsync(_creator.UserId, title: "../../etc/passwd <script> Ünïcødé name.mp3");

        StartOriginalUploadResponse response = await Start(_creator).Handle(new StartOriginalUploadCommand(track.Id), default);

        string key = _db.UploadStarts.Single().IncomingKey;
        key.Should().MatchRegex($"^audio/incoming/{track.Id:N}/[0-9a-f]{{32}}$");
        response.UploadUrl.Should().Contain(key);
        response.SignedContentType.Should().Be("application/octet-stream");
        await _r2.Received(1).GeneratePresignedUploadUrlAsync(key, "application/octet-stream", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Start_AnotherCreatorsTrack_IsNotFound_AndNothingIsMinted()
    {
        Track track = await SeedAsync(Guid.NewGuid());
        Func<Task> act = () => Start(_creator).Handle(new StartOriginalUploadCommand(track.Id), default);
        await act.Should().ThrowAsync<NotFoundException>();
        _db.UploadStarts.Should().BeEmpty();
        await _r2.DidNotReceiveWithAnyArgs().GeneratePresignedUploadUrlAsync(default!, default!, default);
    }

    [Fact]
    public async Task Start_SuspendedCreator_IsForbidden()
    {
        Track track = await SeedAsync(_creator.UserId, suspended: true);
        Func<Task> act = () => Start(_creator).Handle(new StartOriginalUploadCommand(track.Id), default);
        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Start_QuotaExceeded_MintsNothing()
    {
        Track track = await SeedAsync(_creator.UserId);
        _limits.EnsureCreatorWithinLimitAsync(track.ArtistId, CreatorQuota.UploadsPerDay, 1, Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new QuotaExceededException("full", TimeSpan.FromHours(1))));
        Func<Task> act = () => Start(_creator).Handle(new StartOriginalUploadCommand(track.Id), default);
        await act.Should().ThrowAsync<QuotaExceededException>();
        _db.UploadStarts.Should().BeEmpty();
    }

    private async Task<(Track Track, string IncomingKey)> StartedAsync()
    {
        Track track = await SeedAsync(_creator.UserId);
        await Start(_creator).Handle(new StartOriginalUploadCommand(track.Id), default);
        return (track, _db.UploadStarts.Single().IncomingKey);
    }

    [Fact]
    public async Task Complete_WithoutAStart_IsRefused()
    {
        Track track = await SeedAsync(_creator.UserId);
        Func<Task> act = () => Complete().Handle(new CompleteOriginalUploadCommand(track.Id), default);
        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(CompleteOriginalUploadHandler.NoUploadMessage);
    }

    [Fact]
    public async Task Complete_OverTheSizeCap_DeletesAndRefuses()
    {
        (Track track, string key) = await StartedAsync();
        _r2.HeadAsync(key, Arg.Any<CancellationToken>()).Returns(new R2ObjectStat(1001, "e"));

        Func<Task> act = () => Complete().Handle(new CompleteOriginalUploadCommand(track.Id), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage("*most allowed*");
        await _r2.Received(1).DeleteAsync(key, Arg.Any<CancellationToken>());
        _db.Tracks.Single().OriginalObjectKey.Should().BeNull();
        _db.UploadStarts.Single().CompletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Complete_UnknownType_DeletesAndRefuses()
    {
        (Track track, string key) = await StartedAsync();
        _r2.HeadAsync(key, Arg.Any<CancellationToken>()).Returns(new R2ObjectStat(500, "e"));
        _r2.ReadPrefixAsync(key, AudioSniffer.PrefixLength, Arg.Any<CancellationToken>())
            .Returns(Encoding.ASCII.GetBytes("%PDF-1.7 not audio"));

        Func<Task> act = () => Complete().Handle(new CompleteOriginalUploadCommand(track.Id), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(CompleteOriginalUploadHandler.UnsupportedMessage);
        await _r2.Received(1).DeleteAsync(key, Arg.Any<CancellationToken>());
        await _r2.DidNotReceiveWithAnyArgs().CopyAsync(default!, default!, default);
    }

    [Fact]
    public async Task Complete_StorageQuota_DeletesAndRefuses()
    {
        (Track track, string key) = await StartedAsync();
        _r2.HeadAsync(key, Arg.Any<CancellationToken>()).Returns(new R2ObjectStat(900, "e"));
        _limits.EnsureCreatorWithinLimitAsync(track.ArtistId, CreatorQuota.StorageBytesTotal, 900, Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new QuotaExceededException("full")));

        Func<Task> act = () => Complete().Handle(new CompleteOriginalUploadCommand(track.Id), default);

        await act.Should().ThrowAsync<QuotaExceededException>();
        await _r2.Received(1).DeleteAsync(key, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(600L, 300L)]
    [InlineData(900L, null)]
    [InlineData(2000L, null)]
    public async Task Complete_AReplacement_ChecksOnlyTheStorageItAdds(long currentBytes, long? checkedGrowth)
    {
        Track track = await SeedAsync(_creator.UserId);
        track.AttachOriginal($"audio/original/{track.Id:N}/old.flac", "audio/flac", currentBytes, true, DateTime.UtcNow);
        await _db.SaveChangesAsync();
        await Start(_creator).Handle(new StartOriginalUploadCommand(track.Id), default);
        string key = _db.UploadStarts.Single().IncomingKey;
        _r2.HeadAsync(key, Arg.Any<CancellationToken>()).Returns(new R2ObjectStat(900, "e"));
        _r2.ReadPrefixAsync(key, AudioSniffer.PrefixLength, Arg.Any<CancellationToken>())
            .Returns(Encoding.ASCII.GetBytes("fLaC\0\0\0\"\0\0\0\0\0\0\0\0"));

        await Complete().Handle(new CompleteOriginalUploadCommand(track.Id), default);

        if (checkedGrowth is long growth)
            await _limits.Received(1).EnsureCreatorWithinLimitAsync(track.ArtistId, CreatorQuota.StorageBytesTotal, growth, Arg.Any<CancellationToken>());
        else
            await _limits.DidNotReceive().EnsureCreatorWithinLimitAsync(track.ArtistId, CreatorQuota.StorageBytesTotal, Arg.Any<long>(), Arg.Any<CancellationToken>());
        _db.Tracks.Single().OriginalBytes.Should().Be(900);
    }

    [Fact]
    public async Task Complete_ValidFlac_CopiesToItsPermanentKey_AndEnqueuesTheHash()
    {
        (Track track, string key) = await StartedAsync();
        _r2.HeadAsync(key, Arg.Any<CancellationToken>()).Returns(new R2ObjectStat(900, "e"));
        _r2.ReadPrefixAsync(key, AudioSniffer.PrefixLength, Arg.Any<CancellationToken>())
            .Returns(Encoding.ASCII.GetBytes("fLaC\0\0\0\"\0\0\0\0\0\0\0\0"));

        CreatorTrackResponse result = await Complete().Handle(new CompleteOriginalUploadCommand(track.Id), default);

        Track saved = _db.Tracks.Single();
        saved.OriginalObjectKey.Should().MatchRegex($"^audio/original/{track.Id:N}/[0-9a-f]{{32}}\\.flac$");
        saved.OriginalContentType.Should().Be("audio/flac");
        saved.OriginalBytes.Should().Be(900);
        saved.InspectionPending.Should().BeTrue("no audio inspector is configured (F12)");
        result.InspectionPending.Should().BeTrue();
        await _r2.Received(1).CopyAsync(key, saved.OriginalObjectKey!, Arg.Any<CancellationToken>());
        await _r2.Received(1).DeleteAsync(key, Arg.Any<CancellationToken>());
        _jobs.Received(1).EnqueueHashOriginal(track.Id);
    }

    [Fact]
    public void GenericPresign_FolderSegments_AreIdentifiersOnly()
    {
        GetPresignedUploadUrlValidator.HasIdentifierOnlyFolders("portfolio/3f2c9a/12345-My Photo.png").Should().BeTrue();
        GetPresignedUploadUrlValidator.HasIdentifierOnlyFolders("feedback/pending/abc-123_x/1.png").Should().BeTrue();
        GetPresignedUploadUrlValidator.HasIdentifierOnlyFolders("photo.png").Should().BeTrue();
        GetPresignedUploadUrlValidator.HasIdentifierOnlyFolders("my folder/photo.png").Should().BeFalse();
        GetPresignedUploadUrlValidator.HasIdentifierOnlyFolders("Ana Kola's stuff/x.png").Should().BeFalse();
        GetPresignedUploadUrlValidator.HasIdentifierOnlyFolders("a//b/x.png").Should().BeFalse();
    }
}

public class HashOriginalJobTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly IR2Service _r2 = Substitute.For<IR2Service>();
    private readonly IAudioProcessingGateway _processing = Substitute.For<IAudioProcessingGateway>();
    private readonly CapturingLogger<HashOriginalJob> _logger = new();
    private static readonly byte[] Audio = Encoding.ASCII.GetBytes("fLaC identical audio bytes");

    public HashOriginalJobTests() =>
        _r2.OpenReadAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<Stream>(new MemoryStream(Audio)));

    private HashOriginalJob Sut(DuplicateAcrossCreatorsAction action = DuplicateAcrossCreatorsAction.FlagForReview, bool aiDetection = true) =>
        new(_db, _r2, _processing, Options.Create(new UploadOptions { DuplicateAcrossCreatorsAction = action }),
            new AiScanRequester(_db), Options.Create(new AiDetectionOptions { Enabled = aiDetection }), TimeProvider.System, _logger);

    private async Task<Track> TrackWithOriginalAsync(Guid artistId, string title, string? sha = null)
    {
        Track t = new(Guid.NewGuid(), artistId, title, Guid.NewGuid().ToString("N"), null);
        t.AttachOriginal($"audio/original/{t.Id:N}/f.flac", "audio/flac", Audio.Length, true, DateTime.UtcNow);
        if (sha is not null) t.RecordOriginalHash(sha, DateTime.UtcNow);
        _db.Tracks.Add(t);
        await _db.SaveChangesAsync();
        return t;
    }

    private static string Sha() => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Audio));

    [Fact]
    public async Task StoresTheHash_SubmitsForProcessing_AndLogsOneLine()
    {
        Track t = await TrackWithOriginalAsync(Guid.NewGuid(), "New");
        await Sut().RunAsync(t.Id);

        _db.Tracks.Single().OriginalSha256.Should().Be(Sha());
        await _processing.Received(1).SubmitAsync(t.Id, Arg.Any<CancellationToken>());
        _logger.Entries.Where(e => e.Level == LogLevel.Information).Should().ContainSingle()
            .Which.Message.Should().Contain(t.Id.ToString()).And.Contain("hashed");
    }

    [Fact]
    public async Task AHashedUpload_RequestsExactlyOneUploadScan_InTheSameSave()
    {
        Track t = await TrackWithOriginalAsync(Guid.NewGuid(), "New");
        await Sut().RunAsync(t.Id);

        SynthCrate.Domain.AiDetection.TrackAiScan scan = _db.TrackAiScans.Should().ContainSingle().Subject;
        scan.TrackId.Should().Be(t.Id);
        scan.Trigger.Should().Be(SynthCrate.Domain.AiDetection.AiScanTrigger.Upload);
        scan.Status.Should().Be(SynthCrate.Domain.AiDetection.AiScanStatus.Pending);
        _logger.Entries.Last().Message.Should().Contain("AI scan requested");
    }

    [Fact]
    public async Task WithDetectionDisabled_NoScanIsRequested()
    {
        Track t = await TrackWithOriginalAsync(Guid.NewGuid(), "New");
        await Sut(aiDetection: false).RunAsync(t.Id);
        _db.TrackAiScans.Should().BeEmpty();
    }

    [Fact]
    public async Task IsIdempotent()
    {
        Track t = await TrackWithOriginalAsync(Guid.NewGuid(), "New");
        // A successful hand-off moves the track on, as the real gateways do.
        _processing.SubmitAsync(t.Id, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _db.Tracks.Single(x => x.Id == t.Id).BeginProcessing(DateTime.UtcNow);
            return _db.SaveChangesAsync();
        });
        await Sut().RunAsync(t.Id);
        await Sut().RunAsync(t.Id);

        await _processing.Received(1).SubmitAsync(t.Id, Arg.Any<CancellationToken>());
        _logger.Entries.Last().Message.Should().Contain("already hashed");
    }

    [Fact]
    public async Task AFailedHandOff_IsRetried_WithoutHashingAgain()
    {
        Track t = await TrackWithOriginalAsync(Guid.NewGuid(), "New");
        _processing.SubmitAsync(t.Id, Arg.Any<CancellationToken>()).Returns(Task.FromException(new HttpRequestException("worker down")), Task.CompletedTask);

        Func<Task> first = () => Sut().RunAsync(t.Id);
        await first.Should().ThrowAsync<HttpRequestException>();
        _db.Tracks.Single().OriginalSha256.Should().Be(Sha(), "the hash was saved before the hand-off failed");

        await Sut().RunAsync(t.Id); // Hangfire's retry

        await _processing.Received(2).SubmitAsync(t.Id, Arg.Any<CancellationToken>());
        await _r2.Received(1).OpenReadAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        _logger.Entries.Last().Message.Should().Contain("handed to processing again");
    }

    [Fact]
    public async Task SameCreatorIdenticalBytes_RejectsTheNewUpload_NamingTheExistingTrack()
    {
        Guid artist = Guid.NewGuid();
        await TrackWithOriginalAsync(artist, "First Light", Sha());
        Track again = await TrackWithOriginalAsync(artist, "Copy");
        string key = again.OriginalObjectKey!;

        await Sut().RunAsync(again.Id);

        Track saved = _db.Tracks.Single(x => x.Id == again.Id);
        saved.Status.Should().Be(TrackStatus.Failed);
        saved.FailureReason.Should().Contain("\"First Light\"");
        saved.OriginalObjectKey.Should().BeNull();
        await _r2.Received(1).DeleteAsync(key, Arg.Any<CancellationToken>());
        await _processing.DidNotReceiveWithAnyArgs().SubmitAsync(default, default);
        _db.TrackAiScans.Should().BeEmpty("a rejected duplicate is never scanned");
    }

    [Fact]
    public async Task CrossCreatorIdenticalBytes_FlagsForReview_ByDefault()
    {
        Track other = await TrackWithOriginalAsync(Guid.NewGuid(), "Theirs", Sha());
        Track mine = await TrackWithOriginalAsync(Guid.NewGuid(), "Mine");

        await Sut().RunAsync(mine.Id);

        ModerationFlag flag = _db.ModerationFlags.Single();
        flag.Type.Should().Be(ModerationFlagType.DuplicateAudio);
        flag.TargetId.Should().Be(mine.Id);
        flag.Detail.Should().Contain(other.Id.ToString());
        _db.Tracks.Single(x => x.Id == mine.Id).PublishBlockedReason.Should().BeNull();
        await _processing.Received(1).SubmitAsync(mine.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrossCreator_BlockPublish_FlagsAndHoldsPublishing()
    {
        await TrackWithOriginalAsync(Guid.NewGuid(), "Theirs", Sha());
        Track mine = await TrackWithOriginalAsync(Guid.NewGuid(), "Mine");

        await Sut(DuplicateAcrossCreatorsAction.BlockPublish).RunAsync(mine.Id);

        _db.ModerationFlags.Should().ContainSingle();
        _db.Tracks.Single(x => x.Id == mine.Id).PublishBlockedReason.Should().Contain("on hold");
    }

    [Fact]
    public async Task CrossCreator_Allow_RaisesNothing()
    {
        await TrackWithOriginalAsync(Guid.NewGuid(), "Theirs", Sha());
        Track mine = await TrackWithOriginalAsync(Guid.NewGuid(), "Mine");

        await Sut(DuplicateAcrossCreatorsAction.Allow).RunAsync(mine.Id);

        _db.ModerationFlags.Should().BeEmpty();
    }
}

public class IncomingAudioCleanupJobTests
{
    [Fact]
    public async Task DeletesOnlyIncomingObjectsOlderThan24Hours_AndLogsOneLine()
    {
        MutableTimeProvider clock = new(new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.Zero));
        IR2Service r2 = Substitute.For<IR2Service>();
        DateTime now = clock.GetUtcNow().UtcDateTime;
        r2.ListByPrefixAsync(AudioKeys.IncomingPrefix, Arg.Any<CancellationToken>()).Returns(new List<R2ObjectInfo>
        {
            new("audio/incoming/a/old", now.AddHours(-25), 10),
            new("audio/incoming/b/new", now.AddHours(-1), 10),
        });
        CapturingLogger<IncomingAudioCleanupJob> logger = new();

        await new IncomingAudioCleanupJob(r2, clock, logger).RunAsync();

        await r2.Received(1).DeleteAsync("audio/incoming/a/old", Arg.Any<CancellationToken>());
        await r2.DidNotReceive().DeleteAsync("audio/incoming/b/new", Arg.Any<CancellationToken>());
        logger.Entries.Should().ContainSingle().Which.Message.Should().Contain("checked 2").And.Contain("1 deleted");
    }
}
