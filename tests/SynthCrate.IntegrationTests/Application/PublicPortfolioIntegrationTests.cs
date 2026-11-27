using Microsoft.EntityFrameworkCore;
using FluentAssertions;
using SynthCrate.Application.Public.Queries;
using SynthCrate.Contracts.Responses.Public;
using SynthCrate.Domain.Entities;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Application;

[Collection("Database")]
public class PublicPortfolioIntegrationTests(DatabaseFixture fixture)
{
    // ── GetPublicStudio ──────────────────────────────────────────────────────────

    // ── GetPublicArtist ──────────────────────────────────────────────────────────

    [Fact]
    public async Task GetPublicArtist_KnownSlug_ReturnsResponse()
    {
        Studio studio = await SeedStudio(isActive: true);
        Artist artist = await SeedArtist(studio.Id, "jane-doe");

        await using AppDbContext db = fixture.CreateDbContext();
        GetPublicArtistHandler handler = new(db);
        PublicArtistResponse? result = await handler.Handle(new GetPublicArtistQuery("jane-doe", null), default);

        result.Should().NotBeNull();
        result!.ArtistId.Should().Be(artist.Id);
    }

    [Fact]
    public async Task GetPublicArtist_UnknownSlug_ReturnsNull()
    {
        await using AppDbContext db = fixture.CreateDbContext();
        GetPublicArtistHandler handler = new(db);
        PublicArtistResponse? result = await handler.Handle(new GetPublicArtistQuery("no-such-artist", null), default);

        result.Should().BeNull();
    }

    [Fact]
    public async Task GetPublicArtist_SoftDeletedArtist_ReturnsNull()
    {
        // The template hid an artist whose studio was inactive; studios went with tenancy (P2).
        Studio studio = await SeedStudio(isActive: true);
        Artist gone = await SeedArtist(studio.Id, "orphan-artist");
        await using (AppDbContext del = fixture.CreateDbContext())
        {
            Artist row = await del.Artists.SingleAsync(a => a.Id == gone.Id);
            row.DeletedAt = DateTime.UtcNow;
            await del.SaveChangesAsync();
        }

        await using AppDbContext db = fixture.CreateDbContext();
        GetPublicArtistHandler handler = new(db);
        PublicArtistResponse? result = await handler.Handle(new GetPublicArtistQuery("orphan-artist", null), default);

        result.Should().BeNull();
    }

    [Fact]
    public async Task GetPublicArtist_WithPortfolioImages_ReturnsThem()
    {
        Studio studio = await SeedStudio(isActive: true);
        Artist artist = await SeedArtist(studio.Id, "gallery-artist", portfolioImages: ["https://cdn.example.com/1.jpg", "https://cdn.example.com/2.jpg"]);

        await using AppDbContext db = fixture.CreateDbContext();
        GetPublicArtistHandler handler = new(db);
        PublicArtistResponse? result = await handler.Handle(new GetPublicArtistQuery("gallery-artist", null), default);

        result!.PortfolioImages.Should().HaveCount(2);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────

    private async Task<Studio> SeedStudio(bool isActive)
    {
        await using AppDbContext seed = fixture.CreateDbContext();
        Studio studio = new()
        {
            Name = "Portfolio Studio",
            Slug = "portfolio-" + Guid.NewGuid().ToString("N")[..8],
            City = "Lisboa",
            IsActive = isActive,
        };
        seed.Studios.Add(studio);
        await seed.SaveChangesAsync();
        return studio;
    }

    private async Task<Artist> SeedArtist(Guid studioId, string slug, List<string>? portfolioImages = null)
    {
        await using AppDbContext seed = fixture.CreateDbContext();
        Artist artist = new()
        {
            FirstName = "Jane",
            LastName = "Doe",
            Email = $"{slug}@test.com",
        };
        artist.SetSlug(slug);
        seed.Artists.Add(artist);
        await seed.SaveChangesAsync();

        if (portfolioImages is { Count: > 0 })
        {
            foreach (string url in portfolioImages)
            {
                seed.PortfolioImages.Add(new PortfolioImage
                {
                    ArtistId = artist.Id,
                    ImageUrl = url,
                });
            }
            await seed.SaveChangesAsync();
        }

        return artist;
    }
}
