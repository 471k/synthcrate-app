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
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D24 P2 (DP3): every track-row surface (the browse list, a genre page, a creator page, a current chart and the staff
/// picks, public and admin) carries the row's length, publish date, own genre, declared vocals and (D37 AI2) the AI
/// involvement label, and nulls for a track
/// with no genre and no provenance. A track's genre is a family (D50 GS1): its rows name the family, also when the track
/// has one of the family's sub-genres and when the genre page is narrowed to that sub-genre.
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

    private sealed record World(Artist Artist, Genre Parent, Genre Child, Track Full, Track Bare);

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
        (_, Track bare) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track f = await db.Tracks.SingleAsync(t => t.Id == full.Id);
            f.Edit(f.Title, parent.Id, child.Id, DateTime.UtcNow);
            db.Entry(f).Property(t => t.DurationMs).CurrentValue = Length;
            db.Entry(f).Property(t => t.PublishedAt).CurrentValue = Published;
            db.TrackProvenances.Remove(await db.TrackProvenances.SingleAsync(p => p.TrackId == bare.Id));
            await db.SaveChangesAsync();
        }
        return new World(artist, parent, child, full, bare);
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
        bare.PublishedAt.Should().NotBeNull(); // published by the seed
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
}
