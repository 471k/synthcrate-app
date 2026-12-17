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

    private async Task<IHost> StartAsync(TimeProvider? clock = null) =>
        await ApiTestHost.StartAsync(fixture, e => e.MapCatalogEndpoints(), services =>
        {
            services.AddSingleton<ICatalogCache>(new RecordingCatalogCache());
            services.AddOptions<SeoOptions>();
            services.AddOptions<AiDetectionOptions>();
            if (clock is not null) services.AddSingleton(clock);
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
        row.Edit(row.Title, genreId, null, DateTime.UtcNow);
        db.Entry(row).Property(t => t.PublishedAt).CurrentValue = publishedAt;
        TrackProvenance provenance = await db.TrackProvenances.SingleAsync(p => p.TrackId == track.Id);
        if (vocals is null)
            db.TrackProvenances.Remove(provenance);
        else
            provenance.Declare(new ProvenanceDetails(generatorId ?? AiGeneratorSeed.Suno, false, "v1", null,
                ProvenanceParts.FromV1(vocals.Value, HumanEditing.None), "Pro", DownloadChannel.GeneratorWebsite, null), DateTime.UtcNow);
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

    // ── D53 (L5): the release-date filter ───────────────────────────────────────

    [Fact]
    public async Task Released_KeepsTheTracksPublishedInThePeriod_BoundariesIncluded()
    {
        string tag = Guid.NewGuid().ToString("N")[..8];
        Genre genre = new($"Released {tag}", $"released-{tag}");
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            db.Genres.Add(genre);
            await db.SaveChangesAsync();
        }
        DateTime now = Far.AddDays(400);
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Track today = await TrackAsync(artist, genre.Id, now.AddHours(-1), null, VocalsMode.Instrumental);
        Track weekEdge = await TrackAsync(artist, genre.Id, now.AddDays(-7), null, VocalsMode.Instrumental);
        Track pastWeek = await TrackAsync(artist, genre.Id, now.AddDays(-7).AddSeconds(-1), null, VocalsMode.Instrumental);
        Track monthEdge = await TrackAsync(artist, genre.Id, now.AddDays(-30), null, VocalsMode.Instrumental);
        Track pastMonth = await TrackAsync(artist, genre.Id, now.AddDays(-30).AddSeconds(-1), null, VocalsMode.Instrumental);
        Track yearEdge = await TrackAsync(artist, genre.Id, now.AddDays(-365), null, VocalsMode.Instrumental);
        Track pastYear = await TrackAsync(artist, genre.Id, now.AddDays(-365).AddSeconds(-1), null, VocalsMode.Instrumental);
        using IHost host = await StartAsync(new FixedClock(new DateTimeOffset(now)));
        using HttpClient client = host.GetTestServer().CreateClient();

        async Task<Guid[]> IdsAsync(string released)
        {
            PublicTrackListResponse list = await ListAsync(client, $"genre={genre.Slug}&pageSize=50{released}");
            list.TotalCount.Should().Be(list.Tracks.Count);
            return list.Tracks.Select(t => t.Id).ToArray();
        }

        (await IdsAsync("&released=7d")).Should().Equal(today.Id, weekEdge.Id);
        (await IdsAsync("&released=30d")).Should().Equal(today.Id, weekEdge.Id, pastWeek.Id, monthEdge.Id);
        (await IdsAsync("&released=365d")).Should().Equal(today.Id, weekEdge.Id, pastWeek.Id, monthEdge.Id, pastMonth.Id, yearEdge.Id);
        (await IdsAsync("")).Should().Equal(today.Id, weekEdge.Id, pastWeek.Id, monthEdge.Id, pastMonth.Id, yearEdge.Id, pastYear.Id);
        (await IdsAsync("&released=30d&sort=oldest")).Should().Equal(monthEdge.Id, pastWeek.Id, weekEdge.Id, today.Id);
    }

    [Theory]
    [InlineData("1d")]
    [InlineData("7D")]
    [InlineData("week")]
    [InlineData("-7d")]
    public async Task Released_IsA422_ForAnythingButTheThreePeriods(string released)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await client.GetAsync($"/api/v1/tracks?released={released}")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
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

    /// <summary>
    /// D24 DP4: four tracks in a fresh genre. Charlie (oldest, human vocals), Alpha and Bravo published at the same moment
    /// (instrumental and human vocals), and a second Bravo (newest, instrumental), so both the date and the title sorts
    /// need the id tie-break.
    /// </summary>
    private async Task<(Genre Genre, Track Charlie, Track Alpha, Track Bravo, Track Bravo2)> SeedSortAsync()
    {
        string tag = Guid.NewGuid().ToString("N")[..8];
        Genre genre = new($"Sort {tag}", $"sort-{tag}");
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            db.Genres.Add(genre);
            await db.SaveChangesAsync();
        }
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Track charlie = await TrackAsync(artist, genre.Id, Far.AddMinutes(1), null, VocalsMode.HumanVocals);
        Track alpha = await TrackAsync(artist, genre.Id, Far.AddMinutes(2), null, VocalsMode.Instrumental);
        Track bravo = await TrackAsync(artist, genre.Id, Far.AddMinutes(2), null, VocalsMode.HumanVocals);
        Track bravo2 = await TrackAsync(artist, genre.Id, Far.AddMinutes(3), null, VocalsMode.Instrumental);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            foreach ((Track t, string title) in new[] { (charlie, "Charlie"), (alpha, "Alpha"), (bravo, "Bravo"), (bravo2, "Bravo") })
            {
                Track row = await db.Tracks.SingleAsync(x => x.Id == t.Id);
                row.Edit(title, genre.Id, null, DateTime.UtcNow);
            }
            await db.SaveChangesAsync();
        }
        return (genre, charlie, alpha, bravo, bravo2);
    }

    /// <summary>Ids are stored as <c>char(36)</c>, so the database's tie-break is the ordinal order of the string form.</summary>
    private static Guid[] ById(bool descending, params Track[] tied) =>
        (descending ? tied.OrderByDescending(t => t.Id.ToString(), StringComparer.Ordinal) : tied.OrderBy(t => t.Id.ToString(), StringComparer.Ordinal))
            .Select(t => t.Id).ToArray();

    [Fact]
    public async Task EachSort_OrdersTheList_WithTheIdBreakingTies()
    {
        (Genre g, Track charlie, Track alpha, Track bravo, Track bravo2) = await SeedSortAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        Guid[] newest = [bravo2.Id, .. ById(true, alpha, bravo), charlie.Id];
        (await ListAsync(client, $"genre={g.Slug}")).Tracks.Select(t => t.Id).Should().Equal(newest);
        (await ListAsync(client, $"genre={g.Slug}&sort=newest")).Tracks.Select(t => t.Id).Should().Equal(newest);
        (await ListAsync(client, $"genre={g.Slug}&sort=oldest")).Tracks.Select(t => t.Id).Should().Equal([charlie.Id, .. ById(false, alpha, bravo), bravo2.Id]);
        (await ListAsync(client, $"genre={g.Slug}&sort=title")).Tracks.Select(t => t.Id).Should().Equal([alpha.Id, .. ById(false, bravo, bravo2), charlie.Id]);

        // Paging follows the chosen order.
        PublicTrackListResponse page2 = await ListAsync(client, $"genre={g.Slug}&sort=title&pageSize=2&page=2");
        page2.Tracks.Select(t => t.Id).Should().Equal(ById(false, bravo, bravo2)[1], charlie.Id);
        page2.TotalCount.Should().Be(4);
    }

    [Fact]
    public async Task Sort_CombinesWithFilters_AndAHiddenTrackStaysOutUnderEverySort()
    {
        (Genre g, Track charlie, Track alpha, Track bravo, Track bravo2) = await SeedSortAsync();
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track hidden = await db.Tracks.SingleAsync(t => t.Id == bravo2.Id);
            hidden.Hide("seed", DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ListAsync(client, $"genre={g.Slug}&vocals=HumanVocals&sort=title")).Tracks.Select(t => t.Id).Should().Equal(bravo.Id, charlie.Id);
        (await ListAsync(client, $"genre={g.Slug}&vocals=HumanVocals&sort=oldest")).Tracks.Select(t => t.Id).Should().Equal(charlie.Id, bravo.Id);
        foreach (string sort in new[] { "newest", "oldest", "title" })
        {
            PublicTrackListResponse list = await ListAsync(client, $"genre={g.Slug}&sort={sort}");
            list.Tracks.Select(t => t.Id).Should().NotContain(bravo2.Id).And.Contain([alpha.Id, bravo.Id, charlie.Id]);
            list.TotalCount.Should().Be(3);
            // D58 (PD132): the rows that are shown carry their five part origins; the hidden one is still absent.
            list.Tracks.Should().AllSatisfy(t => t.PartOrigins.Should().MatchRegex("^[ASHN]{5}$"));
        }
    }

    [Fact]
    public async Task AnUnknownSort_Is422()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        // Validation failures are 422 across the app (the D24 spec said 400; the app's convention wins).
        (await client.GetAsync("/api/v1/tracks?sort=bogus")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await client.GetAsync("/api/v1/tracks?sort=Newest")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await client.GetAsync("/api/v1/tracks?sort=plays")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    /// <summary>
    /// D37 AI1. In the seeded world, SynthX (AI vocals) and InstrumentalChild are Fully AI, HumanX (human vocals) is
    /// AI-assisted, and NoProvenance has no label.
    /// </summary>
    [Fact]
    public async Task TheAiInvolvementFilter_KeepsOnlyThatLabel_AndLeavesOutTracksWithoutProvenance()
    {
        World w = await SeedAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ListAsync(client, $"genre={w.Parent.Slug}&classification=FullyAi")).Tracks.Select(t => t.Id)
            .Should().Equal(w.SynthX.Id, w.InstrumentalChild.Id);
        PublicTrackListResponse assisted = await ListAsync(client, $"genre={w.Parent.Slug}&classification=aiassisted");
        assisted.Tracks.Select(t => t.Id).Should().Equal(w.HumanX.Id);
        assisted.TotalCount.Should().Be(1);
        assisted.Tracks.Single().AiClassification.Should().Be(nameof(AiClassification.AiAssisted));

        foreach (string classification in new[] { "FullyAi", "AiAssisted" })
            (await ListAsync(client, $"genre={w.Parent.Slug}&classification={classification}")).Tracks.Select(t => t.Id)
                .Should().NotContain(w.NoProvenance.Id);

        PublicTrackListResponse anywhere = await ListAsync(client, "classification=FULLYAI&pageSize=50");
        anywhere.Tracks.Should().OnlyContain(t => t.AiClassification == nameof(AiClassification.FullyAi));
    }

    [Fact]
    public async Task TheAiInvolvementFilter_CombinesWithGenreVocalsGeneratorAndSort()
    {
        World w = await SeedAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ListAsync(client, $"genre={w.Child.Slug}&classification=FullyAi")).Tracks.Select(t => t.Id).Should().Equal(w.InstrumentalChild.Id);
        (await ListAsync(client, $"genre={w.Parent.Slug}&vocals=SyntheticVocals&classification=FullyAi")).Tracks.Select(t => t.Id)
            .Should().Equal(w.SynthX.Id);
        (await ListAsync(client, $"genre={w.Parent.Slug}&vocals=HumanVocals&classification=FullyAi")).Tracks.Should().BeEmpty();
        (await ListAsync(client, $"generator={w.Generator.Slug}&classification=AiAssisted")).Tracks.Select(t => t.Id).Should().Equal(w.HumanX.Id);
        (await ListAsync(client, $"genre={w.Parent.Slug}&classification=FullyAi&sort=oldest")).Tracks.Select(t => t.Id)
            .Should().Equal(w.InstrumentalChild.Id, w.SynthX.Id);
    }

    [Fact]
    public async Task TheAiInvolvementFilter_Is422ForAnUnknownName_AndATakenDownTrackStaysOut()
    {
        World w = await SeedAsync();
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track down = await db.Tracks.SingleAsync(t => t.Id == w.SynthX.Id);
            down.TakeDown(Guid.NewGuid(), DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        using HttpResponseMessage human = await client.GetAsync("/api/v1/tracks?classification=Human");
        human.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        // PD91 (D48): the message names the filter as the page does, "AI use".
        (await human.Content.ReadAsStringAsync()).Should().Contain("Unknown AI use filter.");
        (await client.GetAsync("/api/v1/tracks?classification=x")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        PublicTrackListResponse fully = await ListAsync(client, $"genre={w.Parent.Slug}&classification=FullyAi");
        fully.Tracks.Select(t => t.Id).Should().Equal(w.InstrumentalChild.Id);
        fully.TotalCount.Should().Be(1);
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
