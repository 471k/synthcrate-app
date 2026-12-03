using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D16 P1. CP6: a creator profile with its private fields (email) is read by its owner or an admin only; anyone else
/// gets 404, since creator ids are public. CP7: a suspended creator can't edit their profile (403 naming the
/// suspension, nothing changes); an admin acting on it can.
/// </summary>
[Collection("Database")]
public class ArtistProfileAuthorizationTests(DatabaseFixture fixture)
{
    private Task<IHost> StartAsync() => ApiTestHost.StartAsync(fixture, e => e.MapArtistEndpoints());

    // SF3 (D29): GET /artists/me tells the owner whether they are suspended; no other read carries it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetMyArtist_TellsTheOwnerWhetherTheyAreSuspended(bool suspended)
    {
        Guid userId = Guid.NewGuid();
        await CatalogSeed.ArtistAsync(fixture, userId, suspended);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/artists/me", ApiTestHost.Token(userId, "creator"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<ArtistResponse>())!.IsSuspended.Should().Be(suspended);
    }

    [Fact]
    public async Task GetArtistById_NeverCarriesTheSuspension_AndAListenerStillGets404()
    {
        Guid userId = Guid.NewGuid();
        Artist suspended = await CatalogSeed.ArtistAsync(fixture, userId, suspended: true);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string url = $"/api/v1/artists/{suspended.Id}";

        HttpResponseMessage listener = await ApiTestHost.SendAsync(client, HttpMethod.Get, url, ApiTestHost.Token(Guid.NewGuid(), "listener"));
        listener.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await listener.Content.ReadAsStringAsync()).Should().NotContainEquivalentOf("isSuspended");

        foreach (string token in new[] { ApiTestHost.Token(Guid.NewGuid(), "admin"), ApiTestHost.Token(userId, "creator") })
        {
            HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, url, token);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            (await response.Content.ReadFromJsonAsync<ArtistResponse>())!.IsSuspended.Should().BeNull();
        }
    }

    [Fact]
    public async Task GetArtist_AnotherCreator_Gets404()
    {
        Artist victim = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/artists/{victim.Id}",
            ApiTestHost.Token(Guid.NewGuid(), "creator"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().NotContain(victim.Email);
    }

    [Fact]
    public async Task GetArtist_Listener_Gets404()
    {
        Artist victim = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/artists/{victim.Id}",
            ApiTestHost.Token(Guid.NewGuid(), "listener"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().NotContain(victim.Email);
    }

    [Fact]
    public async Task GetArtist_Owner_GetsTheirProfile()
    {
        Guid userId = Guid.NewGuid();
        Artist own = await CatalogSeed.ArtistAsync(fixture, userId);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/artists/{own.Id}",
            ApiTestHost.Token(userId, "creator"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        ArtistResponse? body = await response.Content.ReadFromJsonAsync<ArtistResponse>();
        body!.Id.Should().Be(own.Id);
        body.Email.Should().Be(own.Email);
    }

    [Fact]
    public async Task GetArtist_Admin_GetsAnyProfile()
    {
        Artist someone = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/artists/{someone.Id}",
            ApiTestHost.Token(Guid.NewGuid(), "admin"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<ArtistResponse>())!.Id.Should().Be(someone.Id);
    }

    [Fact]
    public async Task UpdateArtist_SuspendedOwner_Gets403_AndNothingChanges()
    {
        Guid userId = Guid.NewGuid();
        Artist own = await CatalogSeed.ArtistAsync(fixture, userId, suspended: true);
        string slugBefore = own.Slug!;
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Put, $"/api/v1/artists/{own.Id}",
            ApiTestHost.Token(userId, "creator"),
            new UpdateArtistRequest("Renamed", "Creator", own.Email, CatalogSeed.Unique("newslug")));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(CatalogOwnershipGuard.SuspendedMessage);
        await using AppDbContext db = fixture.CreateDbContext();
        Artist row = await db.Artists.SingleAsync(a => a.Id == own.Id);
        row.FirstName.Should().Be("Seed");
        row.Slug.Should().Be(slugBefore);
    }

    [Fact]
    public async Task UpdateArtist_AdminOnSuspendedCreator_Succeeds()
    {
        Artist suspended = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid(), suspended: true);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Put, $"/api/v1/artists/{suspended.Id}",
            ApiTestHost.Token(Guid.NewGuid(), "admin"),
            new UpdateArtistRequest("Fixed", "ByAdmin", suspended.Email));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.Artists.SingleAsync(a => a.Id == suspended.Id)).FirstName.Should().Be("Fixed");
    }
}
