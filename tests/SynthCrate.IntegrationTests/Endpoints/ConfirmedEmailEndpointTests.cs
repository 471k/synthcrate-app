using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SynthCrate.API.Endpoints;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Persistence.Configurations;
using SynthCrate.IntegrationTests.Infrastructure;
using static SynthCrate.IntegrationTests.Infrastructure.SessionHttp;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D68 phase E (PD191, SE11) over HTTP, with real accounts on a real database: uploading and publishing need a confirmed
/// email. One token is used throughout, issued before the email was confirmed, so what decides is the database.
/// </summary>
[Collection("Database")]
public class ConfirmedEmailEndpointTests(DatabaseFixture fixture)
{
    private static readonly byte[] Flac = Encoding.ASCII.GetBytes("fLaC\0\0\0\"" + new string('a', 64));

    private readonly InMemoryAudioStorage _audio = new();

    private Task<IHost> StartAsync() => AccountApiHost.StartAsync(
        fixture,
        e =>
        {
            e.MapAuthEndpoints();
            e.MapAccountEndpoints();
            e.MapCreatorCatalogEndpoints();
        },
        new FakeOAuthTokenValidator(),
        services => services.AddSingleton<IAudioStorage>(_audio));

    private sealed record Account(Guid UserId, string Email, string Token);

    private static async Task<Account> AccountAsync(IHost host, HttpClient client, string role)
    {
        string email = AccountApiHost.NewEmail();
        Guid userId = await AccountApiHost.CreatePasswordAccountAsync(host, email, role);
        return new Account(userId, email, (await SignInAsync(client, email)).AccessToken);
    }

    /// <summary>A track with no audio yet, and one that only has to be published.</summary>
    private async Task<(Guid New, Guid Ready)> TracksAsync(Guid ownerId)
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, ownerId);
        (_, Track ready) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishRelease: false, publishTrack: false);
        await CatalogSeed.SetGenreAsync(fixture, ready.Id, GenreSeed.Electronica);
        await using AppDbContext db = fixture.CreateDbContext();
        Release release = new(artist.Id, "R", CatalogSeed.Unique("rel"));
        Track track = new(release.Id, artist.Id, "New", CatalogSeed.Unique("trk"), null);
        db.Releases.Add(release);
        db.Tracks.Add(track);
        await db.SaveChangesAsync();
        return (track.Id, ready.Id);
    }

    private static string StartUrl(Guid trackId) => $"/api/v1/creator/tracks/{trackId}/original-upload";
    private static string CompleteUrl(Guid trackId) => $"{StartUrl(trackId)}/complete";
    private static string PublishUrl(Guid trackId) => $"/api/v1/creator/tracks/{trackId}/publish";

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, string token) =>
        ApiTestHost.SendAsync(client, HttpMethod.Post, url, token);

    [Fact]
    public async Task UploadingAndPublishing_NeedAConfirmedEmail_AndTheSameTokenPassesOnceItIs()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account creator = await AccountAsync(host, client, "creator");
        (Guid track, Guid ready) = await TracksAsync(creator.UserId);

        foreach (string url in new[] { StartUrl(track), CompleteUrl(track), PublishUrl(ready) })
        {
            using HttpResponseMessage refused = await PostAsync(client, url, creator.Token);
            refused.StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            using JsonDocument body = JsonDocument.Parse(await refused.Content.ReadAsStringAsync());
            body.RootElement.GetProperty("code").GetString().Should().Be("EMAIL_NOT_CONFIRMED");
            body.RootElement.GetProperty("message").GetString().Should().Be("Confirm your email address first. We can send the link again.");
        }
        _audio.PresignedKeys.Should().BeEmpty();

        await AccountApiHost.ConfirmEmailAsync(host, creator.UserId);
        await UploadAndPublishAsync(client, creator.Token, track, ready);
    }

    [Fact]
    public async Task AnAdmin_WhoseEmailIsNotConfirmed_Passes()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account admin = await AccountAsync(host, client, "admin");
        (Guid track, Guid ready) = await TracksAsync(Guid.NewGuid());

        await UploadAndPublishAsync(client, admin.Token, track, ready);
    }

    private async Task UploadAndPublishAsync(HttpClient client, string token, Guid track, Guid ready)
    {
        (await PostAsync(client, StartUrl(track), token)).StatusCode.Should().Be(HttpStatusCode.OK);
        _audio.Put(_audio.PresignedKeys.Single(), Flac);
        (await PostAsync(client, CompleteUrl(track), token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PostAsync(client, PublishUrl(ready), token)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SomebodyElsesTrack_Is404_ForACreatorWithAConfirmedEmail()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account creator = await AccountAsync(host, client, "creator");
        await AccountApiHost.ConfirmEmailAsync(host, creator.UserId);
        (Guid track, Guid ready) = await TracksAsync(Guid.NewGuid());

        foreach (string url in new[] { StartUrl(track), CompleteUrl(track), PublishUrl(ready) })
            (await PostAsync(client, url, creator.Token)).StatusCode.Should().Be(HttpStatusCode.NotFound, url);
    }

    [Fact]
    public async Task TheAccount_SaysWhetherItsEmailIsConfirmed()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account listener = await AccountAsync(host, client, "listener");

        async Task<bool> ConfirmedAsync() => (await (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/account/me", listener.Token))
            .Content.ReadFromJsonAsync<MyAccountResponse>())!.EmailConfirmed;

        (await ConfirmedAsync()).Should().BeFalse();
        await AccountApiHost.ConfirmEmailAsync(host, listener.UserId);
        (await ConfirmedAsync()).Should().BeTrue();
    }

    [Fact]
    public async Task TheLinkSentAgain_ConfirmsTheEmail_AndNothingIsSentAfterThat()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        Account creator = await AccountAsync(host, client, "creator");
        const string resendUrl = "/api/v1/auth/resend-verification";
        CapturingNotificationService mail = host.Services.GetRequiredService<CapturingNotificationService>();

        (await PostAsync(client, resendUrl, creator.Token)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        string body = mail.Emails.Should().ContainSingle(m => m.To == creator.Email).Subject.Body;
        body.Should().Contain("1 hour");
        string query = System.Text.RegularExpressions.Regex.Match(body, "/verify-email\\?([^\"]+)").Groups[1].Value;
        (await client.GetAsync($"/api/v1/auth/verify-email?{WebUtility.HtmlDecode(query)}")).StatusCode.Should().Be(HttpStatusCode.Redirect);

        (await PostAsync(client, resendUrl, creator.Token)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        mail.Emails.Count(m => m.To == creator.Email).Should().Be(1);
    }
}
