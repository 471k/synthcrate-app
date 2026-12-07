using System.Net;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Seo;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Provenance;
using SynthCrate.Infrastructure.Jobs;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Persistence.Configurations;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// Risk-areas P6 against a real database: payload, shell and embed status codes at each hiding level, slug
/// redirects, the thin-page rule in the shell, framing headers, robots.txt, the public release page, and the sitemap
/// job (only visible, indexable pages; a takedown drops the URL on regeneration), plus crawler/SPA equivalence.
/// </summary>
[Collection("Database")]
public class SeoEndpointTests(DatabaseFixture fixture)
{
    private const string Site = "https://synthcrate.test";
    private readonly InMemoryR2Service _storage = new();

    private async Task<IHost> StartAsync() =>
        await ApiTestHost.StartAsync(fixture, e => e.MapSeoEndpoints(), services =>
        {
            IAppSettings settings = Substitute.For<IAppSettings>();
            settings.BaseUrl.Returns(Site);
            services.AddSingleton(settings);
            services.AddSingleton<ICatalogCache>(new RecordingCatalogCache());
            services.AddSingleton<IR2Service>(_storage);
            services.AddOptions<SeoOptions>();
            services.AddScoped<SeoPayloadBuilder>();
            services.AddScoped<SitemapBuilder>();
        });

    private async Task<(Artist Artist, Track Track)> PublishedAsync(Artist? artist = null)
    {
        artist ??= await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        return (artist, track);
    }

    private async Task MutateAsync(Func<AppDbContext, Task> change)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        await change(db);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task PayloadShellAndEmbed_Are404ForHiddenLevels_And410ForTakedowns()
    {
        (_, Track hidden) = await PublishedAsync();
        (_, Track removed) = await PublishedAsync();
        (_, Track inRemovedRelease) = await PublishedAsync();
        (Artist suspended, Track bySuspended) = await PublishedAsync();
        await MutateAsync(async db =>
        {
            (await db.Tracks.SingleAsync(t => t.Id == hidden.Id)).Hide("x", DateTime.UtcNow);
            (await db.Tracks.SingleAsync(t => t.Id == removed.Id)).TakeDown(Guid.NewGuid(), DateTime.UtcNow);
            (await db.Releases.SingleAsync(r => r.Id == inRemovedRelease.ReleaseId)).TakeDown(Guid.NewGuid(), DateTime.UtcNow);
            (await db.Artists.SingleAsync(a => a.Id == suspended.Id)).Suspend("x", DateTime.UtcNow);
        });
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        foreach (string prefix in new[] { "/api/v1/public/seo/track", "/api/v1/public/seo-shell/track", "/api/v1/public/embed/track" })
        {
            (await client.GetAsync($"{prefix}/{hidden.Slug}")).StatusCode.Should().Be(HttpStatusCode.NotFound, prefix);
            (await client.GetAsync($"{prefix}/{bySuspended.Slug}")).StatusCode.Should().Be(HttpStatusCode.NotFound, prefix);
            (await client.GetAsync($"{prefix}/{removed.Slug}")).StatusCode.Should().Be(HttpStatusCode.Gone, prefix);
            (await client.GetAsync($"{prefix}/{inRemovedRelease.Slug}")).StatusCode.Should().Be(HttpStatusCode.Gone, prefix);
        }
        HttpResponseMessage gone = await client.GetAsync($"/api/v1/public/seo-shell/track/{removed.Slug}");
        (await gone.Content.ReadAsStringAsync()).Should().NotContain(removed.Title).And.Contain("noindex");
        (await client.GetAsync($"/api/v1/releases/{(await ReleaseSlugAsync(inRemovedRelease.ReleaseId))}")).StatusCode.Should().Be(HttpStatusCode.Gone);
    }

    private async Task<string> ReleaseSlugAsync(Guid releaseId)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.Releases.Where(r => r.Id == releaseId).Select(r => r.Slug).SingleAsync();
    }

    [Fact]
    public async Task TheShell_EqualsThePayloadTheSpaUses_AndIsNotFramable_WhileTheEmbedIs()
    {
        (_, Track track) = await PublishedAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        SeoPayloadResponse payload = (await client.GetFromJsonAsync<SeoPayloadResponse>($"/api/v1/public/seo/track/{track.Slug}"))!;
        HttpResponseMessage shell = await client.GetAsync($"/api/v1/public/seo-shell/track/{track.Slug}");
        string html = await shell.Content.ReadAsStringAsync();

        html.Should().Contain($"<title>{WebUtility.HtmlEncode(payload.Title)}</title>");
        html.Should().Contain($"<link rel=\"canonical\" href=\"{payload.Canonical}\" />");
        html.Should().Contain($"<script type=\"application/ld+json\">{payload.JsonLd}</script>");
        payload.Canonical.Should().Be($"{Site}/track/{track.Slug}");
        shell.Headers.GetValues("X-Frame-Options").Should().ContainSingle("DENY");
        shell.Headers.GetValues("Content-Security-Policy").Should().ContainSingle(SeoEndpoints.FrameDeny);

        HttpResponseMessage embed = await client.GetAsync($"/api/v1/public/embed/track/{track.Slug}");
        embed.StatusCode.Should().Be(HttpStatusCode.OK);
        embed.Headers.Contains("X-Frame-Options").Should().BeFalse();
        embed.Headers.GetValues("Content-Security-Policy").Should().ContainSingle(SeoEndpoints.FrameAnywhere);
        string embedHtml = await embed.Content.ReadAsStringAsync();
        embedHtml.Should().Contain("Listen on SynthCrate").And.Contain($"href=\"{payload.Canonical}\"").And.NotContain("<audio");
        (await client.GetAsync($"/api/v1/public/embed/creator/x")).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task AnOldCreatorSlug_301sToTheCurrentPage()
    {
        (Artist artist, _) = await PublishedAsync();
        string current = (await ArtistAsync(artist.Id)).Slug!;
        await MutateAsync(db => { db.SlugRedirects.Add(new SlugRedirect(SeoTargetType.Creator, "old-" + current, artist.Id, DateTime.UtcNow)); return Task.CompletedTask; });
        using IHost host = await StartAsync();
        // The test server's client never follows redirects, so the 301 itself is visible.
        using HttpClient noRedirect = host.GetTestServer().CreateClient();

        HttpResponseMessage shell = await noRedirect.GetAsync($"/api/v1/public/seo-shell/creator/old-{current}");
        shell.StatusCode.Should().Be(HttpStatusCode.MovedPermanently);
        shell.Headers.Location!.OriginalString.Should().Be($"/artist/{current}");
        HttpResponseMessage payload = await noRedirect.GetAsync($"/api/v1/public/seo/creator/old-{current}");
        payload.StatusCode.Should().Be(HttpStatusCode.MovedPermanently);
        payload.Headers.Location!.OriginalString.Should().Be($"/artist/{current}");
    }

    private async Task<Artist> ArtistAsync(Guid id)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.Artists.SingleAsync(a => a.Id == id);
    }

    [Fact]
    public async Task AThinCreatorPage_IsNoindexInTheShell()
    {
        (Artist artist, _) = await PublishedAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string slug = (await ArtistAsync(artist.Id)).Slug!;
        string html = await client.GetStringAsync($"/api/v1/public/seo-shell/creator/{slug}");
        html.Should().Contain("<meta name=\"robots\" content=\"noindex,follow\" />");
    }

    [Fact]
    public async Task RobotsTxt_AndTheReleasePage()
    {
        (Artist artist, Track track) = await PublishedAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        string robots = await client.GetStringAsync("/robots.txt");
        robots.Should().Contain($"Sitemap: {Site}/sitemap.xml").And.Contain("Disallow: /api/");

        PublicReleaseResponse release = (await client.GetFromJsonAsync<PublicReleaseResponse>($"/api/v1/releases/{await ReleaseSlugAsync(track.ReleaseId)}"))!;
        release.Tracks.Select(t => t.Id).Should().Equal(track.Id);
        release.CreatorSlug.Should().Be((await ArtistAsync(artist.Id)).Slug);
    }

    /// <summary>One more published track on <paramref name="release"/>, with the seed's complete provenance (Fully AI).</summary>
    private async Task<Track> TrackOnReleaseAsync(Release release, Artist artist)
    {
        DateTime now = DateTime.UtcNow;
        await using AppDbContext db = fixture.CreateDbContext();
        Track track = new(release.Id, artist.Id, "Seed Track", CatalogSeed.Unique("track"), null);
        track.BeginProcessing(now);
        track.MarkProcessed(now);
        CatalogSeed.AttachProvenance(track, artist.UserId ?? Guid.NewGuid());
        track.Publish(now, CatalogSeed.KnownVersions);
        db.Tracks.Add(track);
        await db.SaveChangesAsync();
        return track;
    }

    // PD100 (D49): a release page's rows carry the same label as every other track row, so the row tag can show there.
    [Fact]
    public async Task TheReleasePage_CarriesEachTracksAiClassification_AndStillLeavesOutHiddenAndTakenDownTracks()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (Release release, Track fullyAi) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        Track assisted = await TrackOnReleaseAsync(release, artist);
        Track noProvenance = await TrackOnReleaseAsync(release, artist);
        Track hidden = await TrackOnReleaseAsync(release, artist);
        Track takenDown = await TrackOnReleaseAsync(release, artist);
        await MutateAsync(async db =>
        {
            // Human vocals: a person performed part of it, so the label is AI-assisted (AS1).
            (await db.TrackProvenances.SingleAsync(p => p.TrackId == assisted.Id)).Declare(
                new ProvenanceDetails(AiGeneratorSeed.Suno, false, "v5", null,
                    ProvenanceParts.FromV1(VocalsMode.HumanVocals, HumanEditing.None), "Pro", DownloadChannel.GeneratorWebsite, null),
                DateTime.UtcNow);
            db.TrackProvenances.Remove(await db.TrackProvenances.SingleAsync(p => p.TrackId == noProvenance.Id));
            (await db.Tracks.SingleAsync(t => t.Id == hidden.Id)).Hide("x", DateTime.UtcNow);
            (await db.Tracks.SingleAsync(t => t.Id == takenDown.Id)).TakeDown(Guid.NewGuid(), DateTime.UtcNow);
        });
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        PublicReleaseResponse page = (await client.GetFromJsonAsync<PublicReleaseResponse>($"/api/v1/releases/{release.Slug}"))!;

        page.Tracks.ToDictionary(t => t.Id, t => t.AiClassification).Should().BeEquivalentTo(new Dictionary<Guid, string?>
        {
            [fullyAi.Id] = nameof(AiClassification.FullyAi),
            [assisted.Id] = nameof(AiClassification.AiAssisted),
            [noProvenance.Id] = null,
        });
        page.Tracks.Single(t => t.Id == noProvenance.Id).GeneratorName.Should().BeNull();
        page.Tracks.Select(t => t.Id).Should().NotContain([hidden.Id, takenDown.Id], "the visibility rule is unchanged");

        // The wire name the frontend reads.
        string json = await client.GetStringAsync($"/api/v1/releases/{release.Slug}");
        json.Should().Contain("\"aiClassification\":\"FullyAi\"").And.Contain("\"aiClassification\":\"AiAssisted\"").And.Contain("\"aiClassification\":null");
    }

    // UX9 (2026-11-28): /features and /faq were deleted and /pricing is routed only while Billing is on.
    [Fact]
    public async Task ThePagesShard_ListsExactlyTheHomePageDiscoverAndContact()
    {
        await RegenerateAsync();

        string pages = await ShardAsync("pages-1");

        List<string> locs = System.Text.RegularExpressions.Regex.Matches(pages, "<loc>([^<]+)</loc>")
            .Select(m => m.Groups[1].Value).ToList();
        locs.Should().BeEquivalentTo([$"{Site}/", $"{Site}/discover", $"{Site}/contact"]);
    }

    [Fact]
    public async Task TheSitemap_ListsOnlyVisibleIndexablePages_AndATakedownDropsTheUrlOnRegeneration()
    {
        (Artist artist, Track first) = await PublishedAsync();
        (_, Track second) = await PublishedAsync(artist);
        (_, Track third) = await PublishedAsync(artist);
        (_, Track hidden) = await PublishedAsync();
        await MutateAsync(async db => (await db.Tracks.SingleAsync(t => t.Id == hidden.Id)).Hide("x", DateTime.UtcNow));
        string creatorSlug = (await ArtistAsync(artist.Id)).Slug!;

        await RegenerateAsync();
        string tracks = await ShardAsync("tracks-1");
        tracks.Should().Contain($"{Site}/track/{first.Slug}").And.Contain($"{Site}/track/{second.Slug}").And.NotContain(hidden.Slug);
        (await ShardAsync("creators-1")).Should().Contain($"{Site}/artist/{creatorSlug}");

        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string index = await client.GetStringAsync("/sitemap.xml");
        index.Should().Contain($"{Site}/sitemaps/tracks-1.xml").And.Contain("<sitemapindex");
        HttpResponseMessage shard = await client.GetAsync("/sitemaps/tracks-1.xml");
        shard.StatusCode.Should().Be(HttpStatusCode.OK);
        shard.Headers.CacheControl!.MaxAge.Should().Be(TimeSpan.FromHours(1));
        (await client.GetAsync("/sitemaps/../secrets.xml")).StatusCode.Should().NotBe(HttpStatusCode.OK);

        await MutateAsync(async db => (await db.Tracks.SingleAsync(t => t.Id == first.Id)).TakeDown(Guid.NewGuid(), DateTime.UtcNow));
        await RegenerateAsync();
        (await ShardAsync("tracks-1")).Should().NotContain(first.Slug).And.Contain(third.Slug);
        (await ShardAsync("creators-1")).Should().NotContain($"/artist/{creatorSlug}<", "two visible tracks is below the thin-page threshold");
    }

    private async Task RegenerateAsync()
    {
        await using AppDbContext db = fixture.CreateDbContext();
        IAppSettings settings = Substitute.For<IAppSettings>();
        settings.BaseUrl.Returns(Site);
        IOptions<SeoOptions> options = Options.Create(new SeoOptions());
        await new SitemapRegenerationJob(new SitemapBuilder(db, options, new InMemoryR2Service()), _storage, settings, options, NullLogger<SitemapRegenerationJob>.Instance)
            .RunAsync(null);
    }

    /// <summary>A shard's XML, or empty when the type has no indexable pages (the job deletes shards it no longer needs).</summary>
    private async Task<string> ShardAsync(string name)
    {
        string key = $"seo/sitemaps/{name}.xml";
        if (await _storage.HeadAsync(key, default) is null) return string.Empty;
        await using Stream s = await _storage.OpenReadAsync(key, default);
        using StreamReader reader = new(s, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }
}
