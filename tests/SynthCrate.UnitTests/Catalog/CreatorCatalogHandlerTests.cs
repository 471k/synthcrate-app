using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Catalog.Commands;
using SynthCrate.Application.Catalog.Genres;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Catalog;

public class CreatorCatalogHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly FakeCurrentUser _creator = FakeCurrentUser.Artist();

    private CatalogChangeEffects Effects() => new(_db, Substitute.For<IJobScheduler>(), Substitute.For<ICatalogCache>());

    private async Task<Artist> SeedArtistAsync(Guid userId, bool suspended = false)
    {
        Artist artist = new() { UserId = userId, FirstName = "Ana", LastName = "Kola", Email = $"{Guid.NewGuid():N}@test.local" };
        if (suspended) artist.Suspend("test", DateTime.UtcNow);
        _db.Artists.Add(artist);
        await _db.SaveChangesAsync();
        return artist;
    }

    private async Task<Release> SeedReleaseAsync(Artist artist, string slug = "release")
    {
        Release release = new(artist.Id, "Release", slug);
        _db.Releases.Add(release);
        await _db.SaveChangesAsync();
        return release;
    }

    [Fact]
    public async Task CreateRelease_ForTheCallersProfile_StartsAsADraftWithASlug()
    {
        Artist artist = await SeedArtistAsync(_creator.UserId);

        CreatorReleaseResponse result = await new CreateReleaseHandler(_db, _creator, TimeProvider.System)
            .Handle(new CreateReleaseCommand(new CreateReleaseRequest("  Night Drive  ")), default);

        result.Title.Should().Be("Night Drive");
        result.Slug.Should().Be("night-drive");
        result.Status.Should().Be(nameof(ReleaseStatus.Draft));
        _db.Releases.Single().ArtistId.Should().Be(artist.Id);
    }

    [Fact]
    public async Task CreateRelease_SlugTaken_AppendsAShortId()
    {
        Artist artist = await SeedArtistAsync(_creator.UserId);
        await SeedReleaseAsync(artist, "night-drive");

        CreatorReleaseResponse result = await new CreateReleaseHandler(_db, _creator, TimeProvider.System)
            .Handle(new CreateReleaseCommand(new CreateReleaseRequest("Night Drive")), default);

        result.Slug.Should().MatchRegex("^night-drive-[0-9a-f]{8}$");
    }

    [Fact]
    public async Task CreateRelease_CallerWithoutAProfile_IsNotFound()
    {
        Func<Task> act = () => new CreateReleaseHandler(_db, _creator, TimeProvider.System)
            .Handle(new CreateReleaseCommand(new CreateReleaseRequest("X")), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task EveryWrite_BySuspendedCreator_IsForbidden()
    {
        Artist artist = await SeedArtistAsync(_creator.UserId, suspended: true);
        Release release = await SeedReleaseAsync(artist);
        Track track = new(release.Id, artist.Id, "T", "t", null);
        _db.Tracks.Add(track);
        await _db.SaveChangesAsync();

        Func<Task>[] writes =
        [
            () => new CreateReleaseHandler(_db, _creator, TimeProvider.System).Handle(new CreateReleaseCommand(new CreateReleaseRequest("X")), default),
            () => new UpdateReleaseHandler(_db, _creator, TimeProvider.System, Substitute.For<IR2Service>()).Handle(new UpdateReleaseCommand(release.Id, new UpdateReleaseRequest("X")), default),
            () => new CreateTrackHandler(_db, _creator, TimeProvider.System, Substitute.For<IPlanLimitService>()).Handle(new CreateTrackCommand(new CreateTrackRequest(release.Id, "X", null, null)), default),
            () => new UpdateTrackHandler(_db, _creator, TimeProvider.System, Effects()).Handle(new UpdateTrackCommand(track.Id, new UpdateTrackRequest("X", null, null)), default),
        ];

        foreach (Func<Task> write in writes)
            (await write.Should().ThrowAsync<ForbiddenException>()).WithMessage(CatalogOwnershipGuard.SuspendedMessage);
        _db.Releases.Single().Title.Should().Be("Release");
        _db.Tracks.Single().Title.Should().Be("T");
    }

    [Fact]
    public async Task Admin_CanEditASuspendedCreatorsTrack()
    {
        Artist artist = await SeedArtistAsync(Guid.NewGuid(), suspended: true);
        Release release = await SeedReleaseAsync(artist);
        Track track = new(release.Id, artist.Id, "T", "t", null);
        _db.Tracks.Add(track);
        await _db.SaveChangesAsync();

        CreatorTrackResponse result = await new UpdateTrackHandler(_db, FakeCurrentUser.Admin(), TimeProvider.System, Effects())
            .Handle(new UpdateTrackCommand(track.Id, new UpdateTrackRequest("Fixed", null, null)), default);

        result.Title.Should().Be("Fixed");
    }

    [Fact]
    public async Task AnotherCreator_GetsNotFound_OnEveryOwnedWrite()
    {
        Artist owner = await SeedArtistAsync(Guid.NewGuid());
        await SeedArtistAsync(_creator.UserId);
        Release release = await SeedReleaseAsync(owner);
        Track track = new(release.Id, owner.Id, "T", "t", null);
        _db.Tracks.Add(track);
        await _db.SaveChangesAsync();

        Func<Task>[] writes =
        [
            () => new UpdateReleaseHandler(_db, _creator, TimeProvider.System, Substitute.For<IR2Service>()).Handle(new UpdateReleaseCommand(release.Id, new UpdateReleaseRequest("X")), default),
            () => new CreateTrackHandler(_db, _creator, TimeProvider.System, Substitute.For<IPlanLimitService>()).Handle(new CreateTrackCommand(new CreateTrackRequest(release.Id, "X", null, null)), default),
            () => new UpdateTrackHandler(_db, _creator, TimeProvider.System, Effects()).Handle(new UpdateTrackCommand(track.Id, new UpdateTrackRequest("X", null, null)), default),
        ];

        foreach (Func<Task> write in writes)
            await write.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task CreateTrack_OnTheCallersRelease_StartsUploaded()
    {
        Artist artist = await SeedArtistAsync(_creator.UserId);
        Release release = await SeedReleaseAsync(artist);

        CreatorTrackResponse result = await new CreateTrackHandler(_db, _creator, TimeProvider.System, Substitute.For<IPlanLimitService>())
            .Handle(new CreateTrackCommand(new CreateTrackRequest(release.Id, "First Light", null, null)), default);

        result.Status.Should().Be(nameof(TrackStatus.Uploaded));
        result.Slug.Should().Be("first-light");
        _db.Tracks.Single().ArtistId.Should().Be(artist.Id);
    }

    [Fact]
    public async Task CreateTrack_UnknownGenre_IsRefused()
    {
        Artist artist = await SeedArtistAsync(_creator.UserId);
        Release release = await SeedReleaseAsync(artist);

        Func<Task> act = () => new CreateTrackHandler(_db, _creator, TimeProvider.System, Substitute.For<IPlanLimitService>())
            .Handle(new CreateTrackCommand(new CreateTrackRequest(release.Id, "X", Guid.NewGuid(), null)), default);

        (await act.Should().ThrowAsync<BusinessRuleViolationException>()).WithMessage(TrackGenreRules.UnknownGenreMessage);
        _db.Tracks.Should().BeEmpty();
    }

    [Fact]
    public void Validators_RequireATitleWithinLength()
    {
        new CreateReleaseValidator().ShouldFailOn(new CreateReleaseCommand(new CreateReleaseRequest("")), "Request.Title");
        new CreateTrackValidator().ShouldFailOn(
            new CreateTrackCommand(new CreateTrackRequest(Guid.NewGuid(), new string('x', 201), null, null)), "Request.Title");
        new UpdateTrackValidator().ShouldBeValid(new UpdateTrackCommand(Guid.NewGuid(), new UpdateTrackRequest("Ok", null, null)));
    }
}
