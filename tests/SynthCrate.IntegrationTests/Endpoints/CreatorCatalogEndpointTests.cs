using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Entities;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// Risk-areas P1.4: every owned catalog write answers 404 to another creator and leaves the row alone, succeeds for
/// the owner and for an admin. Decisions Log 2026-11-27: a suspended creator cannot create or edit tracks or releases
/// or upload (403 naming the suspension), and nothing changes.
/// </summary>
[Collection("Database")]
public class CreatorCatalogEndpointTests(DatabaseFixture fixture)
{
    private Task<IHost> StartAsync() => ApiTestHost.StartAsync(fixture, e =>
    {
        e.MapCreatorCatalogEndpoints();
        e.MapFileEndpoints();
    });

    [Fact]
    public async Task AnotherCreator_Gets404_OnEveryOwnedWrite_AndNothingChanges()
    {
        Artist owner = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (Release release, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, owner);
        Guid intruder = Guid.NewGuid();
        await CatalogSeed.ArtistAsync(fixture, intruder);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(intruder, "creator");

        (await ApiTestHost.SendAsync(client, HttpMethod.Put, $"/api/v1/creator/releases/{release.Id}", token,
            new UpdateReleaseRequest("Hijacked"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/creator/tracks", token,
            new CreateTrackRequest(release.Id, "Injected", null, null))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Put, $"/api/v1/creator/tracks/{track.Id}", token,
            new UpdateTrackRequest("Hijacked", null, null))).StatusCode.Should().Be(HttpStatusCode.NotFound);

        await using AppDbContext db = fixture.CreateDbContext();
        (await db.Releases.SingleAsync(r => r.Id == release.Id)).Title.Should().Be("Seed Release");
        (await db.Tracks.SingleAsync(t => t.Id == track.Id)).Title.Should().Be("Seed Track");
        (await db.Tracks.CountAsync(t => t.ReleaseId == release.Id)).Should().Be(1);
    }

    [Fact]
    public async Task Owner_CreatesAndEdits_AndAdminCanEdit()
    {
        Guid userId = Guid.NewGuid();
        await CatalogSeed.ArtistAsync(fixture, userId);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");

        HttpResponseMessage created = await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/creator/releases", token,
            new CreateReleaseRequest(CatalogSeed.Unique("My Release")));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        Guid releaseId = (await created.Content.ReadFromJsonAsync<IdOnly>())!.Id;

        HttpResponseMessage track = await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/creator/tracks", token,
            new CreateTrackRequest(releaseId, CatalogSeed.Unique("My Track"), null, null));
        track.StatusCode.Should().Be(HttpStatusCode.Created);
        Guid trackId = (await track.Content.ReadFromJsonAsync<IdOnly>())!.Id;

        (await ApiTestHost.SendAsync(client, HttpMethod.Put, $"/api/v1/creator/tracks/{trackId}", token,
            new UpdateTrackRequest("Renamed", null, null))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ApiTestHost.SendAsync(client, HttpMethod.Put, $"/api/v1/creator/releases/{releaseId}",
            ApiTestHost.Token(Guid.NewGuid(), "admin"), new UpdateReleaseRequest("By admin"))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SuspendedCreator_CannotCreateOrEditTracksOrReleasesOrUpload()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (Release release, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Artist row = await db.Artists.SingleAsync(a => a.Id == artist.Id);
            row.Suspend("test", DateTime.UtcNow);
            await db.SaveChangesAsync();
        }

        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");

        HttpResponseMessage[] responses =
        [
            await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/creator/releases", token, new CreateReleaseRequest("New")),
            await ApiTestHost.SendAsync(client, HttpMethod.Put, $"/api/v1/creator/releases/{release.Id}", token, new UpdateReleaseRequest("Edited")),
            await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/creator/tracks", token, new CreateTrackRequest(release.Id, "New", null, null)),
            await ApiTestHost.SendAsync(client, HttpMethod.Put, $"/api/v1/creator/tracks/{track.Id}", token, new UpdateTrackRequest("Edited", null, null)),
            await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/files/presign", token, new PresignUploadRequest("portfolio/cover.png", "image/png")),
        ];

        foreach (HttpResponseMessage response in responses)
        {
            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await ApiTestHost.ReadMessageAsync(response)).Should().Be(CatalogOwnershipGuard.SuspendedMessage);
        }

        await using AppDbContext check = fixture.CreateDbContext();
        (await check.Releases.CountAsync(r => r.ArtistId == artist.Id)).Should().Be(1);
        (await check.Releases.SingleAsync(r => r.Id == release.Id)).Title.Should().Be("Seed Release");
        (await check.Tracks.CountAsync(t => t.ArtistId == artist.Id)).Should().Be(1);
        (await check.Tracks.SingleAsync(t => t.Id == track.Id)).Title.Should().Be("Seed Track");
    }

    [Fact]
    public async Task Anonymous_Gets401_AndListener_Gets403()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/creator/releases", null,
            new CreateReleaseRequest("X"))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/creator/releases",
            ApiTestHost.Token(Guid.NewGuid(), "listener"), new CreateReleaseRequest("X"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private sealed record IdOnly(Guid Id);
}
