using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Catalog.Covers;
using SynthCrate.Application.Common.Behaviors;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Common.Images;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D18 P2: release cover uploads (start → PUT → complete, remove) on a real pipeline and database, with the in-memory
/// public bucket. Every owned write answers 404 to another creator, a listener is refused by the policy, a suspended
/// owner gets 403, an admin passes. A refused upload deletes its staging object and leaves the column alone; a replaced
/// cover is deleted only when it sits under the release's own prefix (CV3). Set and remove are audited (CV8) and drop
/// the release's cached pages (CV7).
/// </summary>
[Collection("Database")]
public class ReleaseCoverEndpointTests(DatabaseFixture fixture)
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 1, 0, 0, 0, 1, 8, 2, 0, 0, 0, 0, 0, 0, 0];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0, 0xFF, 0xDA, 0x00, 0x02];
    private static readonly byte[] JpegWithExif = [0xFF, 0xD8, 0xFF, 0xE1, 0x00, 0x10, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0, (byte)'M', (byte)'M', 0, 0x2A, 0, 0, 0, 8, 0xFF, 0xDA, 0x00, 0x02];
    private static readonly byte[] Gif = "GIF89a\u0001\u0000\u0001\u0000"u8.ToArray();

    private async Task<(IHost Host, InMemoryR2Service R2, RecordingCatalogCache Cache)> StartAsync(long maxBytes = 10 * 1024 * 1024)
    {
        InMemoryR2Service r2 = new(rejectAudioKeys: true);
        RecordingCatalogCache cache = new();
        IHost host = await ApiTestHost.StartAsync(fixture, e => e.MapCreatorCatalogEndpoints(), services =>
        {
            services.AddSingleton<IR2Service>(r2);
            services.AddSingleton<ICatalogCache>(cache);
            services.AddScoped<CatalogChangeEffects>();
            services.AddSingleton(Options.Create(new ReleaseCoverOptions { MaxBytes = maxBytes }));
            services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AuditLogBehavior<,>));
        });
        return (host, r2, cache);
    }

    private static string Base(Guid releaseId) => $"/api/v1/creator/releases/{releaseId}/cover";

    private async Task<(Artist Artist, Release Release, Track Track)> SeedAsync(Guid? userId, bool suspended = false)
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId, suspended);
        (Release release, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        return (artist, release, track);
    }

    /// <summary>Start, "PUT" the bytes as the browser would, complete. Returns the completion response.</summary>
    private static async Task<HttpResponseMessage> UploadAsync(
        HttpClient client, InMemoryR2Service r2, Guid releaseId, string token, byte[] bytes, string contentType = "image/png")
    {
        HttpResponseMessage start = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(releaseId)}/upload", token,
            new StartReleaseCoverUploadRequest(contentType));
        start.StatusCode.Should().Be(HttpStatusCode.OK);
        StartReleaseCoverUploadResponse started = (await start.Content.ReadFromJsonAsync<StartReleaseCoverUploadResponse>())!;
        r2.Put(ReleaseCoverKeys.Incoming(releaseId, started.UploadId), bytes);
        return await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(releaseId)}/complete", token,
            new CompleteReleaseCoverUploadRequest(started.UploadId));
    }

    private async Task<Release> ReloadAsync(Guid releaseId)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.Releases.SingleAsync(r => r.Id == releaseId);
    }

    /// <summary>An audit row's metadata as name → value text (JSON booleans as True/False).</summary>
    private static Dictionary<string, string> Metadata(AuditLogEntry entry)
    {
        using JsonDocument doc = JsonDocument.Parse(entry.Metadata);
        return doc.RootElement.EnumerateObject().ToDictionary(
            p => p.Name,
            p => p.Value.ValueKind switch
            {
                JsonValueKind.True => "True",
                JsonValueKind.False => "False",
                _ => p.Value.ToString(),
            });
    }

    [Fact]
    public async Task Owner_UploadsACover_TheKeyIsStored_StagingIsGone_ItIsAudited_AndTheCachedPagesAreDropped()
    {
        Guid userId = Guid.NewGuid();
        (Artist artist, Release release, Track track) = await SeedAsync(userId);
        (IHost host, InMemoryR2Service r2, RecordingCatalogCache cache) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await UploadAsync(client, r2, release.Id, ApiTestHost.Token(userId, "creator"), Png);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        CreatorReleaseResponse body = (await response.Content.ReadFromJsonAsync<CreatorReleaseResponse>())!;
        string? key = (await ReloadAsync(release.Id)).CoverObjectKey;
        key.Should().StartWith($"images/releases/{release.Id:N}/cover/").And.EndWith(".png");
        body.CoverUrl.Should().Be($"https://cdn.test/{key}");
        r2.Keys.Should().Equal(key);

        await using AppDbContext db = fixture.CreateDbContext();
        AuditLogEntry audit = await db.AuditLogEntries.SingleAsync(a => a.TargetId == release.Id);
        audit.Action.Should().Be(ReleaseCoverAudit.SetAction);
        audit.TargetType.Should().Be("Release");
        Metadata(audit).Should().Equal(new Dictionary<string, string> { ["hadCover"] = "False" });

        cache.Removed.Should().Contain(CatalogCacheKeys.ForRelease(release.Slug))
            .And.Contain(CatalogCacheKeys.ForTrack(track.Slug))
            .And.Contain(CatalogCacheKeys.ForCreator(artist.Slug!))
            .And.Contain(CatalogCacheKeys.ForCharts());
    }

    [Fact]
    public async Task Start_PresignsAnIdsOnlyStagingKey_WithTheCoverCap()
    {
        Guid userId = Guid.NewGuid();
        (_, Release release, _) = await SeedAsync(userId);
        (IHost host, InMemoryR2Service r2, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage start = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(release.Id)}/upload",
            ApiTestHost.Token(userId, "creator"), new StartReleaseCoverUploadRequest("image/jpeg"));

        start.StatusCode.Should().Be(HttpStatusCode.OK);
        StartReleaseCoverUploadResponse body = (await start.Content.ReadFromJsonAsync<StartReleaseCoverUploadResponse>())!;
        body.UploadId.Should().MatchRegex(@"^[0-9a-f]{32}\.jpg$");
        body.MaxBytes.Should().Be(10 * 1024 * 1024);
        r2.PresignedKeys.Should().ContainSingle().Which.Should().Be($"images/releases/{release.Id:N}/incoming/{body.UploadId}");
    }

    [Theory]
    [InlineData("image/gif")]
    [InlineData("image/svg+xml")]
    [InlineData("")]
    public async Task Start_AnotherContentType_IsRefused(string contentType)
    {
        Guid userId = Guid.NewGuid();
        (_, Release release, _) = await SeedAsync(userId);
        (IHost host, InMemoryR2Service r2, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage start = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(release.Id)}/upload",
            ApiTestHost.Token(userId, "creator"), new StartReleaseCoverUploadRequest(contentType));

        start.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        r2.PresignedKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task Complete_NothingWasUploaded_IsRefused()
    {
        Guid userId = Guid.NewGuid();
        (_, Release release, _) = await SeedAsync(userId);
        (IHost host, _, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(release.Id)}/complete",
            ApiTestHost.Token(userId, "creator"), new CompleteReleaseCoverUploadRequest($"{Guid.NewGuid():N}.png"));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(ImageUploadMessages.NotReceived);
        (await ReloadAsync(release.Id)).CoverObjectKey.Should().BeNull();
    }

    public static TheoryData<string, byte[], string, string> Refusals => new()
    {
        { "too big", new byte[64], "image/png", "That image is 0 MB; the most allowed is 0 MB." },
        { "wrong type", Gif, "image/png", ImageUploadMessages.UnsupportedType },
        { "extension mismatch", Jpeg, "image/png", ImageUploadMessages.UnsupportedType },
        { "exif", JpegWithExif, "image/jpeg", ImageUploadMessages.HasMetadata },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task Complete_ARefusedFile_DeletesTheStagingObject_AndLeavesTheColumnAlone(
        string why, byte[] bytes, string contentType, string message)
    {
        Guid userId = Guid.NewGuid();
        (_, Release release, _) = await SeedAsync(userId);
        (IHost host, InMemoryR2Service r2, _) = await StartAsync(maxBytes: why == "too big" ? 32 : 10 * 1024 * 1024);
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await UploadAsync(client, r2, release.Id, ApiTestHost.Token(userId, "creator"), bytes, contentType);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, why);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(message, why);
        r2.Keys.Should().BeEmpty(why);
        (await ReloadAsync(release.Id)).CoverObjectKey.Should().BeNull(why);
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.AuditLogEntries.AnyAsync(a => a.TargetId == release.Id)).Should().BeFalse(why);
    }

    [Theory]
    [InlineData("../../other/cover.png")]
    [InlineData("ABCDEF0123456789ABCDEF0123456789.png")]
    [InlineData("0123456789abcdef0123456789abcdef.gif")]
    public async Task Complete_AnUploadIdThatIsNotAnId_FailsValidation(string uploadId)
    {
        Guid userId = Guid.NewGuid();
        (_, Release release, _) = await SeedAsync(userId);
        (IHost host, _, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(release.Id)}/complete",
            ApiTestHost.Token(userId, "creator"), new CompleteReleaseCoverUploadRequest(uploadId));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Replace_DeletesTheOldOwnedObject_AndIsAuditedAsHavingHadACover()
    {
        Guid userId = Guid.NewGuid();
        (_, Release release, _) = await SeedAsync(userId);
        (IHost host, InMemoryR2Service r2, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");

        (await UploadAsync(client, r2, release.Id, token, Png)).StatusCode.Should().Be(HttpStatusCode.OK);
        string firstKey = (await ReloadAsync(release.Id)).CoverObjectKey!;
        (await UploadAsync(client, r2, release.Id, token, Jpeg, "image/jpeg")).StatusCode.Should().Be(HttpStatusCode.OK);

        string secondKey = (await ReloadAsync(release.Id)).CoverObjectKey!;
        secondKey.Should().NotBe(firstKey).And.EndWith(".jpg");
        r2.Keys.Should().Equal(secondKey);
        await using AppDbContext db = fixture.CreateDbContext();
        List<AuditLogEntry> sets = await db.AuditLogEntries
            .Where(a => a.TargetId == release.Id && a.Action == ReleaseCoverAudit.SetAction).OrderBy(a => a.CreatedAt).ToListAsync();
        sets.Select(Metadata).Should().BeEquivalentTo(new[]
        {
            new Dictionary<string, string> { ["hadCover"] = "False" },
            new Dictionary<string, string> { ["hadCover"] = "True" },
        });
    }

    [Fact]
    public async Task Replace_LeavesACoverKeyThatIsNotUnderTheReleasesPrefix()
    {
        Guid userId = Guid.NewGuid();
        (_, Release release, _) = await SeedAsync(userId);
        string foreignKey = $"images/releases/{Guid.NewGuid():N}/cover/{Guid.NewGuid():N}.png";
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            (await db.Releases.SingleAsync(r => r.Id == release.Id)).SetCover(foreignKey, DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        (IHost host, InMemoryR2Service r2, _) = await StartAsync();
        using IHost hostScope = host;
        r2.Put(foreignKey, Png);
        using HttpClient client = host.GetTestServer().CreateClient();

        (await UploadAsync(client, r2, release.Id, ApiTestHost.Token(userId, "creator"), Png)).StatusCode.Should().Be(HttpStatusCode.OK);

        r2.Exists(foreignKey).Should().BeTrue();
    }

    [Fact]
    public async Task Remove_ClearsTheKey_DeletesTheObject_IsAudited_AndRemovingNothingIsANoOp()
    {
        Guid userId = Guid.NewGuid();
        (_, Release release, _) = await SeedAsync(userId);
        (IHost host, InMemoryR2Service r2, RecordingCatalogCache cache) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");
        (await UploadAsync(client, r2, release.Id, token, Png)).StatusCode.Should().Be(HttpStatusCode.OK);
        cache.Removed.Clear();

        HttpResponseMessage removed = await ApiTestHost.SendAsync(client, HttpMethod.Delete, Base(release.Id), token);

        removed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await removed.Content.ReadFromJsonAsync<CreatorReleaseResponse>())!.CoverUrl.Should().BeNull();
        (await ReloadAsync(release.Id)).CoverObjectKey.Should().BeNull();
        r2.Keys.Should().BeEmpty();
        cache.Removed.Should().Contain(CatalogCacheKeys.ForRelease(release.Slug));

        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, Base(release.Id), token)).StatusCode.Should().Be(HttpStatusCode.OK);

        await using AppDbContext db = fixture.CreateDbContext();
        List<AuditLogEntry> removals = await db.AuditLogEntries
            .Where(a => a.TargetId == release.Id && a.Action == ReleaseCoverAudit.RemovedAction).OrderBy(a => a.CreatedAt).ToListAsync();
        removals.Select(Metadata).Should().BeEquivalentTo(new[]
        {
            new Dictionary<string, string> { ["hadCover"] = "True" },
            new Dictionary<string, string> { ["hadCover"] = "False" },
        });
    }

    [Fact]
    public async Task AnotherCreator_Gets404_OnStartCompleteAndRemove_AndNothingChanges()
    {
        (_, Release release, _) = await SeedAsync(Guid.NewGuid());
        string keep = $"images/releases/{release.Id:N}/cover/{Guid.NewGuid():N}.png";
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            (await db.Releases.SingleAsync(r => r.Id == release.Id)).SetCover(keep, DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        Guid intruder = Guid.NewGuid();
        await CatalogSeed.ArtistAsync(fixture, intruder);
        (IHost host, InMemoryR2Service r2, _) = await StartAsync();
        using IHost hostScope = host;
        r2.Put(keep, Png);
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(intruder, "creator");
        string uploadId = $"{Guid.NewGuid():N}.png";
        r2.Put(ReleaseCoverKeys.Incoming(release.Id, uploadId), Png);

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(release.Id)}/upload", token,
            new StartReleaseCoverUploadRequest("image/png"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(release.Id)}/complete", token,
            new CompleteReleaseCoverUploadRequest(uploadId))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, Base(release.Id), token))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await ReloadAsync(release.Id)).CoverObjectKey.Should().Be(keep);
        r2.Exists(keep).Should().BeTrue();
        r2.PresignedKeys.Should().BeEmpty();
        r2.Exists(ReleaseCoverKeys.Incoming(release.Id, uploadId)).Should().BeTrue();
    }

    [Fact]
    public async Task Listener_IsRefusedByThePolicy_AndAnonymous_Gets401()
    {
        (_, Release release, _) = await SeedAsync(Guid.NewGuid());
        (IHost host, _, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(release.Id)}/upload",
            ApiTestHost.Token(Guid.NewGuid(), "listener"), new StartReleaseCoverUploadRequest("image/png")))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, Base(release.Id),
            ApiTestHost.Token(Guid.NewGuid(), "listener"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(release.Id)}/upload", null,
            new StartReleaseCoverUploadRequest("image/png"))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SuspendedOwner_Gets403_OnStartCompleteAndRemove()
    {
        Guid userId = Guid.NewGuid();
        (_, Release release, _) = await SeedAsync(userId, suspended: true);
        (IHost host, InMemoryR2Service r2, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");
        string uploadId = $"{Guid.NewGuid():N}.png";
        r2.Put(ReleaseCoverKeys.Incoming(release.Id, uploadId), Png);

        HttpResponseMessage[] responses =
        [
            await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(release.Id)}/upload", token, new StartReleaseCoverUploadRequest("image/png")),
            await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(release.Id)}/complete", token, new CompleteReleaseCoverUploadRequest(uploadId)),
            await ApiTestHost.SendAsync(client, HttpMethod.Delete, Base(release.Id), token),
        ];

        foreach (HttpResponseMessage response in responses)
        {
            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await ApiTestHost.ReadMessageAsync(response)).Should().Be(CatalogOwnershipGuard.SuspendedMessage);
        }
        (await ReloadAsync(release.Id)).CoverObjectKey.Should().BeNull();
    }

    [Fact]
    public async Task Admin_CanUploadAndRemove_OnAnyRelease_IncludingASuspendedCreators()
    {
        (_, Release release, _) = await SeedAsync(Guid.NewGuid(), suspended: true);
        (IHost host, InMemoryR2Service r2, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string admin = ApiTestHost.Token(Guid.NewGuid(), "admin");

        (await UploadAsync(client, r2, release.Id, admin, Png)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReloadAsync(release.Id)).CoverObjectKey.Should().NotBeNull();
        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, Base(release.Id), admin)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReloadAsync(release.Id)).CoverObjectKey.Should().BeNull();
    }

    [Fact]
    public async Task TheOwnersCatalog_CarriesTheCoverUrl()
    {
        Guid userId = Guid.NewGuid();
        (_, Release release, _) = await SeedAsync(userId);
        (IHost host, InMemoryR2Service r2, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");
        (await UploadAsync(client, r2, release.Id, token, Png)).StatusCode.Should().Be(HttpStatusCode.OK);

        HttpResponseMessage mine = await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/creator/releases", token);

        CreatorReleasePageResponse page = (await mine.Content.ReadFromJsonAsync<CreatorReleasePageResponse>())!;
        page.Items.Single().Release.CoverUrl.Should().Be($"https://cdn.test/{(await ReloadAsync(release.Id)).CoverObjectKey}");
    }

    [Fact]
    public async Task CoverRoutes_UseTheImageRateLimits()
    {
        (IHost host, _, _) = await StartAsync();
        using IHost hostScope = host;
        EndpointDataSource source = host.Services.GetRequiredService<EndpointDataSource>();

        string? PolicyOf(string pattern, string method) => source.Endpoints.OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText == pattern && e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(method))
            .Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;

        PolicyOf("/api/v1/creator/releases/{id:guid}/cover/upload", "POST").Should().Be("image-presign");
        PolicyOf("/api/v1/creator/releases/{id:guid}/cover/complete", "POST").Should().Be("image-complete");
        PolicyOf("/api/v1/creator/releases/{id:guid}/cover", "DELETE").Should().Be("image-complete");
    }
}
