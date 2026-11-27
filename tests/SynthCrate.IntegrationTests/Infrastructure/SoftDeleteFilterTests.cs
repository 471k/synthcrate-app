using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Domain.Entities;
using SynthCrate.Infrastructure.Persistence;

namespace SynthCrate.IntegrationTests.Infrastructure;

[Collection("Database")]
public class SoftDeleteFilterTests(DatabaseFixture fixture)
{
    [Fact]
    public async Task Artist_WithDeletedAt_IsExcludedFromNormalQuery()
    {
        await using AppDbContext seedCtx = fixture.CreateDbContext();

        Artist artist = new()
        {
            FirstName = "Deleted",
            LastName = "Artist",
            Email = $"{Guid.NewGuid()}@artist.com",
            DeletedAt = DateTime.UtcNow
        };
        seedCtx.Artists.Add(artist);
        await seedCtx.SaveChangesAsync();

        await using AppDbContext ctx = fixture.CreateDbContext();
        bool exists = await ctx.Artists.AnyAsync(a => a.Id == artist.Id);

        exists.Should().BeFalse();
    }

}
