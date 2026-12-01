using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Catalog.Delete;
using SynthCrate.Application.Common.Behaviors;
using SynthCrate.Application.Seo;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D19 P3 (DL7, DL8): the admin "Recently deleted" list and restore. Only admins (403 for creators and listeners);
/// 404 for an item that isn't deleted; a restore brings the public page back and re-enqueues the chart rebuild; a
/// release restore brings back only the tracks deleted with it; nothing can be restored once its audio is purged.
/// </summary>
[Collection("Database")]
public class CatalogRestoreEndpointTests(DatabaseFixture fixture)
{
    private async Task<(IHost Host, IJobScheduler Jobs)> StartAsync()
    {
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
            services.AddSingleton<ICatalogCache>(new RecordingCatalogCache());
            services.AddSingleton(jobs);
            services.AddScoped<CatalogChangeEffects>();
            services.AddOptions<SeoOptions>();
            services.AddOptions<CatalogDeleteOptions>();
            services.AddScoped<SeoPayloadBuilder>();
            services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AuditLogBehavior<,>));
        });
        return (host, jobs);
    }

    private static string Admin => ApiTestHost.Token(Guid.NewGuid(), "admin");

    private async Task MutateAsync(Func<AppDbContext, Task> change)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        await change(db);
        await db.SaveChangesAsync();
    }

    private async Task<DateTime?> DeletedAtAsync<T>(Guid id) where T : AuditedEntity
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.Set<T>().IgnoreQueryFilters().Where(x => x.Id == id).Select(x => x.DeletedAt).SingleAsync();
    }

    [Fact]
    public async Task RestoringADeletedTrack_BringsThePublicPageBack_AndRebuildsItsCharts()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        (IHost host, IJobScheduler jobs) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/creator/tracks/{track.Id}", ApiTestHost.Token(userId, "creator")))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetAsync($"/api/v1/tracks/{track.Slug}")).StatusCode.Should().Be(HttpStatusCode.Gone);
        jobs.ClearReceivedCalls();

        DeletedCatalogPageResponse list = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/platform/catalog/deleted", Admin))
            .Content.ReadFromJsonAsync<DeletedCatalogPageResponse>())!;
        DeletedCatalogItemResponse item = list.Items.Single(i => i.Id == track.Id);
        item.Type.Should().Be("Track");
        item.CreatorName.Should().Be("Seed Creator");
        item.DaysLeft.Should().BeInRange(29, 30);
        item.StoragePurged.Should().BeFalse();
        list.RestoreDays.Should().Be(30);

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/platform/catalog/tracks/{track.Id}/restore", Admin))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await DeletedAtAsync<Track>(track.Id)).Should().BeNull();
        (await client.GetAsync($"/api/v1/tracks/{track.Slug}")).StatusCode.Should().Be(HttpStatusCode.OK);
        jobs.Received(1).EnqueueChartRebuildForTrack(track.Id);
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.AuditLogEntries.AnyAsync(a => a.TargetId == track.Id && a.Action == CatalogDeleteAudit.TrackRestored)).Should().BeTrue();
    }

    [Fact]
    public async Task RestoringARelease_BringsBackOnlyTheTracksDeletedWithIt()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (Release release, Track withRelease) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        Track earlier = new(release.Id, artist.Id, "Deleted earlier", CatalogSeed.Unique("track"), null);
        await MutateAsync(db => { db.Tracks.Add(earlier); return Task.CompletedTask; });
        (IHost host, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string creator = ApiTestHost.Token(userId, "creator");
        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/creator/tracks/{earlier.Id}", creator)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        await Task.Delay(10); // a distinct instant for the release delete
        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/creator/releases/{release.Id}", creator)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        DeletedCatalogPageResponse list = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/platform/catalog/deleted?pageSize=100", Admin))
            .Content.ReadFromJsonAsync<DeletedCatalogPageResponse>())!;
        list.Items.Should().Contain(i => i.Id == release.Id && i.Type == "Release" && i.TrackCount == 1);
        list.Items.Should().Contain(i => i.Id == earlier.Id && i.Type == "Track");
        list.Items.Should().NotContain(i => i.Id == withRelease.Id, "it is listed under its release");

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/platform/catalog/releases/{release.Id}/restore", Admin))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await DeletedAtAsync<Release>(release.Id)).Should().BeNull();
        (await DeletedAtAsync<Track>(withRelease.Id)).Should().BeNull();
        (await DeletedAtAsync<Track>(earlier.Id)).Should().NotBeNull();
    }

    [Fact]
    public async Task ATrackWhoseReleaseIsDeleted_CannotBeRestoredOnItsOwn()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (Release release, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        (IHost host, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, $"/api/v1/creator/releases/{release.Id}", ApiTestHost.Token(userId, "creator")))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/platform/catalog/tracks/{track.Id}/restore", Admin);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(RestoreDeletedTrackCommand.ReleaseDeletedMessage);
    }

    [Fact]
    public async Task AfterThePurge_ARestoreIsRefusedWith409()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (Release release, _) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        Track purged = new(release.Id, artist.Id, "Purged", CatalogSeed.Unique("track"), null);
        purged.AttachOriginal($"audio/original/{purged.Id:N}/{Guid.NewGuid():N}.wav", "audio/wav", 10, false, DateTime.UtcNow);
        purged.Delete(DateTime.UtcNow.AddDays(-1));
        purged.PurgeStorage(DateTime.UtcNow);
        await MutateAsync(db => { db.Tracks.Add(purged); return Task.CompletedTask; });
        (IHost host, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/platform/catalog/tracks/{purged.Id}/restore", Admin);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(CatalogDeleteMessages.AudioPurged);
        (await DeletedAtAsync<Track>(purged.Id)).Should().NotBeNull();
    }

    [Fact]
    public async Task ATrackThatIsNotDeleted_Is404()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (Release release, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        (IHost host, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/platform/catalog/tracks/{track.Id}/restore", Admin))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/platform/catalog/releases/{release.Id}/restore", Admin))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("creator")]
    [InlineData("listener")]
    public async Task NonAdmins_Get403_OnTheListAndBothRestores(string role)
    {
        (IHost host, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(Guid.NewGuid(), role);

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/platform/catalog/deleted", token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/platform/catalog/tracks/{Guid.NewGuid()}/restore", token))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/platform/catalog/releases/{Guid.NewGuid()}/restore", token))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
