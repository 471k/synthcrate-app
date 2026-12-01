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
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Artists.Images;
using SynthCrate.Application.Common.Images;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Common.Behaviors;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Seo;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// D16 P3: the profile photo and header image uploads (start → PUT → complete, remove) on a real pipeline and database,
/// with the in-memory public bucket. Every owned write answers 404 to another creator, a listener is refused by the
/// policy, a suspended owner gets 403, an admin passes. A refused upload deletes its staging object and leaves the
/// column alone; a replaced image is deleted only when it is the creator's own (CP5). Set and remove are audited (CP8).
/// </summary>
[Collection("Database")]
public class ProfileImageEndpointTests(DatabaseFixture fixture)
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 1, 0, 0, 0, 1, 8, 2, 0, 0, 0, 0, 0, 0, 0];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0, 0xFF, 0xDA, 0x00, 0x02];
    private static readonly byte[] JpegWithExif = [0xFF, 0xD8, 0xFF, 0xE1, 0x00, 0x10, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0, (byte)'M', (byte)'M', 0, 0x2A, 0, 0, 0, 8, 0xFF, 0xDA, 0x00, 0x02];
    private static readonly byte[] Gif = "GIF89a\u0001\u0000\u0001\u0000"u8.ToArray();

    private async Task<(IHost Host, InMemoryR2Service R2)> StartAsync(long maxBytes = 5 * 1024 * 1024)
    {
        InMemoryR2Service r2 = new(rejectAudioKeys: true);
        IHost host = await ApiTestHost.StartAsync(fixture, e => e.MapArtistEndpoints(), services =>
        {
            services.AddSingleton<IR2Service>(r2);
            services.AddSingleton(Options.Create(new ProfileImageOptions { MaxBytes = maxBytes }));
            services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AuditLogBehavior<,>));
        });
        return (host, r2);
    }

    private static string Base(Guid artistId, string kind) => $"/api/v1/artists/{artistId}/images/{kind}";

    /// <summary>Start, "PUT" the bytes as the browser would, complete. Returns the completion response.</summary>
    private static async Task<HttpResponseMessage> UploadAsync(
        HttpClient client, InMemoryR2Service r2, Guid artistId, string kind, string token, byte[] bytes, string contentType = "image/png")
    {
        HttpResponseMessage start = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(artistId, kind)}/upload", token,
            new StartProfileImageUploadRequest(contentType));
        start.StatusCode.Should().Be(HttpStatusCode.OK);
        StartProfileImageUploadResponse started = (await start.Content.ReadFromJsonAsync<StartProfileImageUploadResponse>())!;
        r2.Put(ProfileImageKeys.Incoming(artistId, started.UploadId), bytes);
        return await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(artistId, kind)}/complete", token,
            new CompleteProfileImageUploadRequest(started.UploadId));
    }

    private async Task<Artist> ReloadAsync(Guid artistId)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.Artists.SingleAsync(a => a.Id == artistId);
    }

    [Theory]
    [InlineData("photo")]
    [InlineData("header")]
    public async Task Owner_UploadsAnImage_TheColumnIsSet_StagingIsGone_FinalExists_AndItIsAudited(string kind)
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (IHost host, InMemoryR2Service r2) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await UploadAsync(client, r2, artist.Id, kind, ApiTestHost.Token(userId, "creator"), Png);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        ArtistResponse body = (await response.Content.ReadFromJsonAsync<ArtistResponse>())!;
        Artist row = await ReloadAsync(artist.Id);
        string? url = kind == "photo" ? row.ProfileImageUrl : row.HeaderImageUrl;
        url.Should().StartWith($"https://cdn.test/images/creators/{artist.Id:N}/{kind}/").And.EndWith(".png");
        (kind == "photo" ? body.ProfileImageUrl : body.HeaderImageUrl).Should().Be(url);
        r2.Keys.Should().ContainSingle().Which.Should().Be(url!["https://cdn.test/".Length..]);
        r2.Keys.Should().NotContain(k => k.Contains("/incoming/"));

        await using AppDbContext db = fixture.CreateDbContext();
        AuditLogEntry audit = await db.AuditLogEntries.SingleAsync(a => a.TargetId == artist.Id);
        audit.Action.Should().Be(ProfileImageAudit.SetAction);
        audit.TargetType.Should().Be("CreatorProfile");
        // The kind only (CP8): no URL, key or upload id. MySQL's json column reformats the text, so compare parsed.
        Metadata(audit).Should().Equal(new Dictionary<string, string> { ["kind"] = kind == "photo" ? "Photo" : "Header" });
    }

    [Fact]
    public async Task Start_PresignsAnIdsOnlyStagingKey_ForTheDeclaredType()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (IHost host, InMemoryR2Service r2) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage start = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(artist.Id, "photo")}/upload",
            ApiTestHost.Token(userId, "creator"), new StartProfileImageUploadRequest("image/webp"));

        start.StatusCode.Should().Be(HttpStatusCode.OK);
        StartProfileImageUploadResponse body = (await start.Content.ReadFromJsonAsync<StartProfileImageUploadResponse>())!;
        body.UploadId.Should().MatchRegex(@"^[0-9a-f]{32}\.webp$");
        body.ContentType.Should().Be("image/webp");
        body.MaxBytes.Should().Be(5 * 1024 * 1024);
        r2.PresignedKeys.Should().ContainSingle().Which.Should().Be($"images/creators/{artist.Id:N}/incoming/{body.UploadId}");
    }

    [Theory]
    [InlineData("image/gif")]
    [InlineData("image/svg+xml")]
    [InlineData("")]
    public async Task Start_AnotherContentType_IsRefused(string contentType)
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (IHost host, InMemoryR2Service r2) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage start = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(artist.Id, "photo")}/upload",
            ApiTestHost.Token(userId, "creator"), new StartProfileImageUploadRequest(contentType));

        start.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        r2.PresignedKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task Complete_NothingWasUploaded_IsRefused_AndTheColumnIsUnchanged()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (IHost host, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(artist.Id, "photo")}/complete",
            ApiTestHost.Token(userId, "creator"), new CompleteProfileImageUploadRequest($"{Guid.NewGuid():N}.png"));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(ImageUploadMessages.NotReceived);
        (await ReloadAsync(artist.Id)).ProfileImageUrl.Should().BeNull();
    }

    public static TheoryData<string, byte[], string, string> Refusals => new()
    {
        // kind, bytes, declared type, expected message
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
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (IHost host, InMemoryR2Service r2) = await StartAsync(maxBytes: why == "too big" ? 32 : 5 * 1024 * 1024);
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await UploadAsync(client, r2, artist.Id, "photo", ApiTestHost.Token(userId, "creator"), bytes, contentType);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, why);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(message, why);
        r2.Keys.Should().BeEmpty(why);
        (await ReloadAsync(artist.Id)).ProfileImageUrl.Should().BeNull(why);
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.AuditLogEntries.AnyAsync(a => a.TargetId == artist.Id)).Should().BeFalse(why);
    }

    [Fact]
    public async Task Complete_AnUploadIdThatIsNotAnId_FailsValidation()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (IHost host, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(artist.Id, "photo")}/complete",
            ApiTestHost.Token(userId, "creator"), new CompleteProfileImageUploadRequest("../../other/photo.png"));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Replace_DeletesTheOldOwnedObject()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (IHost host, InMemoryR2Service r2) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");

        (await UploadAsync(client, r2, artist.Id, "photo", token, Png)).StatusCode.Should().Be(HttpStatusCode.OK);
        string firstKey = (await ReloadAsync(artist.Id)).ProfileImageUrl!["https://cdn.test/".Length..];
        (await UploadAsync(client, r2, artist.Id, "photo", token, Jpeg, "image/jpeg")).StatusCode.Should().Be(HttpStatusCode.OK);

        string secondKey = (await ReloadAsync(artist.Id)).ProfileImageUrl!["https://cdn.test/".Length..];
        secondKey.Should().NotBe(firstKey).And.EndWith(".jpg");
        r2.Keys.Should().Equal(secondKey);
    }

    [Fact]
    public async Task Replace_LeavesAnImageThatIsNotTheCreatorsOwn()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        string foreignKey = $"images/creators/{Guid.NewGuid():N}/photo/{Guid.NewGuid():N}.png";
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            (await db.Artists.SingleAsync(a => a.Id == artist.Id)).ProfileImageUrl = $"https://cdn.test/{foreignKey}";
            await db.SaveChangesAsync();
        }
        (IHost host, InMemoryR2Service r2) = await StartAsync();
        using IHost hostScope = host;
        r2.Put(foreignKey, Png);
        using HttpClient client = host.GetTestServer().CreateClient();

        (await UploadAsync(client, r2, artist.Id, "photo", ApiTestHost.Token(userId, "creator"), Png)).StatusCode.Should().Be(HttpStatusCode.OK);

        r2.Exists(foreignKey).Should().BeTrue();
    }

    [Fact]
    public async Task Remove_ClearsTheColumn_DeletesTheObject_AndIsAudited_AndRemovingNothingIsANoOp()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (IHost host, InMemoryR2Service r2) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");
        (await UploadAsync(client, r2, artist.Id, "header", token, Png)).StatusCode.Should().Be(HttpStatusCode.OK);

        HttpResponseMessage removed = await ApiTestHost.SendAsync(client, HttpMethod.Delete, Base(artist.Id, "header"), token);

        removed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReloadAsync(artist.Id)).HeaderImageUrl.Should().BeNull();
        r2.Keys.Should().BeEmpty();

        HttpResponseMessage again = await ApiTestHost.SendAsync(client, HttpMethod.Delete, Base(artist.Id, "header"), token);
        again.StatusCode.Should().Be(HttpStatusCode.OK);

        await using AppDbContext db = fixture.CreateDbContext();
        List<AuditLogEntry> removals = await db.AuditLogEntries
            .Where(a => a.TargetId == artist.Id && a.Action == ProfileImageAudit.RemovedAction).OrderBy(a => a.CreatedAt).ToListAsync();
        removals.Select(Metadata).Should().BeEquivalentTo(new[]
        {
            new Dictionary<string, string> { ["kind"] = "Header", ["hadImage"] = "True" },
            new Dictionary<string, string> { ["kind"] = "Header", ["hadImage"] = "False" },
        });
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
    public async Task AnotherCreator_Gets404_OnStartCompleteAndRemove_AndNothingChanges()
    {
        Artist victim = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            (await db.Artists.SingleAsync(a => a.Id == victim.Id)).ProfileImageUrl = "https://cdn.test/keep.png";
            await db.SaveChangesAsync();
        }
        Guid intruder = Guid.NewGuid();
        await CatalogSeed.ArtistAsync(fixture, intruder);
        (IHost host, InMemoryR2Service r2) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(intruder, "creator");
        string uploadId = $"{Guid.NewGuid():N}.png";
        r2.Put(ProfileImageKeys.Incoming(victim.Id, uploadId), Png);

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(victim.Id, "photo")}/upload", token,
            new StartProfileImageUploadRequest("image/png"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(victim.Id, "photo")}/complete", token,
            new CompleteProfileImageUploadRequest(uploadId))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, Base(victim.Id, "photo"), token))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await ReloadAsync(victim.Id)).ProfileImageUrl.Should().Be("https://cdn.test/keep.png");
        r2.PresignedKeys.Should().BeEmpty();
        r2.Exists(ProfileImageKeys.Incoming(victim.Id, uploadId)).Should().BeTrue();
    }

    [Fact]
    public async Task Listener_IsRefusedByThePolicy_AndAnonymous_Gets401()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (IHost host, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(artist.Id, "photo")}/upload",
            ApiTestHost.Token(Guid.NewGuid(), "listener"), new StartProfileImageUploadRequest("image/png")))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, Base(artist.Id, "photo"),
            ApiTestHost.Token(Guid.NewGuid(), "listener"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(artist.Id, "photo")}/upload", null,
            new StartProfileImageUploadRequest("image/png"))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AnUnknownKind_DoesNotMatchTheRoute()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (IHost host, _) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(artist.Id, "banner")}/upload",
            ApiTestHost.Token(userId, "creator"), new StartProfileImageUploadRequest("image/png")))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SuspendedOwner_Gets403_OnStartCompleteAndRemove()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId, suspended: true);
        (IHost host, InMemoryR2Service r2) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");
        string uploadId = $"{Guid.NewGuid():N}.png";
        r2.Put(ProfileImageKeys.Incoming(artist.Id, uploadId), Png);

        HttpResponseMessage[] responses =
        [
            await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(artist.Id, "photo")}/upload", token, new StartProfileImageUploadRequest("image/png")),
            await ApiTestHost.SendAsync(client, HttpMethod.Post, $"{Base(artist.Id, "photo")}/complete", token, new CompleteProfileImageUploadRequest(uploadId)),
            await ApiTestHost.SendAsync(client, HttpMethod.Delete, Base(artist.Id, "photo"), token),
        ];

        foreach (HttpResponseMessage response in responses)
        {
            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await ApiTestHost.ReadMessageAsync(response)).Should().Be(CatalogOwnershipGuard.SuspendedMessage);
        }
        (await ReloadAsync(artist.Id)).ProfileImageUrl.Should().BeNull();
    }

    [Fact]
    public async Task Admin_CanUploadAndRemove_OnAnyProfile_IncludingASuspendedOne()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid(), suspended: true);
        (IHost host, InMemoryR2Service r2) = await StartAsync();
        using IHost hostScope = host;
        using HttpClient client = host.GetTestServer().CreateClient();
        string admin = ApiTestHost.Token(Guid.NewGuid(), "admin");

        (await UploadAsync(client, r2, artist.Id, "photo", admin, Png)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReloadAsync(artist.Id)).ProfileImageUrl.Should().NotBeNull();
        (await ApiTestHost.SendAsync(client, HttpMethod.Delete, Base(artist.Id, "photo"), admin)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReloadAsync(artist.Id)).ProfileImageUrl.Should().BeNull();
    }

    [Fact]
    public async Task ThePublicCreatorPayload_AndTheSeoPayload_CarryThePhotoHeaderAndTheBioTheOwnerSaved()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        await CatalogSeed.PublishedTrackAsync(fixture, artist);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Artist row = await db.Artists.SingleAsync(a => a.Id == artist.Id);
            row.ProfileImageUrl = "https://cdn.test/images/creators/x/photo/p.jpg";
            row.HeaderImageUrl = "https://cdn.test/images/creators/x/header/h.jpg";
            await db.SaveChangesAsync();
        }
        using IHost host = await ApiTestHost.StartAsync(fixture, e =>
        {
            e.MapSeoEndpoints();
            e.MapArtistEndpoints();
        }, services =>
        {
            IAppSettings settings = Substitute.For<IAppSettings>();
            settings.BaseUrl.Returns("https://synthcrate.test");
            services.AddSingleton(settings);
            services.AddSingleton<ICatalogCache>(new RecordingCatalogCache());
            services.AddSingleton<IR2Service>(new InMemoryR2Service());
            services.AddOptions<SeoOptions>();
            services.AddScoped<SeoPayloadBuilder>();
        });
        using HttpClient client = host.GetTestServer().CreateClient();

        // D16 P2: the owner writes the bio through the profile edit, with Windows line endings and outer spaces.
        (await ApiTestHost.SendAsync(client, HttpMethod.Put, $"/api/v1/artists/{artist.Id}", ApiTestHost.Token(userId, "creator"),
            new UpdateArtistRequest("Seed", "Creator", artist.Email, null, "  Ambient textures\r\nfrom a modular rig.  ")))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        PublicCreatorResponse creator = (await client.GetFromJsonAsync<PublicCreatorResponse>($"/api/v1/creators/{artist.Slug}"))!;
        creator.ProfileImageUrl.Should().Be("https://cdn.test/images/creators/x/photo/p.jpg");
        creator.HeaderImageUrl.Should().Be("https://cdn.test/images/creators/x/header/h.jpg");
        creator.Bio.Should().Be("Ambient textures\nfrom a modular rig.");

        SeoPayloadResponse seo = (await client.GetFromJsonAsync<SeoPayloadResponse>($"/api/v1/public/seo/creator/{artist.Slug}"))!;
        seo.Og.Image.Should().Be("https://cdn.test/images/creators/x/photo/p.jpg");
        seo.JsonLd.Should().Contain("\"image\":\"https://cdn.test/images/creators/x/photo/p.jpg\"");
        seo.Description.Should().Be("Ambient textures from a modular rig."); // Clip folds the line break into a space
    }

    [Fact]
    public async Task ImageRoutes_UseTheImageRateLimits_NotTheAudioOnes()
    {
        (IHost host, _) = await StartAsync();
        using IHost hostScope = host;
        EndpointDataSource source = host.Services.GetRequiredService<EndpointDataSource>();

        string? PolicyOf(string suffix, string method) => source.Endpoints.OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText!.StartsWith("/api/v1/artists/{id:guid}/images/", StringComparison.Ordinal)
                && e.RoutePattern.RawText.EndsWith(suffix, StringComparison.Ordinal)
                && e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(method))
            .Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;

        PolicyOf("/upload", "POST").Should().Be("image-presign");
        PolicyOf("/complete", "POST").Should().Be("image-complete");
        PolicyOf("}", "DELETE").Should().Be("image-complete");
    }
}
