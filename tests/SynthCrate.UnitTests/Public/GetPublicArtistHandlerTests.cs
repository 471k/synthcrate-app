using FluentAssertions;
using SynthCrate.Application.Public.Queries;
using SynthCrate.Contracts.Responses.Public;
using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Entities;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Public;

public class GetPublicArtistHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();

    private GetPublicArtistHandler CreateSut() => new(_db);

    // The template seeded the artist's studio too; the public page no longer depends on one (P2).
    private async Task<Artist> SeedArtistAsync(
        Guid? userId = null,
        string? profileImageUrl = null)
    {
        Artist artist = new()
        {
            UserId = userId,
            FirstName = "Maria",
            LastName = "Silva",
            Email = "maria@example.com",
            ProfileImageUrl = profileImageUrl,
        };
        artist.SetSlug("maria-silva");
        _db.Artists.Add(artist);
        await _db.SaveChangesAsync();

        _db.PortfolioImages.Add(new PortfolioImage { ArtistId = artist.Id, ImageUrl = "img1.jpg" });
        _db.PortfolioImages.Add(new PortfolioImage { ArtistId = artist.Id, ImageUrl = "img2.jpg" });
        await _db.SaveChangesAsync();

        return artist;
    }

    [Fact]
    public async Task Returns_null_when_slug_does_not_exist()
    {
        PublicArtistResponse? result = await CreateSut().Handle(
            new GetPublicArtistQuery("no-such-slug", null), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task Returns_null_when_artist_is_soft_deleted()
    {
        Artist artist = new() { FirstName = "Ana", LastName = "Lima", Email = "ana@example.com", DeletedAt = DateTime.UtcNow };
        artist.SetSlug("ana-lima");
        _db.Artists.Add(artist);
        await _db.SaveChangesAsync();

        PublicArtistResponse? result = await CreateSut().Handle(
            new GetPublicArtistQuery("ana-lima", null), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task Returns_response_with_correct_name_and_slug()
    {
        await SeedArtistAsync();

        PublicArtistResponse? result = await CreateSut().Handle(
            new GetPublicArtistQuery("maria-silva", null), CancellationToken.None);

        result.Should().NotBeNull();
        result!.Name.Should().Be("Maria Silva");
        result.Slug.Should().Be("maria-silva");
    }

    [Fact]
    public async Task IsOwnProfile_true_when_currentUserId_matches_artist_userId()
    {
        Guid userId = Guid.NewGuid();
        await SeedArtistAsync(userId: userId);

        PublicArtistResponse? result = await CreateSut().Handle(
            new GetPublicArtistQuery("maria-silva", userId), CancellationToken.None);

        result!.IsOwnProfile.Should().BeTrue();
    }

    [Fact]
    public async Task IsOwnProfile_false_when_currentUserId_is_null()
    {
        await SeedArtistAsync(userId: Guid.NewGuid());

        PublicArtistResponse? result = await CreateSut().Handle(
            new GetPublicArtistQuery("maria-silva", null), CancellationToken.None);

        result!.IsOwnProfile.Should().BeFalse();
    }

    [Fact]
    public async Task IsOwnProfile_false_when_currentUserId_does_not_match()
    {
        await SeedArtistAsync(userId: Guid.NewGuid());

        PublicArtistResponse? result = await CreateSut().Handle(
            new GetPublicArtistQuery("maria-silva", Guid.NewGuid()), CancellationToken.None);

        result!.IsOwnProfile.Should().BeFalse();
    }

    [Fact]
    public async Task AverageRating_is_null_when_no_reviews()
    {
        await SeedArtistAsync();

        PublicArtistResponse? result = await CreateSut().Handle(
            new GetPublicArtistQuery("maria-silva", null), CancellationToken.None);

        result!.AverageRating.Should().BeNull();
        result.ReviewCount.Should().Be(0);
    }

    [Fact]
    public async Task AverageRating_and_ReviewCount_are_computed_from_reviews()
    {
        Artist artist = await SeedArtistAsync();
        Guid authorId = Guid.NewGuid();

        _db.Reviews.Add(Review.ForArtist(artist.Id, authorId, "Client A", 5, "Great work!"));
        _db.Reviews.Add(Review.ForArtist(artist.Id, Guid.NewGuid(), "Client B", 3, "Good session."));
        await _db.SaveChangesAsync();

        PublicArtistResponse? result = await CreateSut().Handle(
            new GetPublicArtistQuery("maria-silva", null), CancellationToken.None);

        result!.ReviewCount.Should().Be(2);
        result.AverageRating.Should().Be(4.0m);
    }

    [Fact]
    public async Task ProfileImageUrl_is_projected_correctly()
    {
        await SeedArtistAsync(profileImageUrl: "https://cdn.example.com/avatar.jpg");

        PublicArtistResponse? result = await CreateSut().Handle(
            new GetPublicArtistQuery("maria-silva", null), CancellationToken.None);

        result!.ProfileImageUrl.Should().Be("https://cdn.example.com/avatar.jpg");
    }

    [Fact]
    public async Task ProfileImageUrl_is_null_when_not_set()
    {
        await SeedArtistAsync();

        PublicArtistResponse? result = await CreateSut().Handle(
            new GetPublicArtistQuery("maria-silva", null), CancellationToken.None);

        result!.ProfileImageUrl.Should().BeNull();
    }

    [Fact]
    public async Task PortfolioImages_include_style()
    {
        Artist artist = await SeedArtistAsync();
        PortfolioImage styled = _db.PortfolioImages.Local
            .First(p => p.ArtistId == artist.Id && p.ImageUrl == "img1.jpg");
        styled.Style = "blackwork";
        await _db.SaveChangesAsync();

        PublicArtistResponse? result = await CreateSut().Handle(
            new GetPublicArtistQuery("maria-silva", null), CancellationToken.None);

        result!.PortfolioImages.Should().Contain(p => p.ImageUrl == "img1.jpg" && p.Style == "blackwork");
        result.PortfolioImages.Should().Contain(p => p.ImageUrl == "img2.jpg" && p.Style == null);
    }
}
