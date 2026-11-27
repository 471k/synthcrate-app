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

    private GetArtistHandler CreateSut() => new(_db);

    [Fact]
    public async Task Handle_ExistingArtist_ReturnsArtistResponse()
    {
        Artist artist = new()
        {
            FirstName = "Rui",
            LastName = "Tavares",
            Email = "rui@studio.com",
        };
        _db.Artists.Add(artist);
        await _db.SaveChangesAsync();

        ArtistResponse result = await CreateSut().Handle(new GetArtistQuery(artist.Id), default);

        result.Id.Should().Be(artist.Id);
        result.FirstName.Should().Be("Rui");
        result.LastName.Should().Be("Tavares");
        result.Email.Should().Be("rui@studio.com");
    }

    [Fact]
    public async Task Handle_ArtistNotFound_ThrowsNotFoundException()
    {
        Func<Task> act = () => CreateSut().Handle(new GetArtistQuery(Guid.NewGuid()), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
