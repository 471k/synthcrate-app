using Amazon.S3;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Jobs;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// The reader on the real, filter-configured context under a job's conditions (no tenant set). FakeDbContext
/// applies no query filters, so only this proves the tenant filter and the soft-delete filter are bypassed:
/// under the filters, every object would look unreferenced and the sweep would delete live files.
/// </summary>
[Collection("Database")]
public class StoredObjectReferenceReaderIntegrationTests(DatabaseFixture fixture)
{
    private const string Address = "https://media.example.com";

    private static R2Service R2() => new(Substitute.For<IAmazonS3>(), Options.Create(new R2Options
    {
        BucketName = "test-bucket",
        PublicUrl = Address,
    }));

    [Fact]
    public async Task Sweep_UnderJobConditions_NeverCountsAReferencedObjectAsAnOrphan()
    {
        Guid studio = Guid.NewGuid();
        string referenced = $"{studio}/portfolio/{Guid.NewGuid()}.jpg";
        string orphan = $"{studio}/portfolio/{Guid.NewGuid()}.jpg";
        string young = $"{studio}/portfolio/{Guid.NewGuid()}.jpg";
        await using (AppDbContext seed = fixture.CreateDbContext())
        {
            Artist artist = new() { FirstName = "A", LastName = "B", Email = $"{Guid.NewGuid()}@test.com" };
            seed.Artists.Add(artist);
            await seed.SaveChangesAsync();
            seed.PortfolioImages.Add(new PortfolioImage { ArtistId = artist.Id, ImageUrl = $"{Address}/{referenced}" });
            await seed.SaveChangesAsync();
        }

        // The URL methods come from the real R2Service; only the listing is faked.
        R2Service real = R2();
        IR2Service r2 = Substitute.For<IR2Service>();
        r2.IsR2Url(Arg.Any<string>()).Returns(ci => real.IsR2Url(ci.Arg<string>()));
        r2.TryGetObjectKey(Arg.Any<string>()).Returns(ci => real.TryGetObjectKey(ci.Arg<string>()));
        DateTime old = DateTime.UtcNow.AddDays(-30);
        r2.ListAllExceptAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(new List<R2ObjectInfo>
        {
            new(referenced, old, 100),
            new(orphan, old, 200),
            new(young, DateTime.UtcNow.AddHours(-1), 300),
        });
        ListLogger<OrphanedObjectSweepJob> logger = new();

        await using AppDbContext job = fixture.CreateDbContext();
        await new OrphanedObjectSweepJob(r2, new StoredObjectReferenceReader(job, r2), TimeProvider.System,
            Options.Create(new OrphanedObjectSweepOptions()), logger).RunAsync();

        logger.Messages(Microsoft.Extensions.Logging.LogLevel.Information).Should().Contain(m =>
            m.Contains($"would delete 1 object(s), 200 bytes, owner {studio}, area portfolio"));
        await r2.DidNotReceive().DeleteAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await r2.DidNotReceive().CopyAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
