using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.AiDetection;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Seo;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Provenance;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Persistence.Configurations;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// UX4 against a real database: <c>GET /api/v1/tracks</c> as the `/discover` browse list, with genre (incl. direct
/// children), generator and vocals filters, alone and combined, stable paging with a correct total, 404 for an unknown
/// genre or generator, 422 for a bad vocals name or page size, and tracks without provenance left out under the
/// generator and vocals filters. The shared database holds other tests' tracks, so each test filters on a genre and a
/// generator it creates.
/// </summary>
[Collection("Database")]
public class PublicTrackBrowseEndpointTests(DatabaseFixture fixture)
{
    private static readonly DateTime Far = new(2098, 3, 1, 0, 0, 0, DateTimeKind.Utc);

    private async Task<IHost> StartAsync() =>
        await ApiTestHost.StartAsync(fixture, e => e.MapCatalogEndpoints(), services =>
        {
            services.AddSingleton<ICatalogCache>(new RecordingCatalogCache());
            services.AddOptions<SeoOptions>();
            services.AddOptions<AiDetectionOptions>();
        });

    private sealed record World(Genre Parent, Genre Child, AiGenerator Generator, Track SynthX, Track InstrumentalChild, Track HumanX, Track NoProvenance);

    private async Task<World> SeedAsync()
    {
        string tag = Guid.NewGuid().ToString("N")[..8];
        Genre parent = new($"Browse {tag}", $"browse-{tag}");
        Genre child = new($"Browse {tag} Child", $"browse-{tag}-child", parent.Id);
        AiGenerator generator = new($"Gen {tag}", $"gen-{tag}", 999);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            db.Genres.AddRange(parent, child);
            db.AiGenerators.Add(generator);
            await db.SaveChangesAsync();
        }
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Track synthX = await TrackAsync(artist, parent.Id, Far.AddMinutes(4), generator.Id, VocalsMode.SyntheticVocals);
        Track instrumentalChild = await TrackAsync(artist, child.Id, Far.AddMinutes(3), null, VocalsMode.Instrumental);
        Track humanX = await TrackAsync(artist, parent.Id, Far.AddMinutes(2), generator.Id, VocalsMode.HumanVocals);
        Track noProvenance = await TrackAsync(artist, parent.Id, Far.AddMinutes(1), null, null);
        return new World(parent, child, generator, synthX, instrumentalChild, humanX, noProvenance);
    }

    /// <summary>A published track in a genre; <paramref name="vocals"/> null removes its provenance row after publishing.</summary>
    private async Task<Track> TrackAsync(Artist artist, Guid genreId, DateTime publishedAt, Guid? generatorId, VocalsMode? vocals)
    {
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        await using AppDbContext db = fixture.CreateDbContext();
        Track row = await db.Tracks.SingleAsync(t => t.Id == track.Id);
        row.Edit(row.Title, genreId, DateTime.UtcNow);
        db.Entry(row).Property(t => t.PublishedAt).CurrentValue = publishedAt;
        TrackProvenance provenance = await db.TrackProvenances.SingleAsync(p => p.TrackId == track.Id);
        if (vocals is null)
            db.TrackProvenances.Remove(provenance);
        else
            provenance.Declare(new ProvenanceDetails(generatorId ?? AiGeneratorSeed.Suno, false, "v1", null, vocals.Value, HumanEditing.None, null), DateTime.UtcNow);
        await db.SaveChangesAsync();
        return track;
    }

    private static async Task<PublicTrackListResponse> ListAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<PublicTrackListResponse>($"/api/v1/tracks?{query}"))!;

    [Fact]
    public async Task EachFilter_AloneAndCombined_NarrowsTheList_AndAGenreIncludesItsDirectChildren()
    {
        World w = await SeedAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        PublicTrackListResponse genre = await ListAsync(client, $"genre={w.Parent.Slug}&pageSize=50");
        genre.Tracks.Select(t => t.Id).Should().Equal(w.SynthX.Id, w.InstrumentalChild.Id, w.HumanX.Id, w.NoProvenance.Id);
        genre.TotalCount.Should().Be(4);

        (await ListAsync(client, $"genre={w.Child.Slug}")).Tracks.Select(t => t.Id).Should().Equal(w.InstrumentalChild.Id);
        (await ListAsync(client, $"generator={w.Generator.Slug}")).Tracks.Select(t => t.Id).Should().Equal(w.SynthX.Id, w.HumanX.Id);
        (await ListAsync(client, $"genre={w.Parent.Slug}&vocals=HumanVocals")).Tracks.Select(t => t.Id).Should().Equal(w.HumanX.Id);
        (await ListAsync(client, $"genre={w.Parent.Slug}&generator={w.Generator.Slug}&vocals=SyntheticVocals")).Tracks
            .Select(t => t.Id).Should().Equal(w.SynthX.Id);

        PublicTrackListResponse vocalsAlone = await ListAsync(client, "vocals=instrumental&pageSize=50");
        vocalsAlone.Tracks.Select(t => t.Id).Should().Contain(w.InstrumentalChild.Id).And.NotContain([w.SynthX.Id, w.HumanX.Id]);
    }

    [Fact]
    public async Task ATrackWithoutProvenance_IsLeftOut_WheneverGeneratorOrVocalsIsSet()
    {
        World w = await SeedAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ListAsync(client, $"genre={w.Parent.Slug}")).Tracks.Select(t => t.Id).Should().Contain(w.NoProvenance.Id);
        foreach (string vocals in new[] { "Instrumental", "SyntheticVocals", "HumanVocals", "MixedVocals" })
            (await ListAsync(client, $"genre={w.Parent.Slug}&vocals={vocals}")).Tracks.Select(t => t.Id).Should().NotContain(w.NoProvenance.Id);
        (await ListAsync(client, $"genre={w.Parent.Slug}&generator=suno")).Tracks.Select(t => t.Id).Should().NotContain(w.NoProvenance.Id);
    }

    [Fact]
    public async Task Paging_IsStable_AndTheTotalIsRightOnEveryPage()
    {
        World w = await SeedAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        PublicTrackListResponse first = await ListAsync(client, $"genre={w.Parent.Slug}&pageSize=3&page=1");
        PublicTrackListResponse second = await ListAsync(client, $"genre={w.Parent.Slug}&pageSize=3&page=2");
        PublicTrackListResponse beyond = await ListAsync(client, $"genre={w.Parent.Slug}&pageSize=3&page=3");

        first.Tracks.Should().HaveCount(3);
        second.Tracks.Should().HaveCount(1);
        beyond.Tracks.Should().BeEmpty();
        new[] { first, second, beyond }.Should().OnlyContain(p => p.TotalCount == 4 && p.PageSize == 3);
        (first.Page, second.Page).Should().Be((1, 2));
        first.Tracks.Concat(second.Tracks).Select(t => t.Id).Should().Equal(w.SynthX.Id, w.InstrumentalChild.Id, w.HumanX.Id, w.NoProvenance.Id);
    }

    [Fact]
    public async Task UnknownSlugsAre404_AndBadParametersAre422()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await client.GetAsync("/api/v1/tracks?genre=no-such-genre")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync("/api/v1/tracks?generator=no-such-generator")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        // The app answers validation failures with 422, as every other read does.
        (await client.GetAsync("/api/v1/tracks?vocals=Shouting")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await client.GetAsync("/api/v1/tracks?pageSize=0")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await client.GetAsync("/api/v1/tracks?pageSize=51")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await client.GetAsync("/api/v1/tracks?page=0")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task AnInactiveGenerator_StillFilters()
    {
        World w = await SeedAsync();
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            AiGenerator g = await db.AiGenerators.SingleAsync(x => x.Id == w.Generator.Id);
            g.Update(g.Name, isActive: false, g.SortOrder);
            await db.SaveChangesAsync();
        }
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ListAsync(client, $"generator={w.Generator.Slug}")).Tracks.Select(t => t.Id).Should().Equal(w.SynthX.Id, w.HumanX.Id);
    }
}
