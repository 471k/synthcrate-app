using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Public.Queries;
using SynthCrate.Application.Seo;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;
using SynthCrate.UnitTests.Plays;

namespace SynthCrate.UnitTests.Seo;

public class SlugGeneratorTests
{
    [Theory]
    [InlineData("Café Déjà Vu", "cafe-deja-vu")]
    [InlineData("  Hello,   World!! ", "hello-world")]
    [InlineData("Ünïcödé Ärtist", "unicode-artist")]
    [InlineData("🔥 Fire Track 🔥", "fire-track")]
    [InlineData("日本語", "")]
    [InlineData("../../etc/passwd", "etc-passwd")]
    public void Generate_IsAsciiLowercaseHyphenated(string input, string expected) =>
        SlugGenerator.Generate(input).Should().Be(expected);

    [Fact]
    public void Generate_CapsAt80_WithoutATrailingHyphen()
    {
        string slug = SlugGenerator.Generate(string.Join(' ', Enumerable.Repeat("word", 40)));
        slug.Length.Should().BeLessThanOrEqualTo(SlugGenerator.MaxLength);
        slug.Should().NotEndWith("-");
    }

    [Fact]
    public void Collisions_GetAShortIdSuffix_WithinTheCap()
    {
        Guid id = Guid.Parse("0123456789abcdef0123456789abcdef");
        SlugGenerator.WithShortId("night-drive", id).Should().Be("night-drive-01234567");
        SlugGenerator.WithShortId(new string('a', 80), id).Length.Should().BeLessThanOrEqualTo(SlugGenerator.MaxLength);
        SlugGenerator.WithShortId("", id).Should().Be("01234567");
    }
}

public class JsonLdTests
{
    private static readonly HashSet<string> RecordingProps = ["@type", "name", "url", "byArtist", "inAlbum", "duration", "genre", "datePublished", "image", "description"];
    private static readonly HashSet<string> AlbumProps = ["@type", "name", "url", "byArtist", "numTracks", "track", "datePublished", "image"];

    [Fact]
    public void ARecording_IsValidJson_WithAbsoluteUrls_NoNulls_AndOnlyAllowedProperties()
    {
        string json = JsonLd.Serialize(JsonLd.Graph(JsonLd.MusicRecording("Night Drive", "https://synthcrate.test/track/night-drive",
            JsonLd.ArtistRef("Ana", "https://synthcrate.test/artist/ana"), null, 185_000, null, new DateTime(2026, 11, 27), null, "Made with AI.")));

        JsonNode node = JsonNode.Parse(json)!;
        JsonObject recording = node["@graph"]![0]!.AsObject();
        recording.Select(p => p.Key).Should().BeSubsetOf(RecordingProps);
        recording.Select(p => p.Value).Should().NotContainNulls();
        recording["duration"]!.GetValue<string>().Should().Be("PT3M5S");
        recording.ContainsKey("inAlbum").Should().BeFalse();
        recording.ContainsKey("genre").Should().BeFalse();
        Uri.IsWellFormedUriString(recording["url"]!.GetValue<string>(), UriKind.Absolute).Should().BeTrue();
        json.Should().NotContain("aggregateRating").And.NotContain("review");
    }

    [Fact]
    public void AScriptBreakoutInATitle_IsNeutralised()
    {
        string json = JsonLd.Serialize(JsonLd.Graph(JsonLd.MusicRecording("</script><script>alert(1)</script> & \"x\"",
            "https://synthcrate.test/track/x", JsonLd.ArtistRef("A", null), null, null, null, null, null, null)));

        json.Should().NotContain("</script>").And.NotContain("<").And.NotContain(">").And.NotContain("&");
        JsonNode.Parse(json)!["@graph"]![0]!["name"]!.GetValue<string>().Should().StartWith("</script>");
    }

    [Fact]
    public void AnAlbum_ListsItsTracks_AsAnItemList()
    {
        JsonObject album = JsonLd.MusicAlbum("Release", "https://synthcrate.test/release/r", JsonLd.ArtistRef("A", null),
            [("One", "https://synthcrate.test/track/one"), ("Two", "https://synthcrate.test/track/two")], null, null);
        JsonObject parsed = JsonNode.Parse(JsonLd.Serialize(album))!.AsObject();
        parsed.Select(p => p.Key).Should().BeSubsetOf(AlbumProps);
        parsed["numTracks"]!.GetValue<int>().Should().Be(2);
        parsed["track"]!["itemListElement"]![1]!["position"]!.GetValue<int>().Should().Be(2);
    }

    [Theory]
    [InlineData(185_000, "PT3M5S")]
    [InlineData(59_000, "PT0M59S")]
    [InlineData(3_725_000, "PT1H2M5S")]
    public void Durations_AreIso8601(int ms, string expected) => JsonLd.IsoDuration(ms).Should().Be(expected);
}

public class SitemapShardTests
{
    private static List<SitemapUrlEntry> Urls(int n, int slugLength = 20) =>
        Enumerable.Range(0, n).Select(i => new SitemapUrlEntry($"/track/{i.ToString().PadLeft(slugLength, 'a')}", new DateTime(2026, 11, 28))).ToList();

    [Fact]
    public void SplitsAtTheUrlLimit()
    {
        List<string> shards = SitemapShards.Split(Urls(25), "https://synthcrate.test", maxUrls: 10, maxBytes: int.MaxValue);
        shards.Should().HaveCount(3);
        shards.Select(s => CountOf(s, "<url>")).Should().Equal(10, 10, 5);
    }

    [Fact]
    public void SplitsAtTheByteLimit_WhicheverComesFirst()
    {
        int oneEntry = Encoding.UTF8.GetByteCount("<url><loc>https://synthcrate.test/track/" + new string('a', 20) + "</loc><lastmod>2026-11-28</lastmod></url>");
        int maxBytes = 200 + oneEntry * 4;
        List<string> shards = SitemapShards.Split(Urls(10), "https://synthcrate.test", maxUrls: 1000, maxBytes: maxBytes);
        shards.Should().HaveCountGreaterThan(1);
        shards.Should().OnlyContain(s => Encoding.UTF8.GetByteCount(s) <= maxBytes);
        shards.Sum(s => CountOf(s, "<url>")).Should().Be(10);
    }

    [Fact]
    public void AFullShardAtTheDefaultUrlLimit_StaysUnderGoogles50MegabytesAndTheDefaultByteLimit()
    {
        SeoOptions defaults = new();
        // Longest realistic URLs: an 80-character slug on a long production host.
        List<SitemapUrlEntry> urls = Urls(defaults.SitemapShardMaxUrls, slugLength: 80);
        List<string> shards = SitemapShards.Split(urls, "https://www.a-rather-long-production-domain-name.example", defaults.SitemapShardMaxUrls, defaults.SitemapShardMaxBytes);
        shards.Should().ContainSingle();
        long bytes = Encoding.UTF8.GetByteCount(shards[0]);
        bytes.Should().BeLessThan(50L * 1024 * 1024).And.BeLessThanOrEqualTo(defaults.SitemapShardMaxBytes);
    }

    [Fact]
    public void TheIndex_ListsShardsWithEscapedLocations()
    {
        string index = SitemapShards.Index([("https://synthcrate.test/sitemaps/tracks-1.xml", new DateTime(2026, 11, 28)), ("https://synthcrate.test/sitemaps/a&b-1.xml", null)]);
        index.Should().Contain("<sitemapindex").And.Contain("<lastmod>2026-11-28</lastmod>").And.Contain("a&amp;b");
    }

    private static int CountOf(string haystack, string needle) => (haystack.Length - haystack.Replace(needle, "").Length) / needle.Length;
}

public class SeoPayloadTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 9, 0, 0, DateTimeKind.Utc);
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly ICatalogCache _cache = Substitute.For<ICatalogCache>();
    private readonly IAppSettings _settings = Substitute.For<IAppSettings>();
    private readonly IR2Service _r2 = Substitute.For<IR2Service>();

    public SeoPayloadTests()
    {
        _settings.BaseUrl.Returns("https://synthcrate.test/");
        _cache.GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((string?)null);
    }

    private SeoPayloadBuilder Sut() => new(_db, _settings, _cache, Options.Create(new SeoOptions()), _r2);

    [Fact]
    public async Task ATrack_HasItsTemplatedTitle_AbsoluteCanonical_MusicSong_AndNoAudio()
    {
        Track track = await PlaySeed.VisibleTrackAsync(_db, Now, slug: "night-drive");
        SeoPayloadResponse p = await Sut().BuildAsync(SeoPageType.Track, "night-drive", default);

        p.Title.Should().Be("Track by Ada Synth | SynthCrate");
        p.Canonical.Should().Be("https://synthcrate.test/track/night-drive");
        p.Robots.Should().Be(SeoPayloadBuilder.Index);
        p.Og.Type.Should().Be("music.song");
        p.Og.Audio.Should().BeNull("no public preview rendition exists, so none is invented");
        p.Description.Length.Should().BeLessThanOrEqualTo(160);
        JsonNode.Parse(p.JsonLd)!["@graph"]![0]!["@type"]!.GetValue<string>().Should().Be("MusicRecording");
        track.Should().NotBeNull();
        await _cache.Received(1).SetAsync(CatalogCacheKeys.SeoTrack("night-drive"), Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HiddenIs404_TakenDownIs410_AndAnOldSlugIs301()
    {
        Track hidden = await PlaySeed.VisibleTrackAsync(_db, Now, slug: "hidden");
        hidden.Hide("x", Now);
        Track removed = await PlaySeed.VisibleTrackAsync(_db, Now, slug: "removed");
        removed.TakeDown(Guid.NewGuid(), Now);
        Track moved = await PlaySeed.VisibleTrackAsync(_db, Now, slug: "new-slug");
        _db.SlugRedirects.Add(new SlugRedirect(SeoTargetType.Track, "old-slug", moved.Id, Now));
        await _db.SaveChangesAsync();

        await Sut().Invoking(s => s.BuildAsync(SeoPageType.Track, "hidden", default)).Should().ThrowAsync<NotFoundException>();
        await Sut().Invoking(s => s.BuildAsync(SeoPageType.Track, "removed", default)).Should().ThrowAsync<GoneException>();
        (await Sut().Invoking(s => s.BuildAsync(SeoPageType.Track, "old-slug", default)).Should().ThrowAsync<MovedPermanentlyException>())
            .Which.Location.Should().Be("/track/new-slug");
    }

    [Fact]
    public async Task ThinCreatorPages_AreNoindexFollow_UntilTheyHaveEnoughVisibleTracks()
    {
        Guid user = Guid.NewGuid();
        Track first = await PlaySeed.VisibleTrackAsync(_db, Now, creatorUserId: user);
        Artist artist = _db.Artists.Single(a => a.Id == first.ArtistId);
        artist.SetSlug("ada");
        await AddTracksAsync(artist, 1);
        await _db.SaveChangesAsync();

        (await Sut().BuildAsync(SeoPageType.Creator, "ada", default)).Robots.Should().Be(SeoPayloadBuilder.NoIndex);

        await AddTracksAsync(artist, 1);
        SeoPayloadResponse indexed = await Sut().BuildAsync(SeoPageType.Creator, "ada", default);
        indexed.Robots.Should().Be(SeoPayloadBuilder.Index);
        indexed.Og.Type.Should().Be("profile");
        indexed.Canonical.Should().Be("https://synthcrate.test/artist/ada");
        indexed.Links.Should().HaveCount(3);
    }

    [Fact]
    public async Task UnknownChartsAndGenres_Are404()
    {
        await Sut().Invoking(s => s.BuildAsync(SeoPageType.Chart, "nope", default)).Should().ThrowAsync<NotFoundException>();
        await Sut().Invoking(s => s.BuildAsync(SeoPageType.Genre, "nope", default)).Should().ThrowAsync<NotFoundException>();
        (await Sut().BuildAsync(SeoPageType.Chart, "top-100", default)).Robots.Should().Be(SeoPayloadBuilder.NoIndex, "an empty chart is a thin page");
    }

    [Fact]
    public async Task ACachedPayload_IsServedWithoutTheDatabase()
    {
        SeoPayloadResponse cached = new("T", "D", "https://synthcrate.test/track/x", "index,follow",
            new SeoOpenGraphResponse("music.song", "T", "D", "https://synthcrate.test/track/x", "https://synthcrate.test/og-image.png", null), "{}", "T", []);
        _cache.GetAsync(CatalogCacheKeys.SeoTrack("x"), Arg.Any<CancellationToken>())
            .Returns(JsonSerializer.Serialize(cached, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        (await Sut().BuildAsync(SeoPageType.Track, "x", default)).Should().BeEquivalentTo(cached);
    }

    [Fact]
    public async Task TheShell_CarriesExactlyThePayloadsHead()
    {
        await PlaySeed.VisibleTrackAsync(_db, Now, slug: "night-drive");
        SeoPayloadResponse p = await Sut().BuildAsync(SeoPageType.Track, "night-drive", default);
        string html = SeoShellRenderer.Render(p);

        html.Should().Contain($"<title>{System.Net.WebUtility.HtmlEncode(p.Title)}</title>");
        html.Should().Contain($"<link rel=\"canonical\" href=\"{p.Canonical}\" />");
        html.Should().Contain($"<meta name=\"robots\" content=\"{p.Robots}\" />");
        html.Should().Contain($"<script type=\"application/ld+json\">{p.JsonLd}</script>");
    }

    [Fact]
    public async Task TheEmbedCard_HasTheSitesColours_AndStaysASelfContainedPage()
    {
        await PlaySeed.VisibleTrackAsync(_db, Now, slug: "night-drive");
        SeoPayloadResponse p = await Sut().BuildAsync(SeoPageType.Track, "night-drive", default);
        string html = EmbedRenderer.Render(p, p.Og.Image);

        html.Should().Contain("background:#131314;color:#F1F1F2").And.Contain("color:#A9A9AD").And.Contain("background:#6CFF3A;color:#0E1F07");
        html.Should().Contain("a:focus-visible{outline:3px solid #F1F1F2");
        html.Should().Contain("min-height:44px").And.Contain("Listen on SynthCrate").And.Contain($"href=\"{p.Canonical}\" target=\"_blank\"");
        html.Should().NotContain("<script").And.NotContain("url(").And.NotContain("@import").And.NotContain(" style=").And.NotContain("rel=\"stylesheet\"");
        System.Text.RegularExpressions.Regex.Matches(html, "#[0-9A-Fa-f]{3,6}(?=[;}])").Select(m => m.Value).Distinct()
            .Should().BeEquivalentTo(["#131314", "#F1F1F2", "#A9A9AD", "#6CFF3A", "#0E1F07"], "the card uses the site's palette and nothing else");
    }

    [Fact]
    public async Task RobotsTxt_ListsTheSitemap_AndKeepsAppPagesCrawlableForTheirNoindex()
    {
        string robots = await new GetRobotsTxtHandler(_settings).Handle(new GetRobotsTxtQuery(), default);
        robots.Should().Contain("Sitemap: https://synthcrate.test/sitemap.xml").And.Contain("Disallow: /api/");
        robots.Should().NotContain("Disallow: /creator").And.NotContain("Disallow: /platform");
    }

    private async Task AddTracksAsync(Artist artist, int count)
    {
        for (int i = 0; i < count; i++)
        {
            Release release = new(artist.Id, "R", "r-" + Guid.NewGuid().ToString("N")[..8]);
            Track t = new(release.Id, artist.Id, "Extra", "x-" + Guid.NewGuid().ToString("N")[..8], null);
            t.BeginProcessing(Now);
            t.MarkProcessed(Now);
            t.WithAttestedProvenance(Now);
            t.PublishAsSeeded(Now);
            release.Publish(Now);
            _db.Releases.Add(release);
            _db.Tracks.Add(t);
        }
        await _db.SaveChangesAsync();
    }
}

/// <summary>UX2 and UX3: validators for the catalog front page's reads and the public creator page.</summary>
public class PublicCatalogValidatorTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(12, true)]
    [InlineData(50, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(51, false)]
    public void PublicTrackList_AllowsAPageSizeOfOneToFifty(int pageSize, bool valid) =>
        new GetPublicTrackListValidator().Validate(new GetPublicTrackListQuery(1, pageSize, null, null, null)).IsValid.Should().Be(valid);

    [Theory]
    [InlineData(0, null, false)]
    [InlineData(1, "HumanVocals", true)]
    [InlineData(1, "instrumental", true)]
    [InlineData(1, "Shouting", false)]
    public void PublicTrackList_NeedsAPageFromOne_AndAKnownVocalsName(int page, string? vocals, bool valid) =>
        new GetPublicTrackListValidator().Validate(new GetPublicTrackListQuery(page, 12, null, null, vocals)).IsValid.Should().Be(valid);

    [Theory]
    [InlineData(null, true)]
    [InlineData("FullyAi", true)]
    [InlineData("aiassisted", true)]
    [InlineData("AIASSISTED", true)]
    [InlineData("Human", false)]
    [InlineData("x", false)]
    public void PublicTrackList_AcceptsOnlyAKnownAiClassificationName(string? classification, bool valid) =>
        new GetPublicTrackListValidator().Validate(new GetPublicTrackListQuery(1, 12, null, null, null, null, classification)).IsValid.Should().Be(valid);

    [Theory]
    [InlineData(null, true)]
    [InlineData("newest", true)]
    [InlineData("oldest", true)]
    [InlineData("title", true)]
    [InlineData("Newest", false)]
    [InlineData("plays", false)]
    [InlineData("x", false)]
    [InlineData("", false)]
    public void PublicTrackList_AcceptsOnlyTheThreeLowerCaseSorts(string? sort, bool valid) =>
        new GetPublicTrackListValidator().Validate(new GetPublicTrackListQuery(1, 12, null, null, null, sort)).IsValid.Should().Be(valid);

    // D53 (L5): the release-date filter takes 7d, 30d or 365d, exactly; anything else is 422 (empty means none, like the other filters).
    [Theory]
    [InlineData(null, true)]
    [InlineData("7d", true)]
    [InlineData("30d", true)]
    [InlineData("365d", true)]
    [InlineData("", true)]
    [InlineData("7D", false)]
    [InlineData("1d", false)]
    [InlineData("week", false)]
    [InlineData("-7d", false)]
    public void PublicTrackList_Released_TakesTheThreePeriodsOnly(string? released, bool valid) =>
        new GetPublicTrackListValidator().Validate(new GetPublicTrackListQuery(1, 12, null, null, null, null, null, released)).IsValid.Should().Be(valid);

    [Theory]
    [InlineData("ana-kola", true)]
    [InlineData("", false)]
    public void PublicCreator_RequiresASlug(string slug, bool valid) =>
        new GetPublicCreatorValidator().Validate(new GetPublicCreatorQuery(slug)).IsValid.Should().Be(valid);

    [Fact]
    public void PublicCreator_RejectsASlugOver120Characters() =>
        new GetPublicCreatorValidator().Validate(new GetPublicCreatorQuery(new string('a', 121))).IsValid.Should().BeFalse();

    [Fact]
    public void PublicGenreList_HasNothingToReject() =>
        new GetPublicGenreListValidator().Validate(new GetPublicGenreListQuery()).IsValid.Should().BeTrue();
}
