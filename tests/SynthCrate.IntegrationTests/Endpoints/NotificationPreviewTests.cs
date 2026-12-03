using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Notifications;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D21 (PD48 (a)): GET /notifications/{id}/preview serves an email's stored HTML as its own document with a narrow
/// policy. The owner (and the admin, for platform notices) gets it; anyone else gets 404; nobody signed out gets in
/// without a preview link (D32's link tests are in <see cref="NotificationPreviewLinkTests"/>).
/// </summary>
[Collection("Database")]
public class NotificationPreviewTests(DatabaseFixture fixture)
{
    private const string Html = "<html><body><p style=\"color:#0a0\">Your track is live.</p></body></html>";

    private Task<IHost> StartAsync() => ApiTestHost.StartAsync(fixture, e => e.MapNotificationEndpoints(), services =>
    {
        services.AddSingleton(Options.Create(new NotificationPreviewOptions()));
        services.AddSingleton<INotificationPreviewReplayStore>(new InMemoryNotificationPreviewReplayStore());
    });

    private async Task<NotificationLog> SeedAsync(NotificationRecipientType type, Guid? recipientId,
        NotificationChannel channel = NotificationChannel.Email)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        NotificationLog log = new()
        {
            RecipientType = type,
            RecipientId = recipientId,
            Channel = channel,
            Subject = "Seed",
            Body = Html,
            SentAt = DateTime.UtcNow,
            IsSuccess = true,
        };
        db.NotificationLogs.Add(log);
        await db.SaveChangesAsync();
        return log;
    }

    private static string Url(Guid id) => $"/api/v1/notifications/{id}/preview";

    [Fact]
    public async Task Owner_Gets200_WithTheHtmlAndThePreviewPolicy()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        NotificationLog log = await SeedAsync(NotificationRecipientType.Artist, artist.Id);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, Url(log.Id), ApiTestHost.Token(userId, "creator"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/html");
        (await response.Content.ReadAsStringAsync()).Should().Be(Html);
        response.Headers.GetValues("Content-Security-Policy").Should().Equal(
            "default-src 'none'; style-src 'unsafe-inline'; img-src https: data:; base-uri 'none'; form-action 'none'; frame-ancestors 'self'");
        response.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        response.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
    }

    [Fact]
    public async Task ASignedInCallerWithNoListenerRole_Gets403_AsBeforeTheLinkExisted()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        NotificationLog log = await SeedAsync(NotificationRecipientType.Artist, artist.Id);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, Url(log.Id), ApiTestHost.Token(Guid.NewGuid(), "guest"));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("creator")]
    [InlineData("listener")]
    [InlineData("admin")] // the admin reads platform notices only, not a creator's mail (the list's rule)
    public async Task AnyoneButTheOwner_Gets404(string role)
    {
        Artist owner = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        NotificationLog log = await SeedAsync(NotificationRecipientType.Artist, owner.Id);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, Url(log.Id), ApiTestHost.Token(Guid.NewGuid(), role));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().NotContain("Your track is live");
    }

    [Fact]
    public async Task Admin_Gets200_ForAPlatformNotice()
    {
        NotificationLog log = await SeedAsync(NotificationRecipientType.Admin, null);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, Url(log.Id), ApiTestHost.Token(Guid.NewGuid(), "admin"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be(Html);
    }

    [Fact]
    public async Task NonEmailRowAndMissingRow_Get404()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        NotificationLog sms = await SeedAsync(NotificationRecipientType.Artist, artist.Id, NotificationChannel.Sms);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, Url(sms.Id), token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, Url(Guid.NewGuid()), token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task NoHeaderAndNoLink_Gets401()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        NotificationLog log = await SeedAsync(NotificationRecipientType.Artist, artist.Id);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, Url(log.Id), null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task EmptyId_IsRejectedByTheValidator()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, Url(Guid.Empty), ApiTestHost.Token(Guid.NewGuid(), "creator"));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }
}
