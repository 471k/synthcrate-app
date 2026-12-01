using FluentAssertions;
using SynthCrate.Application.Artists.Queries;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Artists;

public class GetArtistHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();

    private GetArtistHandler CreateSut(FakeCurrentUser user) => new(_db, user);

    private async Task<Artist> SeedArtist(Guid? userId)
    {
        Artist artist = new()
        {
            UserId = userId,
            FirstName = "Rui",
            LastName = "Tavares",
            Email = "rui@studio.com",
        };
        _db.Artists.Add(artist);
        await _db.SaveChangesAsync();
        return artist;
    }

    [Fact]
    public async Task Handle_Owner_ReturnsArtistResponse()
    {
        FakeCurrentUser owner = FakeCurrentUser.Artist();
        Artist artist = await SeedArtist(owner.UserId);

        ArtistResponse result = await CreateSut(owner).Handle(new GetArtistQuery(artist.Id), default);

        result.Id.Should().Be(artist.Id);
        result.FirstName.Should().Be("Rui");
        result.LastName.Should().Be("Tavares");
        result.Email.Should().Be("rui@studio.com");
    }

    [Fact]
    public async Task Handle_Admin_ReturnsAnyArtist()
    {
        Artist artist = await SeedArtist(Guid.NewGuid());

        ArtistResponse result = await CreateSut(FakeCurrentUser.Admin()).Handle(new GetArtistQuery(artist.Id), default);

        result.Id.Should().Be(artist.Id);
    }

    [Fact]
    public async Task Handle_AnotherUser_ThrowsNotFoundException()
    {
        Artist artist = await SeedArtist(Guid.NewGuid());

        Func<Task> act = () => CreateSut(FakeCurrentUser.Artist()).Handle(new GetArtistQuery(artist.Id), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_ArtistNotFound_ThrowsNotFoundException()
    {
        Func<Task> act = () => CreateSut(FakeCurrentUser.Admin()).Handle(new GetArtistQuery(Guid.NewGuid()), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
