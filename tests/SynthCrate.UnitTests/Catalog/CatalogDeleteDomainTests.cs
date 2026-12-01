using FluentAssertions;
using SynthCrate.Application.Catalog.Delete;
using SynthCrate.Domain.Entities;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Catalog;

/// <summary>D19 P1–P2: the domain side of the delete flow (DL1, DL3, DL7) and the validators.</summary>
public class CatalogDeleteDomainTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static Track NewTrack() => new(Guid.NewGuid(), Guid.NewGuid(), "T", "t", null);

    [Fact]
    public void TrackDelete_SetsDeletedAt_AndIsIdempotent()
    {
        Track track = NewTrack();
        track.Delete(Now);
        track.Delete(Now.AddDays(1));

        track.DeletedAt.Should().Be(Now);
        track.UpdatedAt.Should().Be(Now);
    }

    [Fact]
    public void TrackRestore_ClearsDeletedAt_AndKeepsTheStatus()
    {
        Track track = NewTrack();
        track.BeginProcessing(Now);
        track.MarkProcessed(Now);
        track.Delete(Now);

        track.RestoreDeleted(Now.AddDays(2));

        track.DeletedAt.Should().BeNull();
        track.Status.Should().Be(SynthCrate.Domain.Enums.TrackStatus.Processed);
    }

    [Fact]
    public void PurgeStorage_ClearsTheKeysAndSizes_AndMarksThePurge()
    {
        Track track = NewTrack();
        track.AttachOriginal("audio/original/a/b.wav", "audio/wav", 1000, false, Now);
        track.Delete(Now);

        track.PurgeStorage(Now.AddDays(31));

        track.OriginalObjectKey.Should().BeNull();
        track.OriginalContentType.Should().BeNull();
        track.OriginalBytes.Should().BeNull();
        track.RenditionBytes.Should().BeNull();
        track.PreviewBytes.Should().BeNull();
        track.StoragePurged.Should().BeTrue();
        track.StoragePurgedAt.Should().Be(Now.AddDays(31));
    }

    [Fact]
    public void ReleaseDelete_AndRestore()
    {
        Release release = new(Guid.NewGuid(), "R", "r");
        release.Delete(Now);
        release.Delete(Now.AddHours(1));
        release.DeletedAt.Should().Be(Now);

        release.RestoreDeleted(Now.AddDays(1));
        release.DeletedAt.Should().BeNull();
    }

    [Fact]
    public void Validators_RefuseAnEmptyId()
    {
        new DeleteTrackValidator().ShouldFailOn(new DeleteTrackCommand(Guid.Empty), "TrackId");
        new DeleteReleaseValidator().ShouldFailOn(new DeleteReleaseCommand(Guid.Empty), "ReleaseId");
    }
}
