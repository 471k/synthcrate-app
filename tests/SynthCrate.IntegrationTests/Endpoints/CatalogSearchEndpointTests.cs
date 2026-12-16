using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Catalog.Search;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Provenance;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D53 (PD85, DS1–DS8) against a real MySQL with the FULLTEXT indexes of <c>AddCatalogSearchIndexes</c>:
/// <c>GET /api/v1/search</c> finds tracks and releases by title and creators by name, never the email; nothing hidden is
/// found or counted; genre and generator matches rank after title matches; <c>all</c> gives five a group with counts
/// capped at 50; one type pages by 20; short words fall back to an escaped prefix LIKE; operators are stripped; bad
/// parameters are 422 without repeating the text; the text never reaches a log line. The shared database holds other
/// tests' rows, so every test searches for a word it made up.
/// </summary>
[Collection("Database")]
public class CatalogSearchEndpointTests(DatabaseFixture fixture)
{
    private static readonly DateTime Base = new(2097, 5, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Now = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    private async Task<IHost> StartAsync(Action<IServiceCollection>? extra = null, Action<Microsoft.AspNetCore.Builder.IApplicationBuilder>? pipeline = null) =>
        await ApiTestHost.StartAsync(fixture, e => e.MapCatalogEndpoints(), services =>
        {
            services.AddSingleton<ICatalogCache>(new RecordingCatalogCache());
            services.AddScoped<ICatalogTextMatch, CatalogTextMatch>();
            extra?.Invoke(services);
        }, pipeline);

    /// <summary>A word no other row holds: letters only, so the full-text parser keeps it whole.</summary>
    private static string Word(string prefix) =>
        prefix + new string(Guid.NewGuid().ToString("N").Where(char.IsLetter).Concat("qwertyuiop").Take(10).ToArray());

    private async Task<Artist> CreatorAsync(string firstName, string lastName, string? email = null, bool suspended = false)
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid(), suspended);
        await using AppDbContext db = fixture.CreateDbContext();
        Artist row = await db.Artists.SingleAsync(a => a.Id == artist.Id);
        row.FirstName = firstName;
        row.LastName = lastName;
        if (email is not null) row.Email = email;
        await db.SaveChangesAsync();
        return row;
    }

    /// <summary>A release of <paramref name="artist"/> with tracks, all published at the given times (one context).</summary>
    private async Task<(Release Release, List<Track> Tracks)> ReleaseAsync(
        Artist artist, string releaseTitle, bool publishRelease = true, params (string Title, DateTime At)[] tracks)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        Release release = new(artist.Id, releaseTitle, CatalogSeed.Unique("release"));
        if (publishRelease) release.Publish(Now);
        db.Releases.Add(release);
        List<Track> rows = [];
        foreach ((string title, DateTime at) in tracks)
        {
            Track track = new(release.Id, artist.Id, title, CatalogSeed.Unique("track"), null);
            track.BeginProcessing(Now);
            track.MarkProcessed(Now);
            CatalogSeed.AttachProvenance(track, artist.UserId ?? Guid.NewGuid());
            CatalogSeed.Publish(track, Now);
            db.Tracks.Add(track);
            db.Entry(track).Property(t => t.PublishedAt).CurrentValue = at;
            rows.Add(track);
        }
        await db.SaveChangesAsync();
        return (release, rows);
    }

    private static async Task<CatalogSearchResponse> SearchAsync(HttpClient client, string query)
    {
        HttpResponseMessage response = await client.GetAsync($"/api/v1/search?{query}");
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<CatalogSearchResponse>())!;
    }

    [Fact]
    public async Task All_FindsTracksReleasesAndCreators_ByTitleAndName_FiveAGroup()
    {
        string word = Word("xq");
        Artist creator = await CreatorAsync(word, "Lights");
        (Release release, List<Track> tracks) = await ReleaseAsync(creator, $"{word} Sessions", true,
            Enumerable.Range(1, 7).Select(i => ($"{word} Part {i}", Base.AddMinutes(i))).ToArray());
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        CatalogSearchResponse all = await SearchAsync(client, $"q={word}");

        all.Type.Should().Be("all");
        all.Page.Should().Be(1);
        all.Tracks!.Items.Should().HaveCount(5);
        all.Tracks.Count.Should().Be(7);
        all.Tracks.CountCapped.Should().BeFalse();
        all.Tracks.HasMore.Should().BeTrue();
        // Equal relevance: newest first.
        all.Tracks.Items.Select(t => t.Id).Should().Equal(tracks.OrderByDescending(t => t.PublishedAt).Take(5).Select(t => t.Id));
        // D58 (PD132): search rows carry the five part origins (the seed's AI vocals, mixed by a person).
        all.Tracks.Items.Should().AllSatisfy(t => t.PartOrigins.Should().Be("AAAAH"));
        all.Releases!.Items.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            release.Id,
            release.Title,
            release.Slug,
            CreatorName = $"{word} Lights",
            CreatorSlug = creator.Slug,
        });
        all.Creators!.Items.Should().ContainSingle().Which.Should().BeEquivalentTo(new { creator.Id, Name = $"{word} Lights", Slug = creator.Slug });

        // A prefix of the word finds the same; case doesn't matter.
        CatalogSearchResponse prefix = await SearchAsync(client, $"q={word[..6].ToUpperInvariant()}");
        prefix.Releases!.Items.Select(r => r.Id).Should().Contain(release.Id);
    }

    [Fact]
    public async Task NothingHidden_IsFound_OrCounted()
    {
        string word = Word("hq");
        Artist visible = await CreatorAsync("Visible", word);
        Artist suspended = await CreatorAsync("Suspended", word, suspended: true);
        Artist noTracks = await CreatorAsync("Empty", word);
        Artist deletedCreator = await CreatorAsync("Deleted", word);
        Artist noSlug = await CreatorAsync("Slugless", word);
        await ReleaseAsync(deletedCreator, $"{word} Of A Deleted Creator", true, ($"{word} Deleted Creator Track", Base));
        (_, List<Track> sluglessTracks) = await ReleaseAsync(noSlug, "Plain Release", true, ("Plain Track", Base));
        (Release deletedRelease, _) = await ReleaseAsync(visible, $"{word} Deleted Release", true, ($"{word} On A Deleted Release", Base));
        (_, List<Track> shown) = await ReleaseAsync(visible, $"{word} Shown", true, ($"{word} Shown", Base));
        (Release draft, _) = await ReleaseAsync(visible, $"{word} Draft", false, ($"{word} On A Draft Release", Base));
        await ReleaseAsync(suspended, $"{word} Of A Suspended Creator", true, ($"{word} Suspended Track", Base));
        (_, List<Track> toHide) = await ReleaseAsync(visible, $"{word} Partly Hidden", true,
            ($"{word} Hidden Track", Base), ($"{word} Deleted Track", Base), ($"{word} Taken Down Track", Base));
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track hidden = await db.Tracks.SingleAsync(t => t.Id == toHide[0].Id);
            hidden.Hide("test", Now);
            Track deleted = await db.Tracks.SingleAsync(t => t.Id == toHide[1].Id);
            db.Entry(deleted).Property(t => t.DeletedAt).CurrentValue = Now;
            Track takenDown = await db.Tracks.SingleAsync(t => t.Id == toHide[2].Id);
            db.Entry(takenDown).Property(t => t.Status).CurrentValue = TrackStatus.TakenDown;
            Release goneRelease = await db.Releases.SingleAsync(r => r.Id == deletedRelease.Id);
            db.Entry(goneRelease).Property(r => r.DeletedAt).CurrentValue = Now;
            Artist goneCreator = await db.Artists.SingleAsync(a => a.Id == deletedCreator.Id);
            db.Entry(goneCreator).Property(a => a.DeletedAt).CurrentValue = Now;
            Artist slugless = await db.Artists.SingleAsync(a => a.Id == noSlug.Id);
            db.Entry(slugless).Property(a => a.Slug).CurrentValue = null;
            await db.SaveChangesAsync();
        }
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        CatalogSearchResponse all = await SearchAsync(client, $"q={word}");

        // The slugless creator's track is public; it matches through its creator's name (DS6), after the title match.
        all.Tracks!.Items.Select(t => t.Id).Should().Equal(shown[0].Id, sluglessTracks[0].Id);
        all.Tracks.Count.Should().Be(2);
        all.Releases!.Items.Select(r => r.Title).Should().BeEquivalentTo($"{word} Shown", $"{word} Partly Hidden");
        all.Releases.Items.Select(r => r.Id).Should().NotContain(draft.Id);
        all.Releases.Count.Should().Be(2);
        // Suspended or soft-deleted: hidden. No slug: no page to open. No visible track: nothing to show yet.
        all.Releases.Items.Select(r => r.Id).Should().NotContain(deletedRelease.Id);
        all.Creators!.Items.Select(c => c.Id).Should().Equal(visible.Id);
        all.Creators.Count.Should().Be(1);
        all.Creators.Items.Select(c => c.Id).Should().NotContain([suspended.Id, noTracks.Id, deletedCreator.Id, noSlug.Id]);

        foreach (string type in new[] { "tracks", "releases", "creators" })
        {
            CatalogSearchResponse one = await SearchAsync(client, $"q={word}&type={type}");
            (one.Tracks?.Count ?? 0, one.Releases?.Count ?? 0, one.Creators?.Count ?? 0).Should()
                .Be(type switch { "tracks" => (2, 0, 0), "releases" => (0, 2, 0), _ => (0, 0, 1) });
        }
    }

    [Fact]
    public async Task TheEmail_IsNeverSearched()
    {
        string word = Word("eq");
        Artist creator = await CreatorAsync("Plain", "Name", email: $"{word}@test.local");
        await ReleaseAsync(creator, "Plain Release", true, ("Plain Track", Base));
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        CatalogSearchResponse all = await SearchAsync(client, $"q={word}");

        all.Creators!.Items.Should().BeEmpty();
        all.Creators.Count.Should().Be(0);
    }

    [Fact]
    public async Task CreatorMatches_RankAfterTitleMatches_AndGenreAndGeneratorMatchesAfterThose()
    {
        string word = Word("gq");
        Genre genre = new($"{word} Wave", $"{word}-wave");
        AiGenerator generator = new($"{word} Engine", $"{word}-engine", 998);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            db.Genres.Add(genre);
            db.AiGenerators.Add(generator);
            await db.SaveChangesAsync();
        }
        Artist creator = await CreatorAsync("Facet", "Creator");
        (_, List<Track> tracks) = await ReleaseAsync(creator, "Facet Release", true,
            ($"{word} Title Match", Base), ("Newer Genre Match", Base.AddDays(2)), ("Newest Generator Match", Base.AddDays(3)));
        Artist named = await CreatorAsync(word, "Maker");
        (_, List<Track> byCreator) = await ReleaseAsync(named, "Plain Release", true, ("Plain Title", Base.AddDays(4)));
        await CatalogSeed.SetGenreAsync(fixture, tracks[1].Id, genre.Id);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            TrackProvenance provenance = await db.TrackProvenances.SingleAsync(p => p.TrackId == tracks[2].Id);
            provenance.Declare(new ProvenanceDetails(generator.Id, false, "v1", null,
                ProvenanceParts.FromV1(VocalsMode.Instrumental, HumanEditing.None), "Pro", DownloadChannel.GeneratorWebsite, null), Now);
            await db.SaveChangesAsync();
        }
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        CatalogSearchResponse result = await SearchAsync(client, $"q={word}&type=tracks");

        // Title, then the creator's name, then generator and genre (newest first), even though each later tier is newer.
        result.Tracks!.Items.Select(t => t.Id).Should().Equal(tracks[0].Id, byCreator[0].Id, tracks[2].Id, tracks[1].Id);
        result.Tracks.Count.Should().Be(4);
        // A genre matches on any word that starts its name, not only the whole text.
        (await SearchAsync(client, $"q=nomatchword+{word}&type=tracks")).Tracks!.Items.Select(t => t.Id).Should().Contain(tracks[1].Id);
        result.Releases.Should().BeNull();
        result.Creators.Should().BeNull();
    }

    [Fact]
    public async Task OneType_PagesByTwenty_UpToPageTen_AndCountsCapAtFifty()
    {
        string word = Word("pq");
        Artist creator = await CreatorAsync("Paging", "Creator");
        (_, List<Track> tracks) = await ReleaseAsync(creator, "Paging Release", true,
            Enumerable.Range(1, 52).Select(i => ($"{word} Number {i}", Base.AddMinutes(i))).ToArray());
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        CatalogSearchResponse first = await SearchAsync(client, $"q={word}&type=tracks");
        CatalogSearchResponse third = await SearchAsync(client, $"q={word}&type=tracks&page=3");
        CatalogSearchResponse fourth = await SearchAsync(client, $"q={word}&type=tracks&page=4");
        CatalogSearchResponse all = await SearchAsync(client, $"q={word}");

        first.Page.Should().Be(1);
        first.Tracks!.Items.Should().HaveCount(20);
        first.Tracks.HasMore.Should().BeTrue();
        third.Page.Should().Be(3);
        third.Tracks!.Items.Should().HaveCount(12);
        third.Tracks.HasMore.Should().BeFalse();
        fourth.Tracks!.Items.Should().BeEmpty();
        List<Guid> newestFirst = tracks.OrderByDescending(t => t.PublishedAt).Select(t => t.Id).ToList();
        first.Tracks.Items.Select(t => t.Id).Should().Equal(newestFirst.Take(20));
        third.Tracks.Items.Select(t => t.Id).Should().Equal(newestFirst.Skip(40));
        (all.Tracks!.Count, all.Tracks.CountCapped).Should().Be((50, true));
        (first.Tracks.Count, first.Tracks.CountCapped).Should().Be((50, true));
    }

    [Fact]
    public async Task ShortWords_UseAnEscapedPrefixLike()
    {
        string word = Word("Lq");
        Artist creator = await CreatorAsync("Short", "Creator");
        string two = word[..2];
        (_, List<Track> tracks) = await ReleaseAsync(creator, "Short Release", true, ($"{two} {word}", Base.AddYears(1)));
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        // Two letters: the start of the title (or of a word in it).
        (await SearchAsync(client, $"q={two}&type=tracks&page=1")).Tracks!.Items.Select(t => t.Id).Should().Contain(tracks[0].Id);
        // % and _ are literal, not wildcards: "L%" and "L_" don't match "Lq…".
        (await SearchAsync(client, "q=L%25&type=tracks")).Tracks!.Items.Select(t => t.Id).Should().NotContain(tracks[0].Id);
        (await SearchAsync(client, "q=L_&type=tracks")).Tracks!.Items.Select(t => t.Id).Should().NotContain(tracks[0].Id);
    }

    [Theory]
    [InlineData("+{0} - +")]
    [InlineData("-{0}+")]
    [InlineData("\"{0}\"")]
    [InlineData("({0})~*@<>")]
    [InlineData("the {0}")]
    public async Task Operators_AreStripped_AndStopwordsIgnored(string pattern)
    {
        string word = Word("oq");
        Artist creator = await CreatorAsync("Operator", "Creator");
        (_, List<Track> tracks) = await ReleaseAsync(creator, "Operator Release", true, ($"The {word} Song", Base));
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        CatalogSearchResponse result = await SearchAsync(client, $"q={Uri.EscapeDataString(string.Format(pattern, word))}&type=tracks");

        result.Tracks!.Items.Select(t => t.Id).Should().Equal(tracks[0].Id);
    }

    [Fact]
    public async Task OnlyOperators_IsAnEmptyResult_NotAnError()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        CatalogSearchResponse result = await SearchAsync(client, $"q={Uri.EscapeDataString("+-<>()~*\"@")}");

        result.Tracks!.Items.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("q=")]
    [InlineData("q=a")]
    [InlineData("q=%20a%20")]
    [InlineData("q=valid&type=everything")]
    [InlineData("q=valid&type=tracks&page=0")]
    [InlineData("q=valid&type=tracks&page=11")]
    public async Task BadParameters_Are422(string query)
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await client.GetAsync($"/api/v1/search?{query}")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task TooLongText_Is422_AndTheAnswerDoesNotRepeatIt()
    {
        string text = Word("lq") + new string('z', 100);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await client.GetAsync($"/api/v1/search?q={text}");

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadAsStringAsync()).Should().NotContain(text[..12]);
    }

    [Fact]
    public async Task IsAnonymous_WithThePublicReadLimiter()
    {
        using IHost host = await StartAsync();

        RouteEndpoint endpoint = host.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>().Single(e => e.RoutePattern.RawText == "/api/v1/search");
        endpoint.Metadata.GetMetadata<IAllowAnonymous>().Should().NotBeNull();
        endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()!.PolicyName.Should().Be("public-read");
    }

    [Fact]
    public async Task TheText_NeverReachesALogLine()
    {
        string word = Word("nq");
        using LogCapture logs = new();
        using IHost host = await StartAsync(logs.AddTo, logs.UseRequestLog);
        using HttpClient client = host.GetTestServer().CreateClient();

        await SearchAsync(client, $"q={word}");
        await SearchAsync(client, $"q={word}&type=creators");
        await client.GetAsync($"/api/v1/search?q={word}&type=nope");

        IReadOnlyList<string> lines = logs.Lines;
        lines.Should().Contain(l => l.Contains("/api/v1/search"), "the request log still has the path");
        lines.Should().NotContain(l => l.Contains(word, StringComparison.OrdinalIgnoreCase));
    }
}
