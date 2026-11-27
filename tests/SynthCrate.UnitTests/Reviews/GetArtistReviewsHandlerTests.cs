using FluentAssertions;
using SynthCrate.Application.Public.Queries;
using SynthCrate.Contracts.Responses.Public;
using SynthCrate.Domain.Entities;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Reviews;

public class GetArtistReviewsHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();

    private GetArtistReviewsHandler CreateSut() => new(_db);

    private async Task<Artist> SeedArtist(string slug = "maria-silva")
    {
        Guid studioId = Guid.NewGuid();
        _db.Studios.Add(new Studio { Id = studioId, Name = "Ink Studio", Slug = "ink-studio", City = "Lisbon", IsActive = true });

        Artist artist = new() { FirstName = "Maria", LastName = "Silva", Email = "maria@example.com" };
        artist.SetSlug(slug);
        _db.Artists.Add(artist);
        await _db.SaveChangesAsync();
        return artist;
    }

    [Fact]
    public async Task Projection_includes_owner_response_fields_when_present()
    {
        Artist artist = await SeedArtist();
        Review review = Review.ForArtist(artist.Id, Guid.NewGuid(), "Ana Silva", 5, "Amazing tattoo!");
        review.Respond("Thanks for coming in!");
        _db.Reviews.Add(review);
        await _db.SaveChangesAsync();

        ReviewListResponse result = await CreateSut().Handle(
            new GetArtistReviewsQuery(artist.Slug!), CancellationToken.None);

        result.Reviews.Should().ContainSingle(r =>
            r.OwnerResponse == "Thanks for coming in!" && r.OwnerResponseAt != null);
    }

    [Fact]
    public async Task Projection_has_null_owner_response_when_not_answered()
    {
        Artist artist = await SeedArtist();
        _db.Reviews.Add(Review.ForArtist(artist.Id, Guid.NewGuid(), "Ana Silva", 5, "Great session!"));
        await _db.SaveChangesAsync();

        ReviewListResponse result = await CreateSut().Handle(
            new GetArtistReviewsQuery(artist.Slug!), CancellationToken.None);

        result.Reviews.Should().ContainSingle(r => r.OwnerResponse == null && r.OwnerResponseAt == null);
    }
}
