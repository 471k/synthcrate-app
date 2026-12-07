using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Moderation;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Moderation;
using SynthCrate.UnitTests.Helpers;
using SynthCrate.UnitTests.Plays;

namespace SynthCrate.UnitTests.Moderation;

public class ModerationDomainTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 9, 0, 0, DateTimeKind.Utc);

    private static ContentReport Report(ReportReason reason, string? name = "Ana", string? email = "ana@test.local", bool goodFaith = true) =>
        ContentReport.File(ModerationTargetType.Track, Guid.NewGuid(), reason, null, name, email, goodFaith, "Explain", null, null, "ip", "dev", Now);

    [Theory]
    [InlineData(ReportReason.RightsClaim)]
    [InlineData(ReportReason.Impersonation)]
    public void RightsClaimsAndImpersonation_NeedContactDetailsAndGoodFaith(ReportReason reason)
    {
        FluentActions.Invoking(() => Report(reason, name: null)).Should().Throw<BusinessRuleViolationException>();
        FluentActions.Invoking(() => Report(reason, email: " ")).Should().Throw<BusinessRuleViolationException>();
        FluentActions.Invoking(() => Report(reason, goodFaith: false)).Should().Throw<BusinessRuleViolationException>();
        Report(reason).Priority.Should().Be(ReportPriority.High);
    }

    [Fact]
    public void OtherReasons_CanBeAnonymous_AndAnonymisingDropsNameAndEmail()
    {
        ContentReport spam = Report(ReportReason.Spam, name: null, email: null, goodFaith: false);
        spam.Priority.Should().Be(ReportPriority.Normal);

        ContentReport claim = Report(ReportReason.RightsClaim);
        claim.AnonymiseReporter();
        claim.ReporterName.Should().BeNull();
        claim.ReporterEmail.Should().BeNull();
    }

    [Theory]
    [InlineData("Daft Púnk!", "daftpunk")]
    [InlineData("  daft-punk  ", "daftpunk")]
    [InlineData("BJÖRK", "bjork")]
    [InlineData("Ünïcødé  Ärtist 2", "unicødeartist2")]
    [InlineData("!!!", "")]
    public void NameNormalisation_CaseFoldsAndStripsDiacriticsAndPunctuation(string input, string expected) =>
        NameNormalizer.Normalize(input).Should().Be(expected);

    [Fact]
    public void TheStatementOfReasons_IsFrozenOnce()
    {
        ModerationDecision d = new(null, ModerationTargetType.Track, Guid.NewGuid(), Guid.NewGuid(), ModerationAction.Hide,
            ModerationGroundCode.Spam, "facts", false, "", "redress", "Published", Guid.NewGuid(), Now);
        d.TerritorialScope.Should().Be("global");
        d.FreezeStatement("{\"a\":1}");
        d.Invoking(x => x.FreezeStatement("{\"a\":2}")).Should().Throw<BusinessRuleViolationException>();
        d.StatementOfReasonsSnapshot.Should().Be("{\"a\":1}");
    }

    [Fact]
    public void ADismissal_NeverCountsAsAStrike_AndCannotBeAppealed()
    {
        ModerationDecision d = new(Guid.NewGuid(), ModerationTargetType.Track, Guid.NewGuid(), Guid.NewGuid(), ModerationAction.Dismiss,
            ModerationGroundCode.Other, "facts", true, "global", "redress", "Published", Guid.NewGuid(), Now);
        d.CountsAsStrike.Should().BeFalse();
        d.IsAppealable.Should().BeFalse();
        d.BasedOnNotice.Should().BeTrue();
    }

    [Theory]
    [InlineData(ModerationTargetType.Track, ModerationAction.Suspend, false)]
    [InlineData(ModerationTargetType.Track, ModerationAction.TakeDown, true)]
    [InlineData(ModerationTargetType.Release, ModerationAction.Hide, true)]
    [InlineData(ModerationTargetType.CreatorProfile, ModerationAction.Hide, false)]
    [InlineData(ModerationTargetType.CreatorProfile, ModerationAction.Suspend, true)]
    [InlineData(ModerationTargetType.CreatorProfile, ModerationAction.Warn, true)]
    public void ActionsFitTheirTargets(ModerationTargetType target, ModerationAction action, bool fits) =>
        ModerationTargets.Fits(target, action).Should().Be(fits);
}

/// <summary>Handler tests against the in-memory database: decisions, appeals, signals, reports, notices.</summary>
public class ModerationHandlerTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 9, 0, 0, DateTimeKind.Utc);
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly MutableTimeProvider _clock = new(new DateTimeOffset(Now));
    private readonly FakeCurrentUser _admin = FakeCurrentUser.Admin();
    private readonly ModerationOptions _options = new();
    private readonly IJobScheduler _jobs = Substitute.For<IJobScheduler>();
    private readonly ICatalogCache _cache = Substitute.For<ICatalogCache>();
    private readonly INotificationService _email = Substitute.For<INotificationService>();
    private readonly IRealtimeNotifier _realtime = Substitute.For<IRealtimeNotifier>();
    private readonly CapturingLogger<ModerationNotifier> _log = new();

    private DecideHandler Decider() => new(_db, _admin, Options.Create(_options), _clock,
        new ModerationPropagation(_db, _jobs, _cache), Notifier(), new ModerationSignals(_db, Options.Create(_options), _clock));

    private ModerationNotifier Notifier() => new(_db, _email, _realtime, _clock, _log);

    private DecideAppealHandler AppealDecider() =>
        new(_db, _admin, _clock, new ModerationPropagation(_db, _jobs, _cache), Notifier());

    private Task<ModerationDecisionResponse> DecideAsync(ModerationTargetType type, Guid id, string action, bool strike = false, Guid? reportId = null) =>
        Decider().Handle(new DecideCommand(reportId, new ModerationDecisionRequest(action, "Spam", "Facts of the case.", strike, null,
            reportId is null ? type.ToString() : null, reportId is null ? id : null)), default);

    private async Task<(Track Track, FakeCurrentUser Owner)> SeedAsync()
    {
        FakeCurrentUser owner = FakeCurrentUser.Artist();
        Track track = await PlaySeed.VisibleTrackAsync(_db, Now, creatorUserId: owner.UserId);
        return (track, owner);
    }

    private async Task<TrackStatus> StatusAsync(Guid trackId) => (await _db.Tracks.AsNoTracking().SingleAsync(t => t.Id == trackId)).Status;

    [Fact]
    public async Task EachActionChangesItsTarget_ThroughItsStateMethod()
    {
        (Track hideMe, _) = await SeedAsync();
        (Track removeMe, _) = await SeedAsync();
        (Track warnMe, _) = await SeedAsync();

        await DecideAsync(ModerationTargetType.Track, hideMe.Id, "Hide");
        await DecideAsync(ModerationTargetType.Track, removeMe.Id, "TakeDown");
        await DecideAsync(ModerationTargetType.Track, warnMe.Id, "Warn");
        await DecideAsync(ModerationTargetType.CreatorProfile, warnMe.ArtistId, "Suspend");
        await DecideAsync(ModerationTargetType.Release, hideMe.ReleaseId, "TakeDown");

        (await StatusAsync(hideMe.Id)).Should().Be(TrackStatus.Hidden);
        (await StatusAsync(removeMe.Id)).Should().Be(TrackStatus.TakenDown);
        (await StatusAsync(warnMe.Id)).Should().Be(TrackStatus.Published);
        (await _db.Artists.SingleAsync(a => a.Id == warnMe.ArtistId)).IsSuspended.Should().BeTrue();
        (await _db.Releases.SingleAsync(r => r.Id == hideMe.ReleaseId)).Status.Should().Be(ReleaseStatus.TakenDown);
    }

    [Fact]
    public async Task AnActionThatDoesNotFitTheTarget_Is422()
    {
        (Track track, _) = await SeedAsync();
        await Decider().Invoking(d => d.Handle(new DecideCommand(null, new ModerationDecisionRequest("Suspend", "Spam", "f", false, null, "Track", track.Id)), default))
            .Should().ThrowAsync<BusinessRuleViolationException>();
    }

    [Fact]
    public async Task UpheldAppeals_RestoreTheExactPriorStatus_HiddenThenTakenDown()
    {
        (Track track, FakeCurrentUser owner) = await SeedAsync();
        ModerationDecisionResponse hide = await DecideAsync(ModerationTargetType.Track, track.Id, "Hide");
        ModerationDecisionResponse takeDown = await DecideAsync(ModerationTargetType.Track, track.Id, "TakeDown");
        (await StatusAsync(track.Id)).Should().Be(TrackStatus.TakenDown);
        takeDown.PreviousStatus.Should().Be("Hidden");

        SubmitAppealHandler appeals = new(_db, owner, Options.Create(_options), _clock);
        await appeals.Handle(new SubmitAppealCommand(takeDown.Id, "Please review."), default);
        ModerationAppeal appealB = await _db.ModerationAppeals.SingleAsync(a => a.DecisionId == takeDown.Id);
        await AppealDecider().Handle(new DecideAppealCommand(appealB.Id, new DecideAppealRequest(true, "Reversed.")), default);
        (await StatusAsync(track.Id)).Should().Be(TrackStatus.Hidden);

        await appeals.Handle(new SubmitAppealCommand(hide.Id, "And this one."), default);
        ModerationAppeal appealA = await _db.ModerationAppeals.SingleAsync(a => a.DecisionId == hide.Id);
        await AppealDecider().Handle(new DecideAppealCommand(appealA.Id, new DecideAppealRequest(true, null)), default);
        (await StatusAsync(track.Id)).Should().Be(TrackStatus.Published);
    }

    [Fact]
    public async Task ReversingTheOlderDecisionFirst_KeepsTheTakedown_ThenReversingItPublishes()
    {
        (Track track, FakeCurrentUser owner) = await SeedAsync();
        ModerationDecisionResponse hide = await DecideAsync(ModerationTargetType.Track, track.Id, "Hide");
        ModerationDecisionResponse takeDown = await DecideAsync(ModerationTargetType.Track, track.Id, "TakeDown");
        SubmitAppealHandler appeals = new(_db, owner, Options.Create(_options), _clock);

        await appeals.Handle(new SubmitAppealCommand(hide.Id, "The hide was wrong."), default);
        await AppealDecider().Handle(new DecideAppealCommand((await _db.ModerationAppeals.SingleAsync(a => a.DecisionId == hide.Id)).Id,
            new DecideAppealRequest(true, null)), default);
        (await StatusAsync(track.Id)).Should().Be(TrackStatus.TakenDown, "the takedown still applies");

        await appeals.Handle(new SubmitAppealCommand(takeDown.Id, "So was the takedown."), default);
        await AppealDecider().Handle(new DecideAppealCommand((await _db.ModerationAppeals.SingleAsync(a => a.DecisionId == takeDown.Id)).Id,
            new DecideAppealRequest(true, null)), default);
        (await StatusAsync(track.Id)).Should().Be(TrackStatus.Published);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StackedSuspensions_TheCreatorStaysSuspendedUntilBothAreReversed(bool newerFirst)
    {
        (Track track, FakeCurrentUser owner) = await SeedAsync();
        ModerationDecisionResponse first = await DecideAsync(ModerationTargetType.CreatorProfile, track.ArtistId, "Suspend");
        if (newerFirst) _clock.Advance(TimeSpan.FromMinutes(5)); // also covers two decisions in the same instant
        ModerationDecisionResponse second = await DecideAsync(ModerationTargetType.CreatorProfile, track.ArtistId, "Suspend");
        second.PreviousStatus.Should().Be("Suspended");
        SubmitAppealHandler appeals = new(_db, owner, Options.Create(_options), _clock);
        async Task UpholdAsync(Guid decisionId)
        {
            await appeals.Handle(new SubmitAppealCommand(decisionId, "Please review."), default);
            ModerationAppeal appeal = await _db.ModerationAppeals.SingleAsync(a => a.DecisionId == decisionId);
            await AppealDecider().Handle(new DecideAppealCommand(appeal.Id, new DecideAppealRequest(true, null)), default);
        }
        async Task<bool> SuspendedAsync() => (await _db.Artists.AsNoTracking().SingleAsync(a => a.Id == track.ArtistId)).IsSuspended;

        await UpholdAsync(newerFirst ? second.Id : first.Id);
        (await SuspendedAsync()).Should().BeTrue("the other suspension still applies");

        await UpholdAsync(newerFirst ? first.Id : second.Id);
        (await SuspendedAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task ARejectedAppeal_ChangesNothing_AndAnAppealIsDecidedOnce()
    {
        (Track track, FakeCurrentUser owner) = await SeedAsync();
        ModerationDecisionResponse d = await DecideAsync(ModerationTargetType.Track, track.Id, "TakeDown");
        await new SubmitAppealHandler(_db, owner, Options.Create(_options), _clock).Handle(new SubmitAppealCommand(d.Id, "Please."), default);
        ModerationAppeal appeal = await _db.ModerationAppeals.SingleAsync();

        ModerationAppealResponse rejected = await AppealDecider().Handle(new DecideAppealCommand(appeal.Id, new DecideAppealRequest(false, "Stands.")), default);
        rejected.Status.Should().Be("Rejected");
        (await StatusAsync(track.Id)).Should().Be(TrackStatus.TakenDown);
        await AppealDecider().Invoking(h => h.Handle(new DecideAppealCommand(appeal.Id, new DecideAppealRequest(true, null)), default))
            .Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Appeals_AreOnlyForTheOwner_OncePerDecision_WithinTheWindow_AndNotForDismissals()
    {
        (Track track, FakeCurrentUser owner) = await SeedAsync();
        ModerationDecisionResponse d = await DecideAsync(ModerationTargetType.Track, track.Id, "Hide");
        SubmitAppealHandler mine = new(_db, owner, Options.Create(_options), _clock);

        await new SubmitAppealHandler(_db, FakeCurrentUser.Artist(), Options.Create(_options), _clock)
            .Invoking(h => h.Handle(new SubmitAppealCommand(d.Id, "Not mine."), default)).Should().ThrowAsync<NotFoundException>();

        ModerationNoticeResponse notice = await mine.Handle(new SubmitAppealCommand(d.Id, "Mine."), default);
        notice.AppealStatus.Should().Be("Pending");
        notice.CanAppeal.Should().BeFalse();
        await mine.Invoking(h => h.Handle(new SubmitAppealCommand(d.Id, "Again."), default)).Should().ThrowAsync<ConflictException>();

        ModerationDecisionResponse late = await DecideAsync(ModerationTargetType.Track, track.Id, "Warn");
        _clock.Advance(TimeSpan.FromDays(31));
        await mine.Invoking(h => h.Handle(new SubmitAppealCommand(late.Id, "Too late."), default))
            .Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(SubmitAppealHandler.WindowClosedMessage);
    }

    [Fact]
    public async Task ADecisionOnAReport_ClosesIt_AndASecondDecisionIs409()
    {
        (Track track, _) = await SeedAsync();
        ContentReport report = ContentReport.File(ModerationTargetType.Track, track.Id, ReportReason.Spam, null, null, null, false, "spam", null, null, "", "", Now);
        _db.ContentReports.Add(report);
        await _db.SaveChangesAsync();

        await DecideAsync(ModerationTargetType.Track, track.Id, "Dismiss", reportId: report.Id);
        (await _db.ContentReports.SingleAsync()).Status.Should().Be(ContentReportStatus.Dismissed);
        await Decider().Invoking(h => h.Handle(new DecideCommand(report.Id, new ModerationDecisionRequest("Hide", "Spam", "f")), default))
            .Should().ThrowAsync<ConflictException>().WithMessage(DecideHandler.AlreadyDecidedMessage);
        (await StatusAsync(track.Id)).Should().Be(TrackStatus.Published);
    }

    [Fact]
    public async Task TheStatement_IsFrozen_AndLaterEditsDoNotChangeIt()
    {
        (Track track, _) = await SeedAsync();
        ModerationDecisionResponse d = await DecideAsync(ModerationTargetType.Track, track.Id, "Hide");
        d.Statement.TargetTitle.Should().Be("Track");
        d.Statement.GroundText.Should().StartWith(ModerationWording.Placeholder);
        d.Statement.RedressInfo.Should().Contain("30 days");

        Track tracked = await _db.Tracks.SingleAsync(t => t.Id == track.Id);
        tracked.Edit("Renamed later", null, null, Now);
        await _db.SaveChangesAsync();
        _options.AppealWindowDays = 10;

        ModerationDecision stored = await _db.ModerationDecisions.SingleAsync(x => x.Id == d.Id);
        StatementOfReasons.Read(stored).Should().BeEquivalentTo(d.Statement);
    }

    [Fact]
    public async Task VisibilityChanges_InvalidateTheCatalogCache_AndRebuildCharts_ButAWarningDoesNot()
    {
        (Track track, _) = await SeedAsync();
        await DecideAsync(ModerationTargetType.Track, track.Id, "Warn");
        _jobs.DidNotReceiveWithAnyArgs().EnqueueChartRebuildForTrack(default);

        await DecideAsync(ModerationTargetType.Track, track.Id, "TakeDown");
        _jobs.Received(1).EnqueueChartRebuildForTrack(track.Id);
        await _cache.Received(1).RemoveAsync(
            Arg.Is<IReadOnlyCollection<string>>(k => k.Contains(CatalogCacheKeys.Track(track.Slug)) && k.Contains(CatalogCacheKeys.SeoTrack(track.Slug))),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ATrackTakedown_AlsoRemovesItsReleaseAndCreatorPages_FromTheCache()
    {
        (Track track, _) = await SeedAsync();
        Artist creator = await _db.Artists.SingleAsync(a => a.Id == track.ArtistId);
        creator.SetSlug("ada-synth");
        await _db.SaveChangesAsync();
        string releaseSlug = (await _db.Releases.SingleAsync(r => r.Id == track.ReleaseId)).Slug;

        await DecideAsync(ModerationTargetType.Track, track.Id, "TakeDown");

        await _cache.Received(1).RemoveAsync(
            Arg.Is<IReadOnlyCollection<string>>(k =>
                k.Contains(CatalogCacheKeys.SeoRelease(releaseSlug)) && k.Contains(CatalogCacheKeys.Release(releaseSlug))
                && k.Contains(CatalogCacheKeys.SeoCreator("ada-synth")) && k.Contains(CatalogCacheKeys.Creator("ada-synth"))),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void CacheKeys_IgnoreTheSlugsLetterCase_SoAMixedCaseUrlIsRemovedOnTakedown()
    {
        CatalogCacheKeys.SeoTrack("My-Track").Should().Be(CatalogCacheKeys.SeoTrack("my-track"));
        CatalogCacheKeys.ForRelease("Some-EP").Should().Equal(CatalogCacheKeys.ForRelease("some-ep"));
        CatalogCacheKeys.SeoCreator("Ada-Synth").Should().Be("seo:creator:ada-synth");
    }

    [Fact]
    public async Task TheCreatorIsTold_InApp_ByEmail_AndLive_AndAFailedEmailLogsNoAddress()
    {
        (Track track, FakeCurrentUser owner) = await SeedAsync();
        _email.SendEmailAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("smtp down for a@test.local"));

        ModerationDecisionResponse d = await DecideAsync(ModerationTargetType.Track, track.Id, "Hide");

        d.CreatorNotifiedAt.Should().NotBeNull();
        List<NotificationLog> rows = await _db.NotificationLogs.Where(n => n.RecipientType == NotificationRecipientType.Artist).ToListAsync();
        rows.Select(r => (r.Channel, r.IsSuccess)).Should().BeEquivalentTo(new[] { (NotificationChannel.InApp, true), (NotificationChannel.Email, false) });
        await _realtime.Received(1).NotifyUserAsync(owner.UserId, ModerationNotifier.DecisionIssuedEvent, Arg.Any<object>(), Arg.Any<CancellationToken>());
        _log.Entries.Should().ContainSingle().Which.Message.Should().NotContain("@").And.Contain(d.Id.ToString());
    }

    [Fact]
    public async Task TheReporter_IsToldTheOutcome()
    {
        (Track track, _) = await SeedAsync();
        Guid reporterUser = Guid.NewGuid();
        ContentReport report = ContentReport.File(ModerationTargetType.Track, track.Id, ReportReason.RightsClaim, reporterUser, "Ana", "ana@test.local",
            true, "It is my song.", "https://example.org/my-song", null, "", "", Now);
        _db.ContentReports.Add(report);
        await _db.SaveChangesAsync();

        await DecideAsync(ModerationTargetType.Track, track.Id, "TakeDown", reportId: report.Id);

        await _email.Received(1).SendEmailAsync("ana@test.local", Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _realtime.Received(1).NotifyUserAsync(reporterUser, ModerationNotifier.ReportResolvedEvent, Arg.Any<object>(), Arg.Any<CancellationToken>());
        (await _db.ContentReports.SingleAsync()).ReporterNotifiedAt.Should().NotBeNull();
        (await _db.NotificationLogs.CountAsync(n => n.RecipientType == NotificationRecipientType.Reporter && n.RecipientId == report.Id)).Should().Be(2);
    }

    [Fact]
    public async Task StrikeSignal_IsOffWhileUnset_AndRaisesOneFlagAtTheThreshold()
    {
        (Track track, _) = await SeedAsync();
        await DecideAsync(ModerationTargetType.Track, track.Id, "Warn", strike: true);
        await DecideAsync(ModerationTargetType.Track, track.Id, "Warn", strike: true);
        (await _db.ModerationFlags.CountAsync()).Should().Be(0, "thresholds are unset by default (F14)");

        _options.RepeatOffender = new StrikeSignalOptions { WindowDays = 30, ThresholdStrikes = 3 };
        await DecideAsync(ModerationTargetType.Track, track.Id, "Warn", strike: true);
        await DecideAsync(ModerationTargetType.Track, track.Id, "Warn", strike: true);

        ModerationFlag flag = await _db.ModerationFlags.SingleAsync();
        flag.Type.Should().Be(ModerationFlagType.RepeatOffenderThreshold);
        flag.TargetId.Should().Be(track.ArtistId);
        (await _db.Artists.SingleAsync(a => a.Id == track.ArtistId)).IsSuspended.Should().BeFalse("nothing suspends automatically");
    }

    [Fact]
    public async Task ReporterAbuseSignal_CountsDismissedReportsByAccount()
    {
        _options.ReporterAbuse = new ReporterAbuseOptions { WindowDays = 30, ThresholdDismissed = 2 };
        (Track track, _) = await SeedAsync();
        Guid reporter = Guid.NewGuid();
        for (int i = 0; i < 2; i++)
        {
            ContentReport report = ContentReport.File(ModerationTargetType.Track, track.Id, ReportReason.Spam, reporter, null, null, false, "x", null, null, "", "", Now);
            _db.ContentReports.Add(report);
            await _db.SaveChangesAsync();
            await DecideAsync(ModerationTargetType.Track, track.Id, "Dismiss", reportId: report.Id);
        }
        ModerationFlag flag = await _db.ModerationFlags.SingleAsync();
        flag.Type.Should().Be(ModerationFlagType.ReporterAbuse);
        flag.Detail.Should().Contain(reporter.ToString()).And.Contain("2 dismissed");
    }

    [Fact]
    public async Task ProtectedNames_FlagMatchingCreators_NeverBlock_AndRejectDuplicates()
    {
        (Track track, _) = await SeedAsync();
        AddProtectedNameHandler add = new(_db, _admin, _clock);
        await add.Handle(new AddProtectedNameCommand("ADA  synth!"), default);

        ModerationFlag flag = await _db.ModerationFlags.SingleAsync();
        flag.Type.Should().Be(ModerationFlagType.ProtectedNameMatch);
        flag.TargetId.Should().Be(track.ArtistId);
        await add.Invoking(h => h.Handle(new AddProtectedNameCommand("Ada Synth"), default)).Should().ThrowAsync<ConflictException>();

        Artist artist = await _db.Artists.SingleAsync(a => a.Id == track.ArtistId);
        (await ProtectedNameScreen.ScreenCreatorAsync(_db, artist, Now, default)).Should().BeNull("one open flag per creator");
    }

    [Fact]
    public async Task FilingAReport_WritesOneRow_HoneypotNothing_AndHiddenTargetsAre404()
    {
        (Track track, _) = await SeedAsync();
        IPlayClientContext client = Substitute.For<IPlayClientContext>();
        client.Describe().Returns(new PlayClient("iphash", "devhash", Domain.Plays.UaClass.Browser, 1));
        ICurrentUser anonymous = Substitute.For<ICurrentUser>();
        FileContentReportHandler sut = new(_db, client, anonymous, _clock);

        await sut.Handle(new FileContentReportCommand(new FileContentReportRequest("Track", track.Id, "Spam", "Spam", Website: "http://bot")), default);
        (await _db.ContentReports.CountAsync()).Should().Be(0);

        await sut.Handle(new FileContentReportCommand(new FileContentReportRequest("track", track.Id, "spam", "Looks like spam.")), default);
        ContentReport stored = await _db.ContentReports.SingleAsync();
        (stored.ReporterUserId, stored.SourceIpHash, stored.DeviceHash, stored.Status).Should().Be((null, "iphash", "devhash", ContentReportStatus.Open));
        (await StatusAsync(track.Id)).Should().Be(TrackStatus.Published);

        Track tracked = await _db.Tracks.SingleAsync(t => t.Id == track.Id);
        tracked.Hide("x", Now);
        await _db.SaveChangesAsync();
        await sut.Invoking(h => h.Handle(new FileContentReportCommand(new FileContentReportRequest("Track", track.Id, "Spam", "x")), default))
            .Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public void TheReportValidator_RequiresContactDetailsForNotices_AndRejectsUnknownTargets()
    {
        FileContentReportValidator v = new();
        v.Validate(new FileContentReportCommand(new FileContentReportRequest("Track", Guid.NewGuid(), "RightsClaim", "Mine")))
            .Errors.Should().Contain(e => e.ErrorMessage == FileContentReportValidator.ContactRequiredMessage);
        v.Validate(new FileContentReportCommand(new FileContentReportRequest("Comment", Guid.NewGuid(), "Spam", "x"))).IsValid.Should().BeFalse();
        v.Validate(new FileContentReportCommand(new FileContentReportRequest("Track", Guid.NewGuid(), "Spam", "x", ClaimedWorkUrl: "javascript:alert(1)")))
            .IsValid.Should().BeFalse();
        v.Validate(new FileContentReportCommand(new FileContentReportRequest("Track", Guid.NewGuid(), "Impersonation", "x", "Ana", "ana@test.local", true)))
            .IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Notices_ShowOnlyTheCreatorsOwnDecisions_WithoutDismissals()
    {
        (Track mine, FakeCurrentUser owner) = await SeedAsync();
        (Track theirs, _) = await SeedAsync();
        await DecideAsync(ModerationTargetType.Track, mine.Id, "Hide");
        await DecideAsync(ModerationTargetType.Track, mine.Id, "Dismiss");
        await DecideAsync(ModerationTargetType.Track, theirs.Id, "Hide");

        List<ModerationNoticeResponse> notices = await new GetMyModerationNoticesHandler(_db, owner, Options.Create(_options), _clock)
            .Handle(new GetMyModerationNoticesQuery(), default);
        notices.Should().ContainSingle().Which.Statement.TargetId.Should().Be(mine.Id);
        notices[0].CanAppeal.Should().BeTrue();
        notices[0].AppealDeadline.Should().Be(Now.AddDays(30));
    }
}
