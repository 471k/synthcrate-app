using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Domain.Entities;
using SynthCrate.Infrastructure.Persistence;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// One global catalog (P2): no query filter scopes rows to a tenant. The template's TenantQueryFilterTests proved a
/// studio could not see another studio's artists; that isolation is gone on purpose, and access to an owned row is
/// checked by OwnershipGuard instead. Only the soft-delete half of each filter remains (SoftDeleteFilterTests).
/// </summary>
[Collection("Database")]
public class GlobalCatalogFilterTests(DatabaseFixture fixture)
{
    [Fact]
    public async Task Artists_AreVisibleToAnyContext_WithNoTenantFilter()
    {
        Guid marker = Guid.NewGuid();
        await using (AppDbContext seed = fixture.CreateDbContext())
        {
            seed.Artists.Add(new Artist { FirstName = "Global", LastName = marker.ToString("N")[..10], Email = $"{marker}@artist.test" });
            seed.Artists.Add(new Artist { FirstName = "Global", LastName = "Two", Email = $"{marker}-2@artist.test", UserId = Guid.NewGuid() });
            await seed.SaveChangesAsync();
        }

        await using AppDbContext ctx = fixture.CreateDbContext();
        List<Artist> result = await ctx.Artists.Where(a => a.Email.StartsWith(marker.ToString())).ToListAsync();

        result.Should().HaveCount(2);
    }

    [Fact]
    public void TheModel_HasNoFilterOnAnyEntityExceptSoftDelete()
    {
        // Every remaining filter reads only DeletedAt (extraction 2.1 item 6). A filter mentioning a studio or tenant
        // would mean tenancy crept back in.
        using AppDbContext ctx = fixture.CreateDbContext();
        // EF Core 10 replaced GetQueryFilter() with named filters; GetDeclaredQueryFilters() returns every filter,
        // named or not, so a second (e.g. tenant) filter added under a name can't slip past this check.
        List<string> filters = ctx.Model.GetEntityTypes()
            .SelectMany(e => e.GetDeclaredQueryFilters())
            .Select(f => f.Expression!.ToString())
            .ToList();

        filters.Should().NotBeEmpty();
        filters.Should().OnlyContain(f => f.Contains("DeletedAt") && !f.Contains("StudioId") && !f.Contains("tenant"),
            "the tenant half of every filter was removed in P2");
    }
}
