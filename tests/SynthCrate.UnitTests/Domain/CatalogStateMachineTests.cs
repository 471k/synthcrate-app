using FluentAssertions;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Catalog;

/// <summary>Risk-areas P1.2: every track, release and creator transition, valid and invalid.</summary>
public class TrackStateMachineTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

    private static Track NewTrack() => new Track(Guid.NewGuid(), Guid.NewGuid(), "Title", "title", Guid.NewGuid()).WithAttestedProvenance(Now);

    private static Track Published()
    {
        Track t = NewTrack();
        t.BeginProcessing(Now);
        t.MarkProcessed(Now);
        t.Publish(Now, ProvenanceFakes.KnownVersions);
        return t;
    }

    [Fact]
    public void HappyPath_UploadedToPublished()
    {
        Track t = NewTrack();
        t.Status.Should().Be(TrackStatus.Uploaded);
        t.BeginProcessing(Now);
        t.Status.Should().Be(TrackStatus.Processing);
        t.MarkProcessed(Now);
        t.Status.Should().Be(TrackStatus.Processed);
        t.Publish(Now, ProvenanceFakes.KnownVersions);
        t.Status.Should().Be(TrackStatus.Published);
        t.PublishedAt.Should().Be(Now);
    }

    [Fact]
    public void MarkFailed_FromUploadedOrProcessing_RecordsTheReason()
    {
        Track uploaded = NewTrack();
        uploaded.MarkFailed("bad file", Now);
        uploaded.Status.Should().Be(TrackStatus.Failed);
        uploaded.FailureReason.Should().Be("bad file");

        Track processing = NewTrack();
        processing.BeginProcessing(Now);
        processing.MarkFailed("decoder", Now);
        processing.Status.Should().Be(TrackStatus.Failed);
    }

    [Fact]
    public void InvalidTransitions_Throw()
    {
        Track t = NewTrack();
        t.Invoking(x => x.MarkProcessed(Now)).Should().Throw<BusinessRuleViolationException>();
        t.Invoking(x => x.Publish(Now, ProvenanceFakes.KnownVersions)).Should().Throw<BusinessRuleViolationException>();
        t.Invoking(x => x.Restore(Now)).Should().Throw<BusinessRuleViolationException>();

        Track published = Published();
        published.Invoking(x => x.BeginProcessing(Now)).Should().Throw<BusinessRuleViolationException>();
        published.Invoking(x => x.MarkFailed("x", Now)).Should().Throw<BusinessRuleViolationException>();
        published.Invoking(x => x.Publish(Now, ProvenanceFakes.KnownVersions)).Should().Throw<BusinessRuleViolationException>();
    }

    [Fact]
    public void Restore_AfterHide_ReturnsExactlyTheReplacedStatus()
    {
        Track t = Published();
        t.Hide("review", Now);
        t.Status.Should().Be(TrackStatus.Hidden);
        t.PreviousStatus.Should().Be(TrackStatus.Published);

        t.Restore(Now);

        t.Status.Should().Be(TrackStatus.Published);
        t.PreviousStatus.Should().BeNull();
    }

    [Fact]
    public void Restore_AfterTakeDown_ReturnsExactlyTheReplacedStatus()
    {
        Track t = NewTrack();
        t.BeginProcessing(Now);
        t.MarkProcessed(Now);
        Guid decision = Guid.NewGuid();
        t.TakeDown(decision, Now);
        t.TakenDownByDecisionId.Should().Be(decision);

        t.Restore(Now);

        t.Status.Should().Be(TrackStatus.Processed);
    }

    [Fact]
    public void Restore_AfterASecondHide_StillReturnsTheOriginalStatus()
    {
        Track t = Published();
        t.Hide("first", Now);
        t.Hide("second", Now); // hiding a hidden track changes nothing

        t.Restore(Now);

        t.Status.Should().Be(TrackStatus.Published);
    }

    [Fact]
    public void Restore_AfterHideRestoreHide_ReturnsPublished()
    {
        Track t = Published();
        t.Hide("first", Now);
        t.Restore(Now);
        t.Hide("again", Now);

        t.Restore(Now);

        t.Status.Should().Be(TrackStatus.Published);
    }

    [Fact]
    public void TakeDown_OfAHiddenTrack_RestoresToHidden()
    {
        // P5: a track that was Hidden, then TakenDown, returns to Hidden when the takedown is lifted.
        Track t = Published();
        t.Hide("review", Now);
        t.TakeDown(Guid.NewGuid(), Now);

        t.Restore(Now);

        t.Status.Should().Be(TrackStatus.Hidden);
    }

    [Fact]
    public void Hide_OfATakenDownTrack_Throws_AndTakeDownTwice_ChangesNothing()
    {
        Track t = Published();
        Guid first = Guid.NewGuid();
        t.TakeDown(first, Now);
        t.TakeDown(Guid.NewGuid(), Now);

        t.TakenDownByDecisionId.Should().Be(first);
        t.PreviousStatus.Should().Be(TrackStatus.Published);
        t.Invoking(x => x.Hide("x", Now)).Should().Throw<BusinessRuleViolationException>();
    }
}

public class ReleaseStateMachineTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

    private static Release NewRelease() => new(Guid.NewGuid(), "Release", "release");

    [Fact]
    public void Publish_FromDraft_Only()
    {
        Release r = NewRelease();
        r.Publish(Now);
        r.Status.Should().Be(ReleaseStatus.Published);
        r.Invoking(x => x.Publish(Now)).Should().Throw<BusinessRuleViolationException>();
    }

    [Fact]
    public void Restore_AfterHide_AfterTakeDown_AndAfterASecondHide()
    {
        Release r = NewRelease();
        r.Publish(Now);

        r.Hide("a", Now);
        r.Hide("b", Now);
        r.Restore(Now);
        r.Status.Should().Be(ReleaseStatus.Published);

        r.TakeDown(Guid.NewGuid(), Now);
        r.Restore(Now);
        r.Status.Should().Be(ReleaseStatus.Published);

        r.Hide("c", Now);
        r.TakeDown(Guid.NewGuid(), Now);
        r.Restore(Now);
        r.Status.Should().Be(ReleaseStatus.Hidden);
    }

    [Fact]
    public void InvalidTransitions_Throw()
    {
        Release r = NewRelease();
        r.Invoking(x => x.Restore(Now)).Should().Throw<BusinessRuleViolationException>();
        r.TakeDown(Guid.NewGuid(), Now);
        r.Invoking(x => x.Hide("x", Now)).Should().Throw<BusinessRuleViolationException>();
    }
}

public class ArtistCreatorStateTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Suspend_ThenUnsuspend()
    {
        Artist a = new() { FirstName = "Ana", LastName = "Kola" };
        a.Suspend("spam", Now);
        a.IsSuspended.Should().BeTrue();
        a.SuspensionReason.Should().Be("spam");

        a.Unsuspend(Now);

        a.IsSuspended.Should().BeFalse();
        a.SuspensionReason.Should().BeNull();
    }

    [Fact]
    public void DetachFromAccount_ClearsTheOwnerAndContact_AndKeepsEverythingElse()
    {
        Artist a = new() { UserId = Guid.NewGuid(), FirstName = "Ana", LastName = "Kola", Email = "ana@test.local" };
        a.SetSlug("ana-kola");
        a.Suspend("x", Now);

        a.DetachFromAccount(Now);

        a.UserId.Should().BeNull();
        a.Email.Should().BeEmpty();
        a.AccountDeletedAt.Should().Be(Now);
        a.FirstName.Should().Be("Ana");
        a.Slug.Should().Be("ana-kola");
        a.IsSuspended.Should().BeTrue();
        a.DeletedAt.Should().BeNull();
    }

    [Fact]
    public void NewProfile_StartsInTheNewTrustTier()
    {
        new Artist().UploadTrustTier.Should().Be(UploadTrustTier.New);
    }
}
