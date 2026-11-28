using FluentAssertions;
using SynthCrate.Application.AiDetection;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Moderation;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.AiDetection;

/// <summary>AI detection P4: the creator's review request (409, 422, the flag's wording and the queued rescan).</summary>
public class RequestAiReviewTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);

    private static async Task<(FakeDbContext Db, FakeCurrentUser User, Track Track)> SeedAsync(bool scanned)
    {
        FakeDbContext db = FakeDbContext.Create();
        FakeCurrentUser user = FakeCurrentUser.Artist();
        Artist artist = new() { UserId = user.UserId, FirstName = "Ana", LastName = "Kola", Email = "x@test.local" };
        Release release = new(artist.Id, "R", "r-" + Guid.NewGuid().ToString("N")[..8]);
        Track track = new(release.Id, artist.Id, "T", "t-" + Guid.NewGuid().ToString("N")[..8], null);
        db.Artists.Add(artist);
        db.Releases.Add(release);
        db.Tracks.Add(track);
        if (scanned)
        {
            TrackAiScan scan = new(track.Id, AiScanTrigger.Upload, "ShLabs", Now);
            scan.Start(Now);
            scan.Complete(new AiDetectionResult("v", "full", 60, null, 90, 90, AiScanPrediction.PureAi, null, null, null,
                [new AiDetectionWindow(0, 90, 80)], "{}"), 50, Now);
            db.TrackAiScans.Add(scan);
        }
        await db.SaveChangesAsync();
        return (db, user, track);
    }

    private static RequestAiReviewHandler Sut(FakeDbContext db, FakeCurrentUser user) =>
        new(db, user, new AiScanRequester(db), new FixedTimeProvider(new DateTimeOffset(Now)));

    [Fact]
    public async Task ARequest_RaisesAFlagWithSystemWordingOnly_AndQueuesACreatorReviewRescan()
    {
        (FakeDbContext db, FakeCurrentUser user, Track track) = await SeedAsync(scanned: true);
        await Sut(db, user).Handle(new RequestAiReviewCommand(track.Id), default);

        ModerationFlag flag = db.ModerationFlags.Should().ContainSingle().Subject;
        flag.Type.Should().Be(ModerationFlagType.AiScanReviewRequested);
        flag.Detail.Should().MatchRegex(@"^Creator asked for a review of AI scan [0-9a-f-]{36}\.$");
        db.TrackAiScans.Should().ContainSingle(s => s.Trigger == AiScanTrigger.CreatorReviewRequest && s.Status == AiScanStatus.Pending)
            .Which.Priority.Should().Be(1);
    }

    [Fact]
    public async Task ASecondRequestWhileOneIsOpen_Is409()
    {
        (FakeDbContext db, FakeCurrentUser user, Track track) = await SeedAsync(scanned: true);
        await Sut(db, user).Handle(new RequestAiReviewCommand(track.Id), default);
        Func<Task> again = () => Sut(db, user).Handle(new RequestAiReviewCommand(track.Id), default);
        await again.Should().ThrowAsync<ConflictException>().WithMessage(RequestAiReviewHandler.AlreadyOpenMessage);
    }

    [Fact]
    public async Task BeforeTheFirstCompletedScan_Is422()
    {
        (FakeDbContext db, FakeCurrentUser user, Track track) = await SeedAsync(scanned: false);
        Func<Task> act = () => Sut(db, user).Handle(new RequestAiReviewCommand(track.Id), default);
        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(RequestAiReviewHandler.NotScannedMessage);
        db.ModerationFlags.Should().BeEmpty();
    }
}
