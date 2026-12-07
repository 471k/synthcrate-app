using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Catalog.Genres;
using SynthCrate.Application.Common.Behaviors;
using SynthCrate.Application.Seo;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Persistence.Configurations;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D50 P2 against a real database: the genre options list (anonymous, GS5), the admin genre endpoints (AdminOnly,
/// audited, GS2–GS4), the genre rules on track writes (GS1, GS7, GS7b; another creator gets 404), the publish rule
/// (GS6, PD101), the genre page's sub-genre filter and the 404 for a sub-genre's own page (GS5), and the cache keys a
/// genre change drops (F3).
/// </summary>
[Collection("Database")]
public class GenreEndpointTests(DatabaseFixture fixture)
{
    private const string Options = "/api/v1/catalog/genres";
    private const string Admin = "/api/v1/platform/genres";

    private async Task<(IHost Host, RecordingCatalogCache Cache, IJobScheduler Jobs)> StartAsync()
    {
        RecordingCatalogCache cache = new();
        IJobScheduler jobs = Substitute.For<IJobScheduler>();
        IHost host = await ApiTestHost.StartAsync(fixture, e =>
        {
            e.MapCreatorCatalogEndpoints();
            e.MapCatalogEndpoints();
            e.MapSeoEndpoints();
        }, services =>
        {
            IAppSettings settings = Substitute.For<IAppSettings>();
            settings.BaseUrl.Returns("https://synthcrate.test");
            services.AddSingleton(settings);
            services.AddSingleton<ICatalogCache>(cache);
            services.AddSingleton(jobs);
            services.AddScoped<CatalogChangeEffects>();
            services.AddOptions<SeoOptions>();
            services.AddScoped<SeoPayloadBuilder>();
            services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AuditLogBehavior<,>));
        });
        return (host, cache, jobs);
    }

    private static string Tag() => Guid.NewGuid().ToString("N")[..8];
    private static string AdminToken() => ApiTestHost.Token(Guid.NewGuid(), "admin");
    private static string TrackUrl(Guid id) => $"/api/v1/creator/tracks/{id}";

    private async Task<Genre> FamilyAsync(string name, bool active = true)
    {
        Genre family = new(name, GenreSlug.From(name));
        if (!active) family.SetActive(false);
        await using AppDbContext db = fixture.CreateDbContext();
        db.Genres.Add(family);
        await db.SaveChangesAsync();
        return family;
    }

    private async Task<Genre> SubGenreAsync(Genre family, string name, bool active = true)
    {
        Genre sub = new(name, GenreSlug.ForSubGenre(family.Slug, name), family.Id);
        if (!active) sub.SetActive(false);
        await using AppDbContext db = fixture.CreateDbContext();
        db.Genres.Add(sub);
        await db.SaveChangesAsync();
        return sub;
    }

    /// <summary>A track of <paramref name="artist"/>'s on its own release, published or processed, with this genre.</summary>
    private async Task<Track> TrackAsync(Artist artist, bool published, Guid? genreId = null, Guid? subGenreId = null)
    {
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishRelease: published, publishTrack: published);
        if (genreId is null && subGenreId is null) return track;
        await using AppDbContext db = fixture.CreateDbContext();
        Track row = await db.Tracks.SingleAsync(t => t.Id == track.Id);
        row.Edit(row.Title, genreId, subGenreId, DateTime.UtcNow);
        await db.SaveChangesAsync();
        return row;
    }

    private async Task<Track> ReloadAsync(Guid id)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.Tracks.AsNoTracking().SingleAsync(t => t.Id == id);
    }

    private async Task<Genre> ReloadGenreAsync(Guid id)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.Genres.AsNoTracking().SingleAsync(g => g.Id == id);
    }

    private async Task<List<AuditLogEntry>> AuditAsync(Guid targetId)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.AuditLogEntries.AsNoTracking().Where(a => a.TargetId == targetId).OrderBy(a => a.CreatedAt).ToListAsync();
    }

    private static Task<HttpResponseMessage> PutTrackAsync(HttpClient client, string token, Guid id, string title, Guid? genreId, Guid? subGenreId) =>
        ApiTestHost.SendAsync(client, HttpMethod.Put, TrackUrl(id), token, new UpdateTrackRequest(title, genreId, subGenreId));

    private static async Task ShouldBe422Async(HttpResponseMessage response, string message)
    {
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(message);
    }

    // ── GET /api/v1/catalog/genres ───────────────────────────────────────────

    [Fact]
    public async Task TheOptionsList_IsAnonymous_Alphabetical_AndHoldsTheSeededListWithItsSubGenres()
    {
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await client.GetAsync(Options);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        GenreOptionsResponse body = (await response.Content.ReadFromJsonAsync<GenreOptionsResponse>())!;
        body.Items.Select(g => g.Name).Should().BeInAscendingOrder(StringComparer.InvariantCultureIgnoreCase);

        HashSet<Guid> seededFamilies = GenreSeed.Families.Select(f => f.Id).ToHashSet();
        body.Items.Where(g => seededFamilies.Contains(g.Id)).Select(g => g.Slug).Should().Equal(GenreSeed.Families.Select(f => f.Slug));
        // A sub-genre is never listed as a genre of its own.
        HashSet<Guid> seededSubGenres = GenreSeed.SubGenres.Select(s => s.Id).ToHashSet();
        body.Items.Should().NotContain(g => seededSubGenres.Contains(g.Id));

        GenreOptionResponse house = body.Items.Single(g => g.Id == GenreSeed.House);
        house.IsActive.Should().BeTrue();
        house.SubGenres.Select(s => s.Name).Should().Equal(
            "Bass House", "Deep House", "Funky House", "Jackin House", "Melodic House", "Organic House", "Progressive House", "Tech House");
        house.SubGenres.Single(s => s.Name == "Deep House").Slug.Should().Be("house-deep-house");
        body.Items.Single(g => g.Id == GenreSeed.Electro).SubGenres.Should().BeEmpty();
        body.Items.SelectMany(g => g.SubGenres).Count(s => seededSubGenres.Contains(s.Id)).Should().Be(37);
    }

    [Fact]
    public async Task TheOptionsList_CountsOnlyVisibleTracks_AndKeepsInactiveGenres()
    {
        string tag = Tag();
        Genre family = await FamilyAsync($"Count {tag}");
        Genre off = await FamilyAsync($"Count {tag} Off", active: false);
        Genre offSub = await SubGenreAsync(family, "Switched Off", active: false);
        Genre onSub = await SubGenreAsync(family, "Kept On");
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        await TrackAsync(artist, published: true, family.Id);
        await TrackAsync(artist, published: true, family.Id, onSub.Id);
        await TrackAsync(artist, published: false, family.Id); // processed, never published
        Track hidden = await TrackAsync(artist, published: true, family.Id);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            (await db.Tracks.SingleAsync(t => t.Id == hidden.Id)).Hide("test", DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        GenreOptionsResponse body = (await client.GetFromJsonAsync<GenreOptionsResponse>(Options))!;

        GenreOptionResponse counted = body.Items.Single(g => g.Id == family.Id);
        counted.VisibleTrackCount.Should().Be(2);
        counted.SubGenres.Select(s => (s.Name, s.IsActive)).Should().Equal(("Kept On", true), ("Switched Off", false));
        counted.SubGenres.Select(s => s.Id).Should().Equal(onSub.Id, offSub.Id);
        GenreOptionResponse inactive = body.Items.Single(g => g.Id == off.Id);
        inactive.IsActive.Should().BeFalse();
        inactive.VisibleTrackCount.Should().Be(0);
    }

    [Fact]
    public async Task TheOptionsList_CarriesThePublicReadRateLimit_AndTheAdminRoutesAreAdminOnly()
    {
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        EndpointDataSource source = host.Services.GetRequiredService<EndpointDataSource>();
        RouteEndpoint Of(string pattern, string method) => source.Endpoints.OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText == pattern && e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(method));

        RouteEndpoint options = Of(Options, "GET");
        options.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName.Should().Be("public-read");
        options.Metadata.GetMetadata<IAllowAnonymous>().Should().NotBeNull();

        foreach ((string pattern, string method) in new[] { (Admin, "GET"), (Admin, "POST"), (Admin + "/{id:guid}", "PUT") })
        {
            RouteEndpoint endpoint = Of(pattern, method);
            endpoint.Metadata.GetMetadata<IAllowAnonymous>().Should().BeNull($"{method} {pattern}");
            endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).Should().Contain("AdminOnly", $"{method} {pattern}");
        }
    }

    // ── Admin: /api/v1/platform/genres ───────────────────────────────────────

    [Fact]
    public async Task TheAdminRoutes_Answer401SignedOut_And403ToListenersAndCreators()
    {
        Genre family = await FamilyAsync($"Policy {Tag()}");
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        (HttpMethod Method, string Url, object? Body)[] calls =
        [
            (HttpMethod.Get, Admin, null),
            (HttpMethod.Post, Admin, new CreateGenreRequest("Not allowed")),
            (HttpMethod.Put, $"{Admin}/{family.Id}", new UpdateGenreRequest("Not allowed", false)),
        ];

        foreach ((HttpMethod method, string url, object? body) in calls)
        {
            (await ApiTestHost.SendAsync(client, method, url, null, body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"{method} {url}");
            foreach (string role in new[] { "listener", "creator" })
            {
                (await ApiTestHost.SendAsync(client, method, url, ApiTestHost.Token(Guid.NewGuid(), role), body))
                    .StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{method} {url} as {role}");
            }
        }

        Genre unchanged = await ReloadGenreAsync(family.Id);
        (unchanged.Name, unchanged.IsActive).Should().Be((family.Name, true));
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.Genres.AnyAsync(g => g.Name == "Not allowed")).Should().BeFalse();
    }

    [Fact]
    public async Task AnAdmin_CreatesRenamesAndSwitchesOffAGenre_TheSlugNeverChanges_AndEachStepIsAudited()
    {
        string tag = Tag();
        Guid adminId = Guid.NewGuid();
        string token = ApiTestHost.Token(adminId, "admin");
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage created = await ApiTestHost.SendAsync(client, HttpMethod.Post, Admin, token, new CreateGenreRequest($"  Trip {tag} & Hop  "));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        AdminGenreResponse genre = (await created.Content.ReadFromJsonAsync<AdminGenreResponse>())!;
        genre.Name.Should().Be($"Trip {tag} & Hop");
        genre.Slug.Should().Be($"trip-{tag}-and-hop");
        (genre.ParentGenreId, genre.IsActive, genre.TrackCount, genre.VisibleTrackCount).Should().Be(((Guid?)null, true, 0, 0));
        created.Headers.Location!.ToString().Should().Be($"{Admin}/{genre.Id}");

        HttpResponseMessage renamed = await ApiTestHost.SendAsync(client, HttpMethod.Put, $"{Admin}/{genre.Id}", token, new UpdateGenreRequest($"Trip {tag} Hop", true));
        renamed.StatusCode.Should().Be(HttpStatusCode.OK);
        AdminGenreResponse afterRename = (await renamed.Content.ReadFromJsonAsync<AdminGenreResponse>())!;
        (afterRename.Name, afterRename.Slug, afterRename.IsActive).Should().Be(($"Trip {tag} Hop", $"trip-{tag}-and-hop", true));

        (await ApiTestHost.SendAsync(client, HttpMethod.Put, $"{Admin}/{genre.Id}", token, new UpdateGenreRequest($"Trip {tag} Hop", false)))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        Genre off = await ReloadGenreAsync(genre.Id);
        (off.Name, off.Slug, off.IsActive).Should().Be(($"Trip {tag} Hop", $"trip-{tag}-and-hop", false));

        (await ApiTestHost.SendAsync(client, HttpMethod.Put, $"{Admin}/{genre.Id}", token, new UpdateGenreRequest($"Trip {tag} Hop", true)))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReloadGenreAsync(genre.Id)).IsActive.Should().BeTrue();

        List<AuditLogEntry> audit = await AuditAsync(genre.Id);
        audit.Select(a => a.Action).Should().Equal("genre.created", "genre.updated", "genre.updated", "genre.updated");
        audit.Should().OnlyContain(a => a.ActorUserId == adminId && a.ActorRole == "admin" && a.TargetType == nameof(Genre));
        using JsonDocument createdMeta = JsonDocument.Parse(audit[0].Metadata);
        createdMeta.RootElement.GetProperty("slug").GetString().Should().Be($"trip-{tag}-and-hop");
        createdMeta.RootElement.GetProperty("parentGenreId").ValueKind.Should().Be(JsonValueKind.Null);
        using JsonDocument renamedMeta = JsonDocument.Parse(audit[1].Metadata);
        (renamedMeta.RootElement.GetProperty("renamed").GetBoolean(), renamedMeta.RootElement.GetProperty("isActive").GetBoolean()).Should().Be((true, true));
        using JsonDocument offMeta = JsonDocument.Parse(audit[2].Metadata);
        (offMeta.RootElement.GetProperty("renamed").GetBoolean(), offMeta.RootElement.GetProperty("isActive").GetBoolean()).Should().Be((false, false));
    }

    [Fact]
    public async Task AnAdmin_AddsASubGenre_ItsSlugStartsWithTheFamilys_AndTheSameNameCanLiveUnderAnotherFamily()
    {
        string tag = Tag();
        Genre first = await FamilyAsync($"First {tag}");
        Genre second = await FamilyAsync($"Second {tag}");
        string token = AdminToken();
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage one = await ApiTestHost.SendAsync(client, HttpMethod.Post, Admin, token, new CreateGenreRequest("Raw / Deep", first.Id));
        HttpResponseMessage two = await ApiTestHost.SendAsync(client, HttpMethod.Post, Admin, token, new CreateGenreRequest("Raw / Deep", second.Id));

        one.StatusCode.Should().Be(HttpStatusCode.Created);
        two.StatusCode.Should().Be(HttpStatusCode.Created);
        AdminGenreResponse underFirst = (await one.Content.ReadFromJsonAsync<AdminGenreResponse>())!;
        AdminGenreResponse underSecond = (await two.Content.ReadFromJsonAsync<AdminGenreResponse>())!;
        (underFirst.ParentGenreId, underFirst.Slug).Should().Be((first.Id, $"first-{tag}-raw-deep"));
        (underSecond.ParentGenreId, underSecond.Slug).Should().Be((second.Id, $"second-{tag}-raw-deep"));

        // The same name again in the same family is a duplicate, case ignored.
        HttpResponseMessage duplicate = await ApiTestHost.SendAsync(client, HttpMethod.Post, Admin, token, new CreateGenreRequest("RAW / deep", first.Id));
        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ApiTestHost.ReadMessageAsync(duplicate)).Should().Be($"First {tag} already has a sub-genre called \"RAW / deep\".");
    }

    [Fact]
    public async Task ADuplicateFamilyName_Is409_OnCreateAndOnRename_AndAnUnknownIdIs404()
    {
        string tag = Tag();
        Genre taken = await FamilyAsync($"Taken {tag}");
        Genre other = await FamilyAsync($"Other {tag}");
        string token = AdminToken();
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage create = await ApiTestHost.SendAsync(client, HttpMethod.Post, Admin, token, new CreateGenreRequest($"taken {tag}"));
        create.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ApiTestHost.ReadMessageAsync(create)).Should().Be($"There is already a genre called \"taken {tag}\".");

        (await ApiTestHost.SendAsync(client, HttpMethod.Put, $"{Admin}/{other.Id}", token, new UpdateGenreRequest($"TAKEN {tag}", true)))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReloadGenreAsync(other.Id)).Name.Should().Be($"Other {tag}");

        // Its own name in another case is a rename, not a duplicate.
        (await ApiTestHost.SendAsync(client, HttpMethod.Put, $"{Admin}/{other.Id}", token, new UpdateGenreRequest($"OTHER {tag}", true)))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReloadGenreAsync(other.Id)).Name.Should().Be($"OTHER {tag}");

        (await ApiTestHost.SendAsync(client, HttpMethod.Put, $"{Admin}/{Guid.NewGuid()}", token, new UpdateGenreRequest("Nobody", true)))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReloadGenreAsync(taken.Id)).Name.Should().Be($"Taken {tag}");
    }

    [Fact]
    public async Task ASlugThatIsTaken_GetsANumber()
    {
        string tag = Tag();
        string token = AdminToken();
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        AdminGenreResponse first = (await (await ApiTestHost.SendAsync(client, HttpMethod.Post, Admin, token, new CreateGenreRequest($"Clash {tag} & Co")))
            .Content.ReadFromJsonAsync<AdminGenreResponse>())!;
        AdminGenreResponse second = (await (await ApiTestHost.SendAsync(client, HttpMethod.Post, Admin, token, new CreateGenreRequest($"Clash {tag} and Co")))
            .Content.ReadFromJsonAsync<AdminGenreResponse>())!;
        AdminGenreResponse third = (await (await ApiTestHost.SendAsync(client, HttpMethod.Post, Admin, token, new CreateGenreRequest($"Clash {tag} / and / Co")))
            .Content.ReadFromJsonAsync<AdminGenreResponse>())!;

        first.Slug.Should().Be($"clash-{tag}-and-co");
        second.Slug.Should().Be($"clash-{tag}-and-co-2");
        third.Slug.Should().Be($"clash-{tag}-and-co-3");
    }

    [Fact]
    public async Task CreateAndRename_RefuseBadNames_AndAParentThatIsNotAFamily()
    {
        string tag = Tag();
        Genre family = await FamilyAsync($"Nest {tag}");
        Genre sub = await SubGenreAsync(family, "Inner");
        string token = AdminToken();
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        const string parentMessage = "Choose an existing genre as the parent. A sub-genre can't have sub-genres of its own.";

        // GS1: one level only. A sub-genre can't be a parent, and neither can an unknown id.
        await ShouldBe422Async(await ApiTestHost.SendAsync(client, HttpMethod.Post, Admin, token, new CreateGenreRequest($"Deeper {tag}", sub.Id)), parentMessage);
        await ShouldBe422Async(await ApiTestHost.SendAsync(client, HttpMethod.Post, Admin, token, new CreateGenreRequest($"Orphan {tag}", Guid.NewGuid())), parentMessage);

        await ShouldBe422Async(await ApiTestHost.SendAsync(client, HttpMethod.Post, Admin, token, new CreateGenreRequest("   ")), "Give the genre a name.");
        await ShouldBe422Async(await ApiTestHost.SendAsync(client, HttpMethod.Post, Admin, token, new CreateGenreRequest(new string('x', 101))),
            "A genre name can have at most 100 characters.");
        await ShouldBe422Async(await ApiTestHost.SendAsync(client, HttpMethod.Post, Admin, token, new CreateGenreRequest("?!/")),
            "Give the genre a name with letters or numbers in it.");
        await ShouldBe422Async(await ApiTestHost.SendAsync(client, HttpMethod.Put, $"{Admin}/{family.Id}", token, new UpdateGenreRequest(" ", true)),
            "Give the genre a name.");
        await ShouldBe422Async(await ApiTestHost.SendAsync(client, HttpMethod.Put, $"{Admin}/{family.Id}", token, new UpdateGenreRequest(new string('x', 101), true)),
            "A genre name can have at most 100 characters.");

        await using AppDbContext db = fixture.CreateDbContext();
        (await db.Genres.CountAsync(g => g.ParentGenreId == sub.Id)).Should().Be(0);
        (await db.Genres.AnyAsync(g => g.Name == $"Deeper {tag}" || g.Name == $"Orphan {tag}")).Should().BeFalse();
        (await ReloadGenreAsync(family.Id)).Name.Should().Be($"Nest {tag}");
    }

    [Fact]
    public async Task TheAdminList_PutsEachFamilysSubGenresUnderIt_WithAllAndVisibleTrackCounts()
    {
        string tag = Tag();
        Genre family = await FamilyAsync($"Listed {tag}");
        Genre zeta = await SubGenreAsync(family, "Zeta");
        Genre alpha = await SubGenreAsync(family, "alpha", active: false);
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        await TrackAsync(artist, published: true, family.Id, zeta.Id);
        await TrackAsync(artist, published: false, family.Id, zeta.Id);
        await TrackAsync(artist, published: false, family.Id);
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, Admin, AdminToken());

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        List<AdminGenreResponse> rows = (await response.Content.ReadFromJsonAsync<List<AdminGenreResponse>>())!;
        int at = rows.FindIndex(r => r.Id == family.Id);
        rows.Skip(at).Take(3).Select(r => (r.Id, r.ParentGenreId, r.IsActive, r.TrackCount, r.VisibleTrackCount)).Should().Equal(
            (family.Id, (Guid?)null, true, 3, 1),
            (alpha.Id, (Guid?)family.Id, false, 0, 0),
            (zeta.Id, (Guid?)family.Id, true, 2, 1));
        rows.Where(r => r.ParentGenreId == null).Select(r => r.Name).Should().BeInAscendingOrder(StringComparer.InvariantCultureIgnoreCase);
        rows.Count(r => r.ParentGenreId == GenreSeed.House).Should().Be(8);
    }

    // ── Track writes: GS1, GS7 ───────────────────────────────────────────────

    [Fact]
    public async Task AnotherCreator_SettingAGenre_Gets404_AndTheTrackKeepsItsOwn()
    {
        Artist owner = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Track draft = await TrackAsync(owner, published: false, GenreSeed.Techno);
        Track live = await TrackAsync(owner, published: true);
        Guid intruder = Guid.NewGuid();
        await CatalogSeed.ArtistAsync(fixture, intruder);
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(intruder, "creator");

        (await PutTrackAsync(client, token, draft.Id, "Hijacked", GenreSeed.House, GenreSeed.SubGenre("house-deep-house")))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await PutTrackAsync(client, token, live.Id, "Hijacked", GenreSeed.House, null)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        Track unchanged = await ReloadAsync(draft.Id);
        (unchanged.Title, unchanged.GenreId, unchanged.SubGenreId).Should().Be(("Seed Track", (Guid?)GenreSeed.Techno, (Guid?)null));
        (await ReloadAsync(live.Id)).GenreId.Should().BeNull();
        (await AuditAsync(draft.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task TheOwner_ChoosesAGenreAndASubGenre_ChangesThemFreelyBeforePublishing_AndClearsThemWithNull()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        Track track = await TrackAsync(artist, published: false);
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");
        Guid deepHouse = GenreSeed.SubGenre("house-deep-house");

        HttpResponseMessage set = await PutTrackAsync(client, token, track.Id, "Seed Track", GenreSeed.House, deepHouse);
        set.StatusCode.Should().Be(HttpStatusCode.OK);
        CreatorTrackResponse body = (await set.Content.ReadFromJsonAsync<CreatorTrackResponse>())!;
        (body.GenreId, body.SubGenreId).Should().Be(((Guid?)GenreSeed.House, (Guid?)deepHouse));

        // The client sends the current values with a new title: the genre stays (GS7).
        (await PutTrackAsync(client, token, track.Id, "Renamed", GenreSeed.House, deepHouse)).StatusCode.Should().Be(HttpStatusCode.OK);
        Track renamed = await ReloadAsync(track.Id);
        (renamed.Title, renamed.GenreId, renamed.SubGenreId).Should().Be(("Renamed", (Guid?)GenreSeed.House, (Guid?)deepHouse));

        // Not published yet: another family, with one of its sub-genres.
        Guid hardTechno = GenreSeed.SubGenre("techno-hard-techno");
        (await PutTrackAsync(client, token, track.Id, "Renamed", GenreSeed.Techno, hardTechno)).StatusCode.Should().Be(HttpStatusCode.OK);
        Track moved = await ReloadAsync(track.Id);
        (moved.GenreId, moved.SubGenreId).Should().Be(((Guid?)GenreSeed.Techno, (Guid?)hardTechno));

        // Only an explicit null clears.
        (await PutTrackAsync(client, token, track.Id, "Renamed", null, null)).StatusCode.Should().Be(HttpStatusCode.OK);
        Track cleared = await ReloadAsync(track.Id);
        (cleared.GenreId, cleared.SubGenreId).Should().Be(((Guid?)null, (Guid?)null));

        List<AuditLogEntry> audit = await AuditAsync(track.Id);
        audit.Should().HaveCount(4).And.OnlyContain(a => a.Action == "track.updated" && a.ActorRole == "creator" && a.ActorUserId == userId);
    }

    [Fact]
    public async Task ABodyWithoutTheGenreFields_Is400_AndClearsNothing()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        Guid deepHouse = GenreSeed.SubGenre("house-deep-house");
        Track track = await TrackAsync(artist, published: false, GenreSeed.House, deepHouse);
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");
        string[] bodies =
        [
            """{"title":"Title only"}""",
            """{"title":"No sub-genre","genreId":null}""",
            """{"title":"No genre","subGenreId":null}""",
        ];

        foreach (string json in bodies)
        {
            using HttpRequestMessage request = new(HttpMethod.Put, TrackUrl(track.Id)) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            request.Headers.Authorization = new("Bearer", token);
            (await client.SendAsync(request)).StatusCode.Should().Be(HttpStatusCode.BadRequest, json);
        }

        Track unchanged = await ReloadAsync(track.Id);
        (unchanged.Title, unchanged.GenreId, unchanged.SubGenreId).Should().Be(("Seed Track", (Guid?)GenreSeed.House, (Guid?)deepHouse));
    }

    [Fact]
    public async Task AGenreChoice_MustBeAFamily_WithOneOfItsOwnSubGenres()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        Track track = await TrackAsync(artist, published: false, GenreSeed.Trance);
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");
        Guid deepHouse = GenreSeed.SubGenre("house-deep-house");

        // A sub-genre of another family; a sub-genre with no genre; a sub-genre as the genre; ids nobody has.
        await ShouldBe422Async(await PutTrackAsync(client, token, track.Id, "T", GenreSeed.Techno, deepHouse), TrackGenreRules.UnknownSubGenreMessage);
        await ShouldBe422Async(await PutTrackAsync(client, token, track.Id, "T", null, deepHouse), TrackGenreRules.SubGenreNeedsGenreMessage);
        await ShouldBe422Async(await PutTrackAsync(client, token, track.Id, "T", deepHouse, null), TrackGenreRules.UnknownGenreMessage);
        await ShouldBe422Async(await PutTrackAsync(client, token, track.Id, "T", Guid.NewGuid(), null), TrackGenreRules.UnknownGenreMessage);
        await ShouldBe422Async(await PutTrackAsync(client, token, track.Id, "T", GenreSeed.House, Guid.NewGuid()), TrackGenreRules.UnknownSubGenreMessage);
        // A family is not a sub-genre.
        await ShouldBe422Async(await PutTrackAsync(client, token, track.Id, "T", GenreSeed.House, GenreSeed.Techno), TrackGenreRules.UnknownSubGenreMessage);
        (await PutTrackAsync(client, token, track.Id, "T", Guid.Empty, null)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        Track unchanged = await ReloadAsync(track.Id);
        (unchanged.Title, unchanged.GenreId, unchanged.SubGenreId).Should().Be(("Seed Track", (Guid?)GenreSeed.Trance, (Guid?)null));
    }

    [Fact]
    public async Task AnInactiveGenre_IsRefusedAsANewChoice_AndKeptWhenItIsTheTracksOwn()
    {
        string tag = Tag();
        Genre off = await FamilyAsync($"Retired {tag}", active: false);
        Genre offSub = await SubGenreAsync(off, "Retired Sub", active: false);
        Genre on = await FamilyAsync($"Open {tag}");
        Genre onOffSub = await SubGenreAsync(on, "Closed Sub", active: false);
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        Track has = await TrackAsync(artist, published: false, off.Id, offSub.Id);
        Track fresh = await TrackAsync(artist, published: false);
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");

        await ShouldBe422Async(await PutTrackAsync(client, token, fresh.Id, "T", off.Id, null), TrackGenreRules.InactiveGenreMessage);
        await ShouldBe422Async(await PutTrackAsync(client, token, fresh.Id, "T", on.Id, onOffSub.Id), TrackGenreRules.InactiveSubGenreMessage);
        (await ReloadAsync(fresh.Id)).GenreId.Should().BeNull();

        // Keeping what the track already has is not a new choice (GS7), with or without its sub-genre.
        (await PutTrackAsync(client, token, has.Id, "Still retired", off.Id, offSub.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PutTrackAsync(client, token, has.Id, "Still retired", off.Id, null)).StatusCode.Should().Be(HttpStatusCode.OK);
        Track kept = await ReloadAsync(has.Id);
        (kept.Title, kept.GenreId, kept.SubGenreId).Should().Be(("Still retired", (Guid?)off.Id, (Guid?)null));
        // Once dropped, the inactive sub-genre can't be chosen again.
        await ShouldBe422Async(await PutTrackAsync(client, token, has.Id, "Still retired", off.Id, offSub.Id), TrackGenreRules.InactiveSubGenreMessage);
    }

    [Fact]
    public async Task CreateTrack_TakesAGenreAndSubGenre_UnderTheSameRules_AndNeverAnInactiveOne()
    {
        string tag = Tag();
        Genre off = await FamilyAsync($"Gone {tag}", active: false);
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (Release release, _) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishRelease: false, publishTrack: false);
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");
        Guid liquid = GenreSeed.SubGenre("drum-and-bass-liquid");
        const string url = "/api/v1/creator/tracks";

        HttpResponseMessage created = await ApiTestHost.SendAsync(client, HttpMethod.Post, url, token,
            new CreateTrackRequest(release.Id, CatalogSeed.Unique("With genre"), GenreSeed.DrumAndBass, liquid));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        CreatorTrackResponse body = (await created.Content.ReadFromJsonAsync<CreatorTrackResponse>())!;
        (body.GenreId, body.SubGenreId).Should().Be(((Guid?)GenreSeed.DrumAndBass, (Guid?)liquid));
        Track saved = await ReloadAsync(body.Id);
        (saved.GenreId, saved.SubGenreId).Should().Be(((Guid?)GenreSeed.DrumAndBass, (Guid?)liquid));

        // No genre is still a valid start: it is chosen on the track's page, before publishing. The frontend's
        // create sends the release and the title only.
        using HttpRequestMessage bare = new(HttpMethod.Post, url)
        {
            Content = new StringContent($$"""{"releaseId":"{{release.Id}}","title":"{{CatalogSeed.Unique("Bare")}}"}""", Encoding.UTF8, "application/json"),
        };
        bare.Headers.Authorization = new("Bearer", token);
        HttpResponseMessage bareResponse = await client.SendAsync(bare);
        bareResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        CreatorTrackResponse bareBody = (await bareResponse.Content.ReadFromJsonAsync<CreatorTrackResponse>())!;
        (bareBody.GenreId, bareBody.SubGenreId).Should().Be(((Guid?)null, (Guid?)null));

        await ShouldBe422Async(await ApiTestHost.SendAsync(client, HttpMethod.Post, url, token, new CreateTrackRequest(release.Id, "X", off.Id, null)),
            TrackGenreRules.InactiveGenreMessage);
        await ShouldBe422Async(await ApiTestHost.SendAsync(client, HttpMethod.Post, url, token, new CreateTrackRequest(release.Id, "X", GenreSeed.House, liquid)),
            TrackGenreRules.UnknownSubGenreMessage);
        await ShouldBe422Async(await ApiTestHost.SendAsync(client, HttpMethod.Post, url, token, new CreateTrackRequest(release.Id, "X", liquid, null)),
            TrackGenreRules.UnknownGenreMessage);
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.Tracks.CountAsync(t => t.ReleaseId == release.Id && t.Title == "X")).Should().Be(0);
    }

    // ── After the first publish: GS7b (PD107) ────────────────────────────────

    [Fact]
    public async Task OncePublished_TheCreatorFillsAnEmptyGenreOrSubGenre_ButCannotChangeAFilledOne()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        Track track = await TrackAsync(artist, published: true); // published before the rule: no genre
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");
        Guid deepHouse = GenreSeed.SubGenre("house-deep-house");
        Guid techHouse = GenreSeed.SubGenre("house-tech-house");

        // Fill the empty genre (the PD101 reminder), then, in a second step, the empty sub-genre.
        (await PutTrackAsync(client, token, track.Id, "Seed Track", GenreSeed.House, null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PutTrackAsync(client, token, track.Id, "Seed Track", GenreSeed.House, deepHouse)).StatusCode.Should().Be(HttpStatusCode.OK);
        Track filled = await ReloadAsync(track.Id);
        (filled.GenreId, filled.SubGenreId, filled.Status).Should().Be(((Guid?)GenreSeed.House, (Guid?)deepHouse, TrackStatus.Published));

        // Every change to a filled value is refused: another genre, another sub-genre, clearing either.
        await ShouldBe422Async(await PutTrackAsync(client, token, track.Id, "Seed Track", GenreSeed.Techno, null), TrackGenreRules.ChangeAfterPublishMessage);
        await ShouldBe422Async(await PutTrackAsync(client, token, track.Id, "Seed Track", GenreSeed.House, techHouse), TrackGenreRules.ChangeAfterPublishMessage);
        await ShouldBe422Async(await PutTrackAsync(client, token, track.Id, "Seed Track", GenreSeed.House, null), TrackGenreRules.ChangeAfterPublishMessage);
        await ShouldBe422Async(await PutTrackAsync(client, token, track.Id, "Seed Track", null, null), TrackGenreRules.ChangeAfterPublishMessage);
        TrackGenreRules.ChangeAfterPublishMessage.Should().Be("To change the genre of a published track, contact us.");

        // The title can still change when the genre is sent back as it is.
        (await PutTrackAsync(client, token, track.Id, "New title", GenreSeed.House, deepHouse)).StatusCode.Should().Be(HttpStatusCode.OK);
        Track after = await ReloadAsync(track.Id);
        (after.Title, after.GenreId, after.SubGenreId).Should().Be(("New title", (Guid?)GenreSeed.House, (Guid?)deepHouse));
    }

    [Fact]
    public async Task OncePublished_TheRuleHolds_EvenWhileTheTrackIsHidden()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        Track track = await TrackAsync(artist, published: true, GenreSeed.House);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            (await db.Tracks.SingleAsync(t => t.Id == track.Id)).Hide("test", DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        await ShouldBe422Async(await PutTrackAsync(client, ApiTestHost.Token(userId, "creator"), track.Id, "Seed Track", GenreSeed.Techno, null),
            TrackGenreRules.ChangeAfterPublishMessage);
        (await ReloadAsync(track.Id)).GenreId.Should().Be(GenreSeed.House);
    }

    [Fact]
    public async Task AnAdmin_ChangesAPublishedTracksGenre_ItIsAudited_AndBothGenrePagesLeaveTheCache()
    {
        string tag = Tag();
        Genre from = await FamilyAsync($"From {tag}");
        Genre fromSub = await SubGenreAsync(from, "Old Sub");
        Genre to = await FamilyAsync($"To {tag}");
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Track track = await TrackAsync(artist, published: true, from.Id, fromSub.Id);
        Guid adminId = Guid.NewGuid();
        (IHost host, RecordingCatalogCache cache, IJobScheduler jobs) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await PutTrackAsync(client, ApiTestHost.Token(adminId, "admin"), track.Id, "Seed Track", to.Id, null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Track moved = await ReloadAsync(track.Id);
        (moved.GenreId, moved.SubGenreId, moved.Status).Should().Be(((Guid?)to.Id, (Guid?)null, TrackStatus.Published));

        AuditLogEntry audit = (await AuditAsync(track.Id)).Single();
        (audit.Action, audit.ActorRole, audit.ActorUserId, audit.TargetType).Should().Be(("track.updated", "admin", adminId, nameof(Track)));
        using JsonDocument metadata = JsonDocument.Parse(audit.Metadata);
        metadata.RootElement.GetProperty("genreChanged").GetBoolean().Should().BeTrue();
        metadata.RootElement.GetProperty("previousGenreId").GetGuid().Should().Be(from.Id);
        metadata.RootElement.GetProperty("previousSubGenreId").GetGuid().Should().Be(fromSub.Id);
        metadata.RootElement.GetProperty("genreId").GetGuid().Should().Be(to.Id);
        metadata.RootElement.GetProperty("subGenreId").ValueKind.Should().Be(JsonValueKind.Null);
        audit.Metadata.Should().NotContain("Seed Track"); // ids only, never the title

        // F3: the old family's page and the new one's, the track's own pages and the charts.
        cache.Removed.Should().Contain(CatalogCacheKeys.SeoGenre(from.Slug));
        cache.Removed.Should().Contain(CatalogCacheKeys.SeoGenre(to.Slug));
        cache.Removed.Should().Contain(CatalogCacheKeys.ForTrack(track.Slug));
        cache.Removed.Should().Contain(CatalogCacheKeys.ForCharts());
        jobs.Received(1).EnqueueChartRebuildForTrack(track.Id);
        jobs.Received(1).EnqueueSitemapRegeneration(Arg.Any<string[]>());
    }

    // ── PD110 (D51, AC2): a published track keeps a genre ────────────────────

    [Fact]
    public async Task AnAdmin_CannotRemoveAPublishedTracksGenre_NothingChanges_AndNothingIsAudited()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Guid deepHouse = GenreSeed.SubGenre("house-deep-house");
        Track track = await TrackAsync(artist, published: true, GenreSeed.House, deepHouse);
        (IHost host, RecordingCatalogCache cache, IJobScheduler jobs) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await PutTrackAsync(client, AdminToken(), track.Id, "Renamed by admin", null, null);

        await ShouldBe422Async(response, "A published track keeps a genre: choose another one.");
        Track after = await ReloadAsync(track.Id);
        (after.Title, after.GenreId, after.SubGenreId).Should().Be(("Seed Track", (Guid?)GenreSeed.House, (Guid?)deepHouse));
        (await AuditAsync(track.Id)).Should().BeEmpty();
        cache.Removed.Should().BeEmpty();
        jobs.DidNotReceiveWithAnyArgs().EnqueueChartRebuildForTrack(default);
    }

    [Fact]
    public async Task AnAdmin_CannotRemoveTheGenre_OfAPublishedTrackThatIsHidden()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Track track = await TrackAsync(artist, published: true, GenreSeed.House);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            (await db.Tracks.SingleAsync(t => t.Id == track.Id)).Hide("test", DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        await ShouldBe422Async(await PutTrackAsync(client, AdminToken(), track.Id, "Seed Track", null, null), TrackGenreRules.PublishedKeepsGenreMessage);
        (await ReloadAsync(track.Id)).GenreId.Should().Be(GenreSeed.House);
    }

    [Fact]
    public async Task AnAdmin_RemovesAPublishedTracksSubGenre_TheGenreStays_AndItIsAudited()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Guid deepHouse = GenreSeed.SubGenre("house-deep-house");
        Track track = await TrackAsync(artist, published: true, GenreSeed.House, deepHouse);
        Guid adminId = Guid.NewGuid();
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await PutTrackAsync(client, ApiTestHost.Token(adminId, "admin"), track.Id, "Seed Track", GenreSeed.House, null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Track after = await ReloadAsync(track.Id);
        (after.GenreId, after.SubGenreId, after.Status).Should().Be(((Guid?)GenreSeed.House, (Guid?)null, TrackStatus.Published));
        AuditLogEntry audit = (await AuditAsync(track.Id)).Single();
        (audit.Action, audit.ActorRole, audit.ActorUserId).Should().Be(("track.updated", "admin", adminId));
        using JsonDocument metadata = JsonDocument.Parse(audit.Metadata);
        metadata.RootElement.GetProperty("genreChanged").GetBoolean().Should().BeTrue();
        metadata.RootElement.GetProperty("previousSubGenreId").GetGuid().Should().Be(deepHouse);
        metadata.RootElement.GetProperty("genreId").GetGuid().Should().Be(GenreSeed.House);
        metadata.RootElement.GetProperty("subGenreId").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task AnAdmin_StillRemovesTheGenre_OfATrackThatWasNeverPublished()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Track draft = await TrackAsync(artist, published: false, GenreSeed.House);
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        (await PutTrackAsync(client, AdminToken(), draft.Id, "Seed Track", null, null)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await ReloadAsync(draft.Id)).GenreId.Should().BeNull();
    }

    [Fact]
    public async Task AnAdminsTitleEdit_OfAPublishedTrackThatNeverHadAGenre_GoesThrough()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Track track = await TrackAsync(artist, published: true); // published before D50: no genre to keep
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        (await PutTrackAsync(client, AdminToken(), track.Id, "Fixed title", null, null)).StatusCode.Should().Be(HttpStatusCode.OK);

        Track after = await ReloadAsync(track.Id);
        (after.Title, after.GenreId).Should().Be(("Fixed title", (Guid?)null));
    }

    [Fact]
    public async Task ATitleChange_OrAGenreOnATrackThatWasNeverPublished_TouchesNoCacheAndStartsNoJob()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        Track live = await TrackAsync(artist, published: true, GenreSeed.Synthwave);
        Track draft = await TrackAsync(artist, published: false);
        (IHost host, RecordingCatalogCache cache, IJobScheduler jobs) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");

        (await PutTrackAsync(client, token, live.Id, "Only the title", GenreSeed.Synthwave, null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PutTrackAsync(client, token, draft.Id, "Seed Track", GenreSeed.Synthwave, null)).StatusCode.Should().Be(HttpStatusCode.OK);

        cache.Removed.Should().BeEmpty();
        jobs.DidNotReceiveWithAnyArgs().EnqueueChartRebuildForTrack(default);
        using JsonDocument metadata = JsonDocument.Parse((await AuditAsync(live.Id)).Single().Metadata);
        metadata.RootElement.GetProperty("genreChanged").GetBoolean().Should().BeFalse();
    }

    // ── Publishing: GS6 (PD101) ──────────────────────────────────────────────

    [Fact]
    public async Task Publish_Is422WithoutAGenre_AndGoesThroughOnceOneIsChosen()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        Track track = await TrackAsync(artist, published: false); // processed, provenance attested, no genre
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");

        await ShouldBe422Async(await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{TrackUrl(track.Id)}/publish", token), "Before publishing, choose a genre.");
        Track still = await ReloadAsync(track.Id);
        (still.Status, still.PublishedAt).Should().Be((TrackStatus.Processed, (DateTime?)null));

        (await PutTrackAsync(client, token, track.Id, "Seed Track", GenreSeed.Electro, null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{TrackUrl(track.Id)}/publish", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        Track published = await ReloadAsync(track.Id);
        published.Status.Should().Be(TrackStatus.Published);
        published.PublishedAt.Should().NotBeNull();

        HttpResponseMessage page = await client.GetAsync($"/api/v1/tracks/{track.Slug}");
        page.StatusCode.Should().Be(HttpStatusCode.OK);
        PublicTrackResponse body = (await page.Content.ReadFromJsonAsync<PublicTrackResponse>())!;
        (body.GenreName, body.SubGenreName).Should().Be(("Electro", (string?)null));
    }

    [Fact]
    public async Task ATrackPublishedBeforeTheRule_StaysPublishedAndVisible_WithoutAGenre()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Track track = await TrackAsync(artist, published: true);
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage page = await client.GetAsync($"/api/v1/tracks/{track.Slug}");

        page.StatusCode.Should().Be(HttpStatusCode.OK);
        PublicTrackResponse body = (await page.Content.ReadFromJsonAsync<PublicTrackResponse>())!;
        (body.GenreName, body.SubGenreName).Should().Be(((string?)null, (string?)null));
        PublicCreatorResponse creator = (await client.GetFromJsonAsync<PublicCreatorResponse>($"/api/v1/creators/{artist.Slug}"))!;
        creator.Tracks.Should().Contain(t => t.Id == track.Id);
        Track row = await ReloadAsync(track.Id);
        (row.Status, row.GenreId).Should().Be((TrackStatus.Published, (Guid?)null));
    }

    [Fact]
    public async Task TheTrackPage_NamesTheGenreAndTheSubGenre()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Track track = await TrackAsync(artist, published: true, GenreSeed.House, GenreSeed.SubGenre("house-deep-house"));
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        PublicTrackResponse body = (await client.GetFromJsonAsync<PublicTrackResponse>($"/api/v1/tracks/{track.Slug}"))!;

        (body.GenreName, body.SubGenreName).Should().Be(("House", "Deep House"));
    }

    // ── The genre page: GS5 ──────────────────────────────────────────────────

    [Fact]
    public async Task TheGenrePage_ListsItsSubGenresWithVisibleCounts_AndNarrowsWithSub()
    {
        string tag = Tag();
        Genre family = await FamilyAsync($"Page {tag}");
        Genre deep = await SubGenreAsync(family, "Deep");
        Genre acid = await SubGenreAsync(family, "Acid");
        Genre empty = await SubGenreAsync(family, "Empty", active: false);
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Track plain = await TrackAsync(artist, published: true, family.Id);
        Track deepOne = await TrackAsync(artist, published: true, family.Id, deep.Id);
        Track deepTwo = await TrackAsync(artist, published: true, family.Id, deep.Id);
        Track acidOne = await TrackAsync(artist, published: true, family.Id, acid.Id);
        await TrackAsync(artist, published: false, family.Id, acid.Id); // not public: not listed, not counted
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        PublicGenreResponse all = (await client.GetFromJsonAsync<PublicGenreResponse>($"/api/v1/genres/{family.Slug}"))!;
        all.Tracks.Select(t => t.Id).Should().BeEquivalentTo([plain.Id, deepOne.Id, deepTwo.Id, acidOne.Id]);
        all.SubGenres!.Select(s => (s.Name, s.Slug, s.VisibleTrackCount)).Should().Equal(
            ("Acid", acid.Slug, 1), ("Deep", deep.Slug, 2), ("Empty", empty.Slug, 0));
        // Rows keep the family in the genre column.
        all.Tracks.Should().OnlyContain(t => t.GenreName == family.Name && t.GenreSlug == family.Slug);

        PublicGenreResponse narrowed = (await client.GetFromJsonAsync<PublicGenreResponse>($"/api/v1/genres/{family.Slug}?sub={deep.Slug}"))!;
        narrowed.Tracks.Select(t => t.Id).Should().BeEquivalentTo([deepOne.Id, deepTwo.Id]);
        narrowed.SubGenres!.Select(s => s.VisibleTrackCount).Should().Equal(1, 2, 0); // the counts are the family's, whatever the filter

        PublicGenreResponse none = (await client.GetFromJsonAsync<PublicGenreResponse>($"/api/v1/genres/{family.Slug}?sub={empty.Slug}"))!;
        none.Tracks.Should().BeEmpty();
    }

    [Fact]
    public async Task TheGenrePage_Is422ForASubThatIsNotItsOwn_And404ForASubGenresOwnSlug()
    {
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage foreign = await client.GetAsync("/api/v1/genres/house?sub=techno-hard-techno");
        await ShouldBe422Async(foreign, "That sub-genre isn't part of this genre.");
        (await client.GetAsync("/api/v1/genres/house?sub=no-such-sub-genre")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await client.GetAsync("/api/v1/genres/house?sub=house")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await client.GetAsync($"/api/v1/genres/house?sub={new string('a', 121)}")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await client.GetAsync("/api/v1/genres/house?sub=house-deep-house")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/api/v1/genres/house")).StatusCode.Should().Be(HttpStatusCode.OK);

        // GS5: sub-genres have no page of their own, in the API or for crawlers.
        (await client.GetAsync("/api/v1/genres/house-deep-house")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync("/api/v1/public/seo/genre/house-deep-house")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await client.GetAsync("/api/v1/public/seo/genre/house")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AnInactiveGenre_KeepsItsPage_AndItsTracks()
    {
        string tag = Tag();
        Genre family = await FamilyAsync($"Retired Page {tag}", active: false);
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        Track track = await TrackAsync(artist, published: true, family.Id);
        (IHost host, _, _) = await StartAsync();
        using IHost running = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        PublicGenreResponse page = (await client.GetFromJsonAsync<PublicGenreResponse>($"/api/v1/genres/{family.Slug}"))!;

        page.Tracks.Select(t => t.Id).Should().Equal(track.Id);
        PublicTrackListResponse list = (await client.GetFromJsonAsync<PublicTrackListResponse>($"/api/v1/tracks?genre={family.Slug}&pageSize=50"))!;
        list.Tracks.Select(t => t.Id).Should().Equal(track.Id);
    }
}
