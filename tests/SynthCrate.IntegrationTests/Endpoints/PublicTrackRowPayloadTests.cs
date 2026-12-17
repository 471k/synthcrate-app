using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.AiDetection;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Plays;
using SynthCrate.Application.Seo;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Charts;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Provenance;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Persistence.Configurations;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D24 P2 (DP3): every track-row surface (the browse list, a genre page, a creator page, a current chart and the staff
/// picks, public and admin) carries the row's length, publish date, own genre, declared vocals and (D37 AI2) the AI
/// involvement label, and nulls for a track
/// with no genre and no provenance. A track's genre is a family (D50 GS1): its rows name the family, also when the track
/// has one of the family's sub-genres and when the genre page is narrowed to that sub-genre. D58 (PD132): every row
/// surface, the release page's included, also carries the five part origins as one code in the parts' declared order,
/// and null for a track with no provenance.
/// </summary>
[Collection("Database")]
public class PublicTrackRowPayloadTests(DatabaseFixture fixture)
{
    private static readonly DateTime Published = new(2097, 6, 15, 10, 30, 0, DateTimeKind.Utc);
    private const int Length = 245_000;

    private async Task<IHost> StartAsync() =>
        await ApiTestHost.StartAsync(fixture, e =>
        {
            e.MapCatalogEndpoints();
            e.MapSeoEndpoints();
            e.MapPlayEndpoints();
        }, services =>
        {
            IAppSettings settings = Substitute.For<IAppSettings>();
            settings.BaseUrl.Returns("https://synthcrate.test");
            services.AddSingleton(settings);
            services.AddSingleton<ICatalogCache>(new RecordingCatalogCache());
            services.AddOptions<SeoOptions>();
            services.AddOptions<AiDetectionOptions>();
            services.AddScoped<SeoPayloadBuilder>();
            services.AddSingleton(Options.Create(new PlayOptions
            {
                TokenKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                HashPepper = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            }));
            services.AddScoped<IPlayClientContext, HttpPlayClientContext>();
            services.AddSingleton(new InMemoryPlayTokenReplayStore());
        });

    private sealed record World(Artist Artist, Genre Parent, Genre Child, Track Full, Track Bare, Track Mixed, Release MixedRelease,
        Release BareRelease);

    /// <summary>D58: the code of the seed's declaration (AI vocals, edited by a person: post-production Human).</summary>
    private const string FullCode = "AAAAH";

    /// <summary>D58: a valid declaration whose five parts use all four origins: composition AI, lyrics person, vocals
    /// AI-assisted, no instruments, mixing by a person.</summary>
    private const string MixedCode = "AHSNH";

    /// <summary>
    /// One creator with two published tracks: <c>Full</c> in a genre and one of its sub-genres, with a length, a set publish date and declared
    /// provenance (AI-generated vocals); <c>Bare</c> with no genre and its provenance row removed.
    /// </summary>
    private async Task<World> SeedAsync()
    {
        string tag = Guid.NewGuid().ToString("N")[..8];
        Genre parent = new($"Rows {tag}", $"rows-{tag}");
        Genre child = new($"Rows {tag} Child", $"rows-{tag}-child", parent.Id);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            db.Genres.AddRange(parent, child);
            await db.SaveChangesAsync();
        }
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track full) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        (Release bareRelease, Track bare) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        (Release mixedRelease, Track mixed) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track f = await db.Tracks.SingleAsync(t => t.Id == full.Id);
            f.Edit(f.Title, parent.Id, child.Id, DateTime.UtcNow);
            db.Entry(f).Property(t => t.DurationMs).CurrentValue = Length;
            db.Entry(f).Property(t => t.PublishedAt).CurrentValue = Published;
            db.TrackProvenances.Remove(await db.TrackProvenances.SingleAsync(p => p.TrackId == bare.Id));
            Track m = await db.Tracks.SingleAsync(t => t.Id == mixed.Id);
            m.Edit(m.Title, parent.Id, null, DateTime.UtcNow);
            TrackProvenance mp = await db.TrackProvenances.SingleAsync(p => p.TrackId == mixed.Id);
            mp.Declare(new ProvenanceDetails(AiGeneratorSeed.Suno, false, "v5", null,
                new ProvenanceParts(new(PartOrigin.AiGenerated), new(PartOrigin.Human), new(PartOrigin.AiAssisted),
                    new(PartOrigin.NotApplicable), new(PartOrigin.Human)),
                "Pro", DownloadChannel.GeneratorWebsite, null), DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        return new World(artist, parent, child, full, bare, mixed, mixedRelease, bareRelease);
    }

    private static void ShouldBeFull(ChartTrackResponse row, World w)
    {
        row.DurationMs.Should().Be(Length);
        row.PublishedAt.Should().Be(Published);
        row.GenreName.Should().Be(w.Parent.Name);
        row.GenreSlug.Should().Be(w.Parent.Slug);
        row.VocalsMode.Should().Be(nameof(VocalsMode.SyntheticVocals));
        row.AiClassification.Should().Be(nameof(AiClassification.FullyAi));
        row.GeneratorName.Should().NotBeNull();
        row.PartOrigins.Should().Be(FullCode);
    }

    [Fact]
    public async Task TheBrowseList_GenrePage_AndCreatorPage_CarryLengthDateGenreAndVocals()
    {
        World w = await SeedAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        // Rows name the family (the Genre column), with or without the sub-genre filter.
        PublicTrackListResponse list = (await client.GetFromJsonAsync<PublicTrackListResponse>($"/api/v1/tracks?genre={w.Parent.Slug}&pageSize=50"))!;
        ShouldBeFull(list.Tracks.Single(t => t.Id == w.Full.Id), w);

        PublicGenreResponse genre = (await client.GetFromJsonAsync<PublicGenreResponse>($"/api/v1/genres/{w.Parent.Slug}"))!;
        ShouldBeFull(genre.Tracks.Single(t => t.Id == w.Full.Id), w);
        PublicGenreResponse narrowed = (await client.GetFromJsonAsync<PublicGenreResponse>($"/api/v1/genres/{w.Parent.Slug}?sub={w.Child.Slug}"))!;
        ShouldBeFull(narrowed.Tracks.Single(), w);

        PublicCreatorResponse creator = (await client.GetFromJsonAsync<PublicCreatorResponse>($"/api/v1/creators/{w.Artist.Slug}"))!;
        ShouldBeFull(creator.Tracks.Single(t => t.Id == w.Full.Id), w);

        ChartTrackResponse bare = creator.Tracks.Single(t => t.Id == w.Bare.Id);
        (bare.DurationMs, bare.GenreName, bare.GenreSlug, bare.VocalsMode, bare.GeneratorName).Should().Be(((int?)null, (string?)null, (string?)null, (string?)null, (string?)null));
        bare.AiClassification.Should().BeNull();
        bare.PartOrigins.Should().BeNull();
        bare.PublishedAt.Should().NotBeNull(); // published by the seed
    }

    [Fact]
    public async Task TheFivePartOrigins_ReachEveryRowSurface_InTheirDeclaredOrder_AndAreNullWithoutProvenance()
    {
        World w = await SeedAsync();
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            ChartSnapshot snapshot = new(ChartType.GenreTop100, w.Parent.Id, ChartPeriodType.Weekly,
                new DateOnly(2097, 6, 9), new DateOnly(2097, 6, 15), 1, DateTime.UtcNow);
            db.ChartSnapshots.Add(snapshot);
            db.ChartSnapshotEntries.Add(new ChartSnapshotEntry(snapshot.Id, 1, w.Mixed.Id, 10m, 10, null));
            db.ChartSnapshotEntries.Add(new ChartSnapshotEntry(snapshot.Id, 2, w.Full.Id, 9m, 9, null));
            await db.SaveChangesAsync();
        }
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        PublicTrackListResponse list = (await client.GetFromJsonAsync<PublicTrackListResponse>($"/api/v1/tracks?genre={w.Parent.Slug}&pageSize=50"))!;
        list.Tracks.Single(t => t.Id == w.Mixed.Id).PartOrigins.Should().Be(MixedCode);
        list.Tracks.Single(t => t.Id == w.Full.Id).PartOrigins.Should().Be(FullCode);

        PublicGenreResponse genre = (await client.GetFromJsonAsync<PublicGenreResponse>($"/api/v1/genres/{w.Parent.Slug}"))!;
        genre.Tracks.Single(t => t.Id == w.Mixed.Id).PartOrigins.Should().Be(MixedCode);

        PublicCreatorResponse creator = (await client.GetFromJsonAsync<PublicCreatorResponse>($"/api/v1/creators/{w.Artist.Slug}"))!;
        creator.Tracks.Single(t => t.Id == w.Mixed.Id).PartOrigins.Should().Be(MixedCode);
        creator.Tracks.Single(t => t.Id == w.Bare.Id).PartOrigins.Should().BeNull();

        // The chart reads its rows through its own projection, not ChartTracks.Map: same code, same order.
        ChartResponse chart = (await client.GetFromJsonAsync<ChartResponse>($"/api/v1/charts/genre-top-100?genre={w.Parent.Slug}"))!;
        chart.Entries.Select(e => (e.Track.Id, e.Track.PartOrigins)).Should().Equal((w.Mixed.Id, MixedCode), (w.Full.Id, FullCode));

        PublicReleaseResponse release = (await client.GetFromJsonAsync<PublicReleaseResponse>($"/api/v1/releases/{w.MixedRelease.Slug}"))!;
        release.Tracks.Single().PartOrigins.Should().Be(MixedCode);
        PublicReleaseResponse bareRelease = (await client.GetFromJsonAsync<PublicReleaseResponse>($"/api/v1/releases/{w.BareRelease.Slug}"))!;
        bareRelease.Tracks.Single().PartOrigins.Should().BeNull();
    }

    [Fact]
    public async Task ACurrentChart_CarriesTheSameFields()
    {
        World w = await SeedAsync();
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            ChartSnapshot snapshot = new(ChartType.GenreTop100, w.Parent.Id, ChartPeriodType.Weekly,
                new DateOnly(2097, 6, 9), new DateOnly(2097, 6, 15), 1, DateTime.UtcNow);
            db.ChartSnapshots.Add(snapshot);
            db.ChartSnapshotEntries.Add(new ChartSnapshotEntry(snapshot.Id, 1, w.Full.Id, 10m, 10, null));
            await db.SaveChangesAsync();
        }
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        ChartResponse chart = (await client.GetFromJsonAsync<ChartResponse>($"/api/v1/charts/genre-top-100?genre={w.Parent.Slug}"))!;
        ShouldBeFull(chart.Entries.Single().Track, w);
    }

    [Fact]
    public async Task StaffPicks_PublicAndAdmin_CarryTheSameFields()
    {
        World w = await SeedAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string admin = ApiTestHost.Token(Guid.NewGuid(), "admin");

        HttpResponseMessage added = await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/platform/staff-picks", admin, new AddStaffPickRequest(w.Full.Slug));
        added.StatusCode.Should().Be(HttpStatusCode.Created);
        StaffPickResponse pick = (await added.Content.ReadFromJsonAsync<StaffPickResponse>())!;
        try
        {
            ShouldBeFull(pick.Track, w);

            ChartResponse chart = (await client.GetFromJsonAsync<ChartResponse>("/api/v1/charts/staff-picks?limit=100"))!;
            ShouldBeFull(chart.Entries.Single(e => e.Track.Id == w.Full.Id).Track, w);

            HttpResponseMessage adminList = await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/platform/staff-picks", admin);
            List<StaffPickResponse> picks = (await adminList.Content.ReadFromJsonAsync<List<StaffPickResponse>>())!;
            ShouldBeFull(picks.Single(p => p.Id == pick.Id).Track, w);
        }
        finally
        {
            await ApiTestHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/platform/staff-picks/{pick.Id}", admin);
        }
    }

    /// <summary>D60 (PD149): every row surface and the track page say whether the track has a preview to play.</summary>
    [Fact]
    public async Task RowsAndTheTrackPage_SayWhetherTheTrackHasAPreview()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (Release release, Track with) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        (_, Track without) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track t = await db.Tracks.SingleAsync(x => x.Id == with.Id);
            t.AttachPreview(SynthCrate.Application.Uploads.AudioKeys.Preview(t.Id), 1000, 0, 100_000, 128, DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        PublicCreatorResponse creator = (await client.GetFromJsonAsync<PublicCreatorResponse>($"/api/v1/creators/{artist.Slug}"))!;
        creator.Tracks.Single(t => t.Id == with.Id).HasPreview.Should().BeTrue();
        creator.Tracks.Single(t => t.Id == without.Id).HasPreview.Should().BeFalse();

        PublicReleaseResponse onRelease = (await client.GetFromJsonAsync<PublicReleaseResponse>($"/api/v1/releases/{release.Slug}"))!;
        onRelease.Tracks.Single(t => t.Id == with.Id).HasPreview.Should().BeTrue();

        (await client.GetFromJsonAsync<PublicTrackResponse>($"/api/v1/tracks/{with.Slug}"))!.HasPreview.Should().BeTrue();
        (await client.GetFromJsonAsync<PublicTrackResponse>($"/api/v1/tracks/{without.Slug}"))!.HasPreview.Should().BeFalse();
    }
}
