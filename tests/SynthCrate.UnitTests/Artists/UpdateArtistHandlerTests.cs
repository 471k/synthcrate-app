using FluentAssertions;
using SynthCrate.Application.Artists.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Artists;

public class UpdateArtistHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    // The admin may edit any profile; the template ran these as the studio owner, who no longer passes ownership (P2).
    private readonly FakeCurrentUser _currentUser = FakeCurrentUser.Admin();

    private UpdateArtistHandler CreateSut() => new(_db, _currentUser);

    private async Task<Artist> SeedArtist(string firstName, string lastName, string email, Guid? userId = null)
    {
        Artist artist = new()
        {
            UserId = userId,
            FirstName = firstName,
            LastName = lastName,
            Email = email,
        };
        _db.Artists.Add(artist);
        await _db.SaveChangesAsync();
        return artist;
    }

    [Fact]
    public async Task Handle_ExistingArtist_ReturnsUpdatedResponse()
    {
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com");
        UpdateArtistRequest req = new("Ricardo", "Tavares", "ricardo@studio.com");

        ArtistResponse result = await CreateSut().Handle(new UpdateArtistCommand(artist.Id, req), default);

        result.FirstName.Should().Be("Ricardo");
        result.LastName.Should().Be("Tavares");
        result.Email.Should().Be("ricardo@studio.com");
    }

    [Fact]
    public async Task Handle_ExistingArtist_PersistsChanges()
    {
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com");
        UpdateArtistRequest req = new("Ricardo", "Ferreira", "ricardo@studio.com");

        await CreateSut().Handle(new UpdateArtistCommand(artist.Id, req), default);

        Artist updated = _db.Artists.Single(a => a.Id == artist.Id);
        updated.FirstName.Should().Be("Ricardo");
        updated.LastName.Should().Be("Ferreira");
        updated.Email.Should().Be("ricardo@studio.com");
    }

    [Fact]
    public async Task Handle_SameEmail_DoesNotThrow()
    {
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com");
        UpdateArtistRequest req = new("Rui", "Tavares", "rui@studio.com");

        Func<Task> act = () => CreateSut().Handle(new UpdateArtistCommand(artist.Id, req), default);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Handle_EmailTakenByOtherArtist_ThrowsBusinessRuleViolationException()
    {
        await SeedArtist("Ana", "Lima", "ana@studio.com");
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com");
        UpdateArtistRequest req = new("Rui", "Tavares", "ana@studio.com");

        Func<Task> act = () => CreateSut().Handle(new UpdateArtistCommand(artist.Id, req), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>()
            .WithMessage("*ana@studio.com*");
    }

    [Fact]
    public async Task Handle_ArtistNotFound_ThrowsNotFoundException()
    {
        UpdateArtistRequest req = new("X", "Y", "x@studio.com");

        Func<Task> act = () => CreateSut().Handle(new UpdateArtistCommand(Guid.NewGuid(), req), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_Update_SetsUpdatedAt()
    {
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com");
        DateTime before = artist.UpdatedAt;

        await Task.Delay(10);
        UpdateArtistRequest req = new("Rui", "Tavares", "rui@studio.com");
        await CreateSut().Handle(new UpdateArtistCommand(artist.Id, req), default);

        _db.Artists.Single(a => a.Id == artist.Id).UpdatedAt.Should().BeAfter(before);
    }

    [Fact]
    public async Task Handle_ArtistEditingOwnProfile_Succeeds()
    {
        FakeCurrentUser artistUser = FakeCurrentUser.Artist();
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com", userId: artistUser.UserId);
        UpdateArtistHandler sut = new(_db, artistUser);
        UpdateArtistRequest req = new("Rui", "Tavares", "rui@studio.com");

        Func<Task> act = () => sut.Handle(new UpdateArtistCommand(artist.Id, req), default);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Handle_ArtistEditingAnotherArtistsProfile_ThrowsNotFound()
    {
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@studio.com", userId: Guid.NewGuid());
        FakeCurrentUser otherArtistUser = FakeCurrentUser.Artist();
        UpdateArtistHandler sut = new(_db, otherArtistUser);
        UpdateArtistRequest req = new("Hacked", "Tavares", "rui@studio.com");

        Func<Task> act = () => sut.Handle(new UpdateArtistCommand(artist.Id, req), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_LabelManagerWhoDoesNotOwnTheProfile_ThrowsNotFound()
    {
        // The template let any studio owner edit any artist in the studio; with no studio there is nothing to own.
        Artist artist = await SeedArtist("Rui", "Tavares", "rui@test.local", Guid.NewGuid());
        UpdateArtistHandler sut = new(_db, FakeCurrentUser.Owner());

        Func<Task> act = () => sut.Handle(new UpdateArtistCommand(artist.Id, new UpdateArtistRequest("X", "Y", "x@test.local")), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
