using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Infrastructure.Persistence;

namespace SynthCrate.IntegrationTests.Infrastructure;

[Collection("Database")]
public class SchemaConstraintTests(DatabaseFixture fixture)
{
    // ── Client email unique per tenant ─────────────────────────────────────────

    [Fact]
    public async Task Studio_DuplicateSlug_ThrowsDbUpdateException()
    {
        string slug = $"studio-{Guid.NewGuid():N}".Substring(0, 30);

        await using AppDbContext ctx1 = fixture.CreateDbContext();
        ctx1.Studios.Add(new Studio { Name = "Studio One", Slug = slug, City = "Lisbon" });
        await ctx1.SaveChangesAsync();

        await using AppDbContext ctx2 = fixture.CreateDbContext();
        ctx2.Studios.Add(new Studio { Name = "Studio Two", Slug = slug, City = "Porto" });

        Func<Task> act = () => ctx2.SaveChangesAsync();

        await act.Should().ThrowAsync<DbUpdateException>();
    }

}
