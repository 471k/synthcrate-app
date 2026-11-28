using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.Domain.Interfaces;
using SynthCrate.IntegrationTests.Infrastructure;
using StackExchange.Redis;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// UX5 (2026-11-28): the template portfolio, its reviews and saved images are gone end to end. With the groups they
/// lived in still mapped (public, artists), every removed route answers 404 while a neighbouring route still answers.
/// </summary>
[Collection("Database")]
public class RemovedTemplateRoutesTests(DatabaseFixture fixture)
{
    private async Task<IHost> StartAsync() =>
        await ApiTestHost.StartAsync(fixture, e =>
        {
            e.MapPublicEndpoints();
            e.MapArtistEndpoints();
        }, services =>
        {
            // RecordTrafficBeacon's services, so the public group can be mapped at all.
            services.AddSingleton(Substitute.For<IConnectionMultiplexer>());
            services.AddSingleton(Substitute.For<IGeoIpService>());
            services.AddSingleton(Substitute.For<IUserAgentParser>());
        });

    [Fact]
    public async Task EveryRemovedRoute_Answers404_WhileItsGroupIsStillMapped()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string creator = ApiTestHost.Token(Guid.NewGuid(), "creator");
        string listener = ApiTestHost.Token(Guid.NewGuid(), "listener");
        Guid id = Guid.NewGuid();

        (HttpMethod Method, string Url, string? Token)[] removed =
        [
            (HttpMethod.Get, "/api/v1/public/artists/some-creator", null),
            (HttpMethod.Get, "/api/v1/public/artists/some-creator/reviews", null),
            (HttpMethod.Post, "/api/v1/public/artists/some-creator/view", null),
            (HttpMethod.Get, "/api/v1/public/portfolio/feed", null),
            (HttpMethod.Get, $"/api/v1/public/portfolio/{id}/reviews", null),
            (HttpMethod.Post, $"/api/v1/public/portfolio/{id}/reviews", listener),
            (HttpMethod.Put, $"/api/v1/artists/{id}/portfolio-images", creator),
            (HttpMethod.Get, "/api/v1/saved-images", listener),
            (HttpMethod.Get, "/api/v1/saved-images/ids", listener),
            (HttpMethod.Post, $"/api/v1/saved-images/{id}", listener),
            (HttpMethod.Delete, $"/api/v1/saved-images/{id}", listener),
            (HttpMethod.Post, $"/api/v1/reviews/{id}/respond", creator),
        ];
        foreach ((HttpMethod method, string url, string? token) in removed)
            (await ApiTestHost.SendAsync(client, method, url, token, method == HttpMethod.Get || method == HttpMethod.Delete ? null : new { }))
                .StatusCode.Should().Be(HttpStatusCode.NotFound, $"{method} {url}");

        // The groups are still there: a neighbouring public route answers.
        (await client.GetAsync("/api/v1/public/plans")).StatusCode.Should().NotBe(HttpStatusCode.NotFound);
    }
}
