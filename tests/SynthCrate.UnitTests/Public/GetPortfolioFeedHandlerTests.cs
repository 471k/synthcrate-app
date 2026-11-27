using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Public.Queries;
using SynthCrate.Contracts.Responses.Public;
using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Entities;
using SynthCrate.UnitTests.Helpers;
using StackExchange.Redis;

namespace SynthCrate.UnitTests.Public;

public class GetPortfolioFeedHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();

    private GetPortfolioFeedHandler CreateSut(long viewCountPerArtist = 10L)
    {
        RedisValue[] redisValues = Enumerable.Repeat((RedisValue)viewCountPerArtist, 100).ToArray();
        IDatabase redisDb = Substitute.For<IDatabase>();
        redisDb.StringGetAsync(Arg.Any<RedisKey[]>(), Arg.Any<CommandFlags>())
               .Returns(_ => Task.FromResult(redisValues));

        IConnectionMultiplexer redis = Substitute.For<IConnectionMultiplexer>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(redisDb);

        return new GetPortfolioFeedHandler(_db, redis);
    }

    private async Task<Artist> SeedArtist(string slug, string email, IReadOnlyList<string> imageUrls)
    {
        Artist artist = new() { FirstName = slug, LastName = "Test", Email = email };
        artist.SetSlug(slug);
        _db.Artists.Add(artist);
        await _db.SaveChangesAsync();

        foreach (string url in imageUrls)
            _db.PortfolioImages.Add(new PortfolioImage { ArtistId = artist.Id, ImageUrl = url });
        await _db.SaveChangesAsync();

        return artist;
    }

    [Fact]
    public async Task Returns_images_for_artists_with_portfolio()
    {
        await SeedArtist("ana-lima", "a@x.com", ["img1.jpg", "img2.jpg"]);
        await SeedArtist("rui-costa", "r@x.com", ["img3.jpg", "img4.jpg"]);

        List<PortfolioImageResponse> result = await CreateSut().Handle(
            new GetPortfolioFeedQuery(1), CancellationToken.None);

        result.Should().NotBeEmpty();
        result.Select(r => r.ArtistSlug).Distinct().Should().HaveCount(2);
    }

    [Fact]
    public async Task Returns_all_images_for_artist_with_large_portfolio()
    {
        await SeedArtist("maria-santos", "m@x.com", ["i1.jpg", "i2.jpg", "i3.jpg", "i4.jpg", "i5.jpg"]);

        List<PortfolioImageResponse> result = await CreateSut().Handle(
            new GetPortfolioFeedQuery(1, 10), CancellationToken.None);

        result.Where(r => r.ArtistSlug == "maria-santos").Should().HaveCount(5);
    }

    [Fact]
    public async Task Excludes_soft_deleted_artist()
    {
        // The template excluded an artist whose studio was inactive; studios went with tenancy (P2).
        await SeedArtist("joao-silva", "j@x.com", ["img.jpg"]);
        Artist gone = await SeedArtist("pedro-lopes", "p@x.com", ["img2.jpg"]);
        gone.DeletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        List<PortfolioImageResponse> result = await CreateSut().Handle(
            new GetPortfolioFeedQuery(1), CancellationToken.None);

        result.Should().OnlyContain(r => r.ArtistSlug == "joao-silva");
    }

    [Fact]
    public async Task Excludes_artist_with_no_portfolio_images()
    {
        await SeedArtist("alice-ferreira", "af@x.com", ["img.jpg"]);
        // Bob has no portfolio images
        Artist bob = new() { FirstName = "Bob", LastName = "Rodrigues", Email = "br@x.com" };
        bob.SetSlug("bob-rodrigues");
        _db.Artists.Add(bob);
        await _db.SaveChangesAsync();

        List<PortfolioImageResponse> result = await CreateSut().Handle(
            new GetPortfolioFeedQuery(1), CancellationToken.None);

        result.Should().OnlyContain(r => r.ArtistSlug == "alice-ferreira");
    }

    [Fact]
    public async Task Pagination_skips_correctly()
    {
        for (int i = 0; i < 10; i++)
            await SeedArtist($"artist-{i}", $"a{i}@x.com", [$"img{i}.jpg"]);

        List<PortfolioImageResponse> page1 = await CreateSut().Handle(
            new GetPortfolioFeedQuery(1, 5), CancellationToken.None);

        List<PortfolioImageResponse> page2 = await CreateSut().Handle(
            new GetPortfolioFeedQuery(2, 5), CancellationToken.None);

        page1.Should().HaveCount(5);
        page2.Should().HaveCount(5);
        page1.Select(r => r.ImageUrl).Should().NotIntersectWith(page2.Select(r => r.ImageUrl));
    }

    [Fact]
    public async Task Returns_empty_when_no_artists_have_portfolio()
    {
        List<PortfolioImageResponse> result = await CreateSut().Handle(
            new GetPortfolioFeedQuery(1), CancellationToken.None);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task Search_matches_style_substring()
    {
        Artist artist = await SeedArtist("ana-lima", "a@x.com", []);
        _db.PortfolioImages.Add(new PortfolioImage { ArtistId = artist.Id, ImageUrl = "img.jpg", Style = "blackwork" });
        await _db.SaveChangesAsync();

        List<PortfolioImageResponse> result = await CreateSut().Handle(
            new GetPortfolioFeedQuery(1, Search: "black"), CancellationToken.None);

        result.Should().OnlyContain(r => r.ArtistSlug == "ana-lima");
    }

    [Fact]
    public async Task Search_matches_artist_name_case_insensitively()
    {
        await SeedArtist("ana-lima", "a@x.com", ["img.jpg"]);
        await SeedArtist("rui-costa", "r@x.com", ["img2.jpg"]);

        List<PortfolioImageResponse> result = await CreateSut().Handle(
            new GetPortfolioFeedQuery(1, Search: "LIMA"), CancellationToken.None);

        result.Should().OnlyContain(r => r.ArtistSlug == "ana-lima");
    }

    [Fact]
    public async Task Search_composes_with_style_filter_as_AND()
    {
        Artist artist = await SeedArtist("ana-lima", "a@x.com", []);
        _db.PortfolioImages.Add(new PortfolioImage { ArtistId = artist.Id, ImageUrl = "img1.jpg", Style = "japanese" });
        _db.PortfolioImages.Add(new PortfolioImage { ArtistId = artist.Id, ImageUrl = "img2.jpg", Style = "blackwork" });
        await _db.SaveChangesAsync();

        List<PortfolioImageResponse> result = await CreateSut().Handle(
            new GetPortfolioFeedQuery(1, Style: "japanese", Search: "lima"), CancellationToken.None);

        result.Should().ContainSingle(r => r.ImageUrl == "img1.jpg");
    }

    [Fact]
    public async Task Blank_search_behaves_identically_to_no_search()
    {
        await SeedArtist("ana-lima", "a@x.com", ["img1.jpg"]);
        await SeedArtist("rui-costa", "r@x.com", ["img2.jpg"]);

        List<PortfolioImageResponse> withoutSearch = await CreateSut().Handle(
            new GetPortfolioFeedQuery(1), CancellationToken.None);

        List<PortfolioImageResponse> withBlankSearch = await CreateSut().Handle(
            new GetPortfolioFeedQuery(1, Search: "   "), CancellationToken.None);

        withBlankSearch.Select(r => r.ArtistSlug).Should()
            .BeEquivalentTo(withoutSearch.Select(r => r.ArtistSlug));
    }

    [Fact]
    public async Task Category_filter_returns_only_matching_images()
    {
        Artist artist = await SeedArtist("ana-lima", "a@x.com", []);
        _db.PortfolioImages.Add(new PortfolioImage { ArtistId = artist.Id, ImageUrl = "fresh.jpg", Category = "fresh" });
        _db.PortfolioImages.Add(new PortfolioImage { ArtistId = artist.Id, ImageUrl = "design.jpg", Category = "design" });
        await _db.SaveChangesAsync();

        List<PortfolioImageResponse> result = await CreateSut().Handle(
            new GetPortfolioFeedQuery(1, Category: "fresh"), CancellationToken.None);

        result.Should().ContainSingle(r => r.ImageUrl == "fresh.jpg");
    }

    [Fact]
    public async Task Category_and_style_filters_compose_as_AND()
    {
        Artist artist = await SeedArtist("ana-lima", "a@x.com", []);
        _db.PortfolioImages.Add(new PortfolioImage { ArtistId = artist.Id, ImageUrl = "match.jpg", Style = "japanese", Category = "healed" });
        _db.PortfolioImages.Add(new PortfolioImage { ArtistId = artist.Id, ImageUrl = "wrong-category.jpg", Style = "japanese", Category = "fresh" });
        _db.PortfolioImages.Add(new PortfolioImage { ArtistId = artist.Id, ImageUrl = "wrong-style.jpg", Style = "blackwork", Category = "healed" });
        await _db.SaveChangesAsync();

        List<PortfolioImageResponse> result = await CreateSut().Handle(
            new GetPortfolioFeedQuery(1, Style: "japanese", Category: "healed"), CancellationToken.None);

        result.Should().ContainSingle(r => r.ImageUrl == "match.jpg");
    }

    [Fact]
    public async Task No_category_filter_returns_all_categories_including_uncategorized()
    {
        Artist artist = await SeedArtist("ana-lima", "a@x.com", []);
        _db.PortfolioImages.Add(new PortfolioImage { ArtistId = artist.Id, ImageUrl = "fresh.jpg", Category = "fresh" });
        _db.PortfolioImages.Add(new PortfolioImage { ArtistId = artist.Id, ImageUrl = "uncategorized.jpg", Category = null });
        await _db.SaveChangesAsync();

        List<PortfolioImageResponse> result = await CreateSut().Handle(
            new GetPortfolioFeedQuery(1), CancellationToken.None);

        result.Should().HaveCount(2);
    }
}
