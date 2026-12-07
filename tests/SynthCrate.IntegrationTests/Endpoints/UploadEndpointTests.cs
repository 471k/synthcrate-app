using System.Net;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.AiDetection;
using SynthCrate.Application.Uploads;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Domain.Moderation;
using SynthCrate.Infrastructure.Jobs;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// Risk-areas P3 against a real database and a storage fake: ownership on the upload routes, server-built keys
/// (a hostile title never reaches one), the completion checks (over-cap and unknown type are deleted), identical-file
/// rules through HashOriginalJob, quotas with the right status codes, and the rate-limit policies on each route.
/// </summary>
[Collection("Database")]
public class UploadEndpointTests(DatabaseFixture fixture)
{
    private static readonly byte[] Flac = Encoding.ASCII.GetBytes("fLaC\0\0\0\"" + new string('a', 64));

    private async Task<(IHost Host, InMemoryAudioStorage R2)> StartAsync(UploadOptions? options = null)
    {
        InMemoryAudioStorage r2 = new();
        UploadOptions opts = options ?? new UploadOptions { MaxBytes = 1024 };
        IHost host = await ApiTestHost.StartAsync(fixture, e => e.MapCreatorCatalogEndpoints(), services =>
        {
            services.AddSingleton<IAudioStorage>(r2);
            // The public bucket is strict: any audio key there throws, so every route below proves audio stays private (PD4).
            services.AddSingleton<IR2Service>(new InMemoryR2Service(rejectAudioKeys: true));
            services.AddSingleton(Options.Create(opts));
        });
        return (host, r2);
    }

    private async Task<Track> SeedTrackAsync(Guid userId, string title = "Seed")
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        await using AppDbContext db = fixture.CreateDbContext();
        Release release = new(artist.Id, "R", CatalogSeed.Unique("rel"));
        Track track = new(release.Id, artist.Id, title, CatalogSeed.Unique("trk"), null);
        db.Releases.Add(release);
        db.Tracks.Add(track);
        await db.SaveChangesAsync();
        return track;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, string token) =>
        ApiTestHost.SendAsync(client, HttpMethod.Post, url, token);

    [Fact]
    public async Task AnotherCreatorsTrack_Gets404_OnStartAndComplete_AndNoKeyIsMinted()
    {
        Track track = await SeedTrackAsync(Guid.NewGuid());
        Guid intruder = Guid.NewGuid();
        await CatalogSeed.ArtistAsync(fixture, intruder);
        (IHost host, InMemoryAudioStorage r2) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(intruder, "creator");

        (await PostAsync(client, $"/api/v1/creator/tracks/{track.Id}/original-upload", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await PostAsync(client, $"/api/v1/creator/tracks/{track.Id}/original-upload/complete", token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        r2.PresignedKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task HostileTitle_NeverReachesAKey_AndAValidFileIsAccepted()
    {
        Guid userId = Guid.NewGuid();
        Track track = await SeedTrackAsync(userId, "../../etc/passwd <script>alert(1)</script> Ünïcødé.mp3");
        (IHost host, InMemoryAudioStorage r2) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");

        HttpResponseMessage started = await PostAsync(client, $"/api/v1/creator/tracks/{track.Id}/original-upload", token);
        started.StatusCode.Should().Be(HttpStatusCode.OK);
        string incoming = r2.PresignedKeys.Single();
        incoming.Should().MatchRegex($"^audio/incoming/{track.Id:N}/[0-9a-f]{{32}}$");

        r2.Put(incoming, Flac);
        HttpResponseMessage completed = await PostAsync(client, $"/api/v1/creator/tracks/{track.Id}/original-upload/complete", token);
        completed.StatusCode.Should().Be(HttpStatusCode.OK);

        await using AppDbContext db = fixture.CreateDbContext();
        Track saved = await db.Tracks.SingleAsync(t => t.Id == track.Id);
        saved.OriginalObjectKey.Should().MatchRegex($"^audio/original/{track.Id:N}/[0-9a-f]{{32}}\\.flac$");
        saved.OriginalBytes.Should().Be(Flac.Length);
        saved.InspectionPending.Should().BeTrue();
        r2.Exists(incoming).Should().BeFalse("the incoming object is deleted after the copy");
        r2.Exists(saved.OriginalObjectKey!).Should().BeTrue();
        r2.Keys.Should().OnlyContain(k => !k.Contains("passwd") && !k.Contains("script") && !k.Contains(' '));
    }

    [Fact]
    public async Task TheUploadRoutes_UseOnlyThePrivateAudioStorage_AndNeverThePublicBucket()
    {
        // Private audio bucket P2 (PD4): start and complete with a strict public bucket that throws on any audio key.
        Guid userId = Guid.NewGuid();
        Track track = await SeedTrackAsync(userId);
        InMemoryAudioStorage audio = new();
        InMemoryR2Service publicBucket = new(rejectAudioKeys: true);
        using IHost host = await ApiTestHost.StartAsync(fixture, e => e.MapCreatorCatalogEndpoints(), services =>
        {
            services.AddSingleton<IAudioStorage>(audio);
            services.AddSingleton<IR2Service>(publicBucket);
            services.AddSingleton(Options.Create(new UploadOptions { MaxBytes = 1024 }));
        });
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");

        (await PostAsync(client, $"/api/v1/creator/tracks/{track.Id}/original-upload", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        audio.Put(audio.PresignedKeys.Single(), Flac);
        (await PostAsync(client, $"/api/v1/creator/tracks/{track.Id}/original-upload/complete", token)).StatusCode.Should().Be(HttpStatusCode.OK);

        audio.Keys.Should().ContainSingle().Which.Should().StartWith("audio/original/");
        publicBucket.Keys.Should().BeEmpty();
        publicBucket.PresignedKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task OverCapFile_IsRefused_AndItsObjectDeleted()
    {
        Guid userId = Guid.NewGuid();
        Track track = await SeedTrackAsync(userId);
        (IHost host, InMemoryAudioStorage r2) = await StartAsync(new UploadOptions { MaxBytes = 32 });
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");

        await PostAsync(client, $"/api/v1/creator/tracks/{track.Id}/original-upload", token);
        string incoming = r2.PresignedKeys.Single();
        r2.Put(incoming, Flac); // 72 bytes > 32

        HttpResponseMessage response = await PostAsync(client, $"/api/v1/creator/tracks/{track.Id}/original-upload/complete", token);
        ((int)response.StatusCode).Should().Be(422);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Contain("most allowed");
        r2.Exists(incoming).Should().BeFalse();
    }

    [Fact]
    public async Task UnknownType_IsRefused_AndItsObjectDeleted()
    {
        Guid userId = Guid.NewGuid();
        Track track = await SeedTrackAsync(userId);
        (IHost host, InMemoryAudioStorage r2) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");

        await PostAsync(client, $"/api/v1/creator/tracks/{track.Id}/original-upload", token);
        string incoming = r2.PresignedKeys.Single();
        r2.Put(incoming, Encoding.ASCII.GetBytes("MZ\u0090\0 this is an executable, not audio"));

        HttpResponseMessage response = await PostAsync(client, $"/api/v1/creator/tracks/{track.Id}/original-upload/complete", token);
        ((int)response.StatusCode).Should().Be(422);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(CompleteOriginalUploadHandler.UnsupportedMessage);
        r2.Exists(incoming).Should().BeFalse();
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.Tracks.SingleAsync(t => t.Id == track.Id)).OriginalObjectKey.Should().BeNull();
    }

    [Fact]
    public async Task UploadsPerDay_Answers429_WithRetryAfter()
    {
        Guid userId = Guid.NewGuid();
        Track track = await SeedTrackAsync(userId);
        (IHost host, _) = await StartAsync(new UploadOptions { Limits = new FreePlanUploadLimits { UploadsPerDay = 2 } });
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");

        (await PostAsync(client, $"/api/v1/creator/tracks/{track.Id}/original-upload", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PostAsync(client, $"/api/v1/creator/tracks/{track.Id}/original-upload", token)).StatusCode.Should().Be(HttpStatusCode.OK);
        HttpResponseMessage third = await PostAsync(client, $"/api/v1/creator/tracks/{track.Id}/original-upload", token);

        third.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        third.Headers.RetryAfter.Should().NotBeNull();
        (await ApiTestHost.ReadMessageAsync(third)).Should().Contain("2 of your 2 uploads");
    }

    [Fact]
    public async Task TracksTotal_Answers403_WithAPlainMessage()
    {
        Guid userId = Guid.NewGuid();
        Track track = await SeedTrackAsync(userId);
        (IHost host, _) = await StartAsync(new UploadOptions { Limits = new FreePlanUploadLimits { TracksTotal = 1 } });
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/creator/tracks",
            ApiTestHost.Token(userId, "creator"), new CreateTrackRequest(track.ReleaseId, "Second", null, null));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Contain("1 of your 1 tracks");
    }

    [Fact]
    public async Task MyUploadQuota_ShowsUsage()
    {
        Guid userId = Guid.NewGuid();
        Track track = await SeedTrackAsync(userId);
        (IHost host, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");
        await PostAsync(client, $"/api/v1/creator/tracks/{track.Id}/original-upload", token);

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/creator/upload-quota", token);
        CreatorQuotaResponse quota = (await response.Content.ReadFromJsonAsync<CreatorQuotaResponse>())!;
        quota.Tier.Should().Be("New");
        quota.Items.Single(i => i.Key == "uploads_per_day").Should().Match<CreatorQuotaItemResponse>(i => i.Used == 1 && i.Limit == 5);
    }

    [Fact]
    public async Task IdenticalReupload_BySameCreator_IsRejected_AndCrossCreatorDuplicate_IsFlagged()
    {
        byte[] bytes = Encoding.ASCII.GetBytes("fLaC" + Guid.NewGuid().ToString("N"));
        InMemoryAudioStorage r2 = new();
        Track first = await SeedTrackAsync(Guid.NewGuid(), "First Light");
        Track copy = new(first.ReleaseId, first.ArtistId, "Copy", CatalogSeed.Unique("trk"), null); // same creator
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            db.Tracks.Add(copy);
            await db.SaveChangesAsync();
        }
        Track other = await SeedTrackAsync(Guid.NewGuid(), "Someone else's");

        foreach (Track t in new[] { first, copy, other })
        {
            await using AppDbContext db = fixture.CreateDbContext();
            Track row = await db.Tracks.SingleAsync(x => x.Id == t.Id);
            string key = $"audio/original/{t.Id:N}/x.flac";
            r2.Put(key, bytes);
            row.AttachOriginal(key, "audio/flac", bytes.Length, true, DateTime.UtcNow);
            await db.SaveChangesAsync();
        }

        async Task RunAsync(Guid trackId)
        {
            await using AppDbContext db = fixture.CreateDbContext();
            await new HashOriginalJob(db, r2, Substitute.For<IAudioProcessingGateway>(), Options.Create(new UploadOptions()),
                new AiScanRequester(db), Options.Create(new AiDetectionOptions()),
                TimeProvider.System, NullLogger<HashOriginalJob>.Instance).RunAsync(trackId);
        }

        await RunAsync(first.Id);
        await RunAsync(copy.Id);
        await RunAsync(other.Id);

        await using AppDbContext check = fixture.CreateDbContext();
        Track rejected = await check.Tracks.SingleAsync(t => t.Id == copy.Id);
        rejected.Status.Should().Be(TrackStatus.Failed);
        rejected.FailureReason.Should().Contain("\"First Light\"");
        r2.Exists($"audio/original/{copy.Id:N}/x.flac").Should().BeFalse();
        (await check.ModerationFlags.CountAsync(f => f.TargetId == other.Id && f.Type == ModerationFlagType.DuplicateAudio)).Should().Be(1);
        (await check.ModerationFlags.CountAsync(f => f.TargetId == copy.Id)).Should().Be(0);
    }

    [Fact]
    public async Task UploadRoutes_CarryTheirRateLimitPolicies()
    {
        (IHost host, _) = await StartAsync();
        using IHost hostScope = host;
        EndpointDataSource source = host.Services.GetRequiredService<EndpointDataSource>();

        string? PolicyOf(string pattern, string method) => source.Endpoints.OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText == pattern && e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(method))
            .Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;

        PolicyOf("/api/v1/creator/tracks/{id:guid}/original-upload", "POST").Should().Be("upload-presign");
        PolicyOf("/api/v1/creator/tracks/{id:guid}/original-upload/complete", "POST").Should().Be("upload-complete");
        PolicyOf("/api/v1/creator/tracks", "POST").Should().Be("track-create");
    }
}
