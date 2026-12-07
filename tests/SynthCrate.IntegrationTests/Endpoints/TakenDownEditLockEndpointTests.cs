using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Catalog.Covers;
using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Moderation;
using SynthCrate.Application.Uploads;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// PD75 (a), Phi 2026-12-05: while a release is taken down, its owner can't change it or its tracks: every owner write
/// answers 409 with <see cref="CatalogModerationLock.TakenDownMessage"/> and changes nothing (no staged object, no
/// upload row). A track that is itself taken down is locked the same way, and its sibling tracks are not. Admins pass;
/// anyone else still gets 404; a release the creator hid is still editable; an upheld appeal lifts the lock.
/// </summary>
[Collection("Database")]
public class TakenDownEditLockEndpointTests(DatabaseFixture fixture)
{
    private static readonly DateTime Now = new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);
    private readonly InMemoryR2Service _publicBucket = new(rejectAudioKeys: true);
    private readonly InMemoryAudioStorage _audio = new();
    private readonly RecordingCatalogCache _cache = new();

    private Task<IHost> StartAsync() => ApiTestHost.StartAsync(fixture, e =>
    {
        e.MapCreatorCatalogEndpoints();
        e.MapModerationEndpoints();
    }, services =>
    {
        services.AddSingleton<IR2Service>(_publicBucket);
        services.AddSingleton<IAudioStorage>(_audio);
        services.AddSingleton<ICatalogCache>(_cache);
        services.AddScoped<CatalogChangeEffects>();
        services.AddSingleton(Options.Create(new ReleaseCoverOptions { MaxBytes = 1024 * 1024 }));
        services.AddSingleton(Options.Create(new UploadOptions { MaxBytes = 1024 }));
        services.AddSingleton(Substitute.For<INotificationService>());
        services.AddSingleton<ILoggerProvider>(new CapturingLoggerProvider());
        services.AddOptions<ModerationOptions>();
        services.AddScoped<ModerationPropagation>();
        services.AddScoped<ModerationNotifier>();
        services.AddScoped<ModerationSignals>();
    });

    private sealed record Seeded(Guid OwnerUserId, Release Release, Track Published, Track Uploaded, string CoverKey);

    /// <summary>A release with a cover, one published track and one track waiting for its audio.</summary>
    private async Task<Seeded> SeedAsync(bool takeDownRelease = false, bool hideRelease = false)
    {
        Guid ownerUserId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, ownerUserId);
        (Release release, Track published) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        string coverKey = ReleaseCoverKeys.Final(release.Id, "png");
        Track uploaded = new(release.Id, artist.Id, "Waiting For Audio", CatalogSeed.Unique("track"), null);
        await using AppDbContext db = fixture.CreateDbContext();
        Release r = await db.Releases.SingleAsync(x => x.Id == release.Id);
        r.SetCover(coverKey, Now);
        if (takeDownRelease) r.TakeDown(Guid.NewGuid(), Now);
        if (hideRelease) r.Hide("Hidden by the creator", Now);
        db.Tracks.Add(uploaded);
        await db.SaveChangesAsync();
        _publicBucket.Put(coverKey, [1, 2, 3]);
        return new Seeded(ownerUserId, r, published, uploaded, coverKey);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, string token, object? body = null) =>
        await ApiTestHost.SendAsync(client, method, path, token, body);

    /// <summary>Every owner write PD75 names, against the seeded release and its tracks.</summary>
    private static IEnumerable<(string Name, Func<HttpClient, string, Task<HttpResponseMessage>> Send)> OwnerWrites(Seeded s)
    {
        string release = $"/api/v1/creator/releases/{s.Release.Id}";
        string track = $"/api/v1/creator/tracks/{s.Published.Id}";
        string waiting = $"/api/v1/creator/tracks/{s.Uploaded.Id}";
        yield return ("rename", (c, t) => SendAsync(c, HttpMethod.Put, release, t, new UpdateReleaseRequest("Renamed")));
        yield return ("cover start", (c, t) => SendAsync(c, HttpMethod.Post, $"{release}/cover/upload", t, new StartReleaseCoverUploadRequest("image/png")));
        yield return ("cover complete", (c, t) => SendAsync(c, HttpMethod.Post, $"{release}/cover/complete", t,
            new CompleteReleaseCoverUploadRequest($"{new string('a', 32)}.png")));
        yield return ("cover remove", (c, t) => SendAsync(c, HttpMethod.Delete, $"{release}/cover", t));
        yield return ("add a track", (c, t) => SendAsync(c, HttpMethod.Post, "/api/v1/creator/tracks", t, new CreateTrackRequest(s.Release.Id, "Added", null, null)));
        yield return ("edit a track", (c, t) => SendAsync(c, HttpMethod.Put, track, t, new UpdateTrackRequest("Edited", null, null)));
        yield return ("save provenance", (c, t) => SendAsync(c, HttpMethod.Put, $"{track}/provenance", t, ProvenanceEndpointTests.Request()));
        yield return ("publish", (c, t) => SendAsync(c, HttpMethod.Post, $"{waiting}/publish", t));
        yield return ("audio upload start", (c, t) => SendAsync(c, HttpMethod.Post, $"{waiting}/original-upload", t));
        yield return ("audio upload complete", (c, t) => SendAsync(c, HttpMethod.Post, $"{waiting}/original-upload/complete", t));
    }

    [Fact]
    public async Task Owner_OfATakenDownRelease_Gets409_OnEveryWrite_AndNothingChanges()
    {
        Seeded s = await SeedAsync(takeDownRelease: true);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string owner = ApiTestHost.Token(s.OwnerUserId, "creator");

        foreach ((string name, Func<HttpClient, string, Task<HttpResponseMessage>> send) in OwnerWrites(s))
        {
            HttpResponseMessage response = await send(client, owner);
            response.StatusCode.Should().Be(HttpStatusCode.Conflict, name);
            (await ApiTestHost.ReadMessageAsync(response)).Should().Be(CatalogModerationLock.TakenDownMessage, name);
        }

        await using AppDbContext db = fixture.CreateDbContext();
        Release release = await db.Releases.SingleAsync(r => r.Id == s.Release.Id);
        release.Title.Should().Be("Seed Release");
        release.CoverObjectKey.Should().Be(s.CoverKey);
        release.Status.Should().Be(ReleaseStatus.TakenDown);
        (await db.Tracks.CountAsync(t => t.ReleaseId == s.Release.Id)).Should().Be(2);
        Track published = await db.Tracks.SingleAsync(t => t.Id == s.Published.Id);
        published.Title.Should().Be("Seed Track");
        (await db.TrackProvenances.SingleAsync(p => p.TrackId == s.Published.Id)).GeneratorVersion.Should().Be("v5");
        (await db.Tracks.SingleAsync(t => t.Id == s.Uploaded.Id)).Status.Should().Be(TrackStatus.Uploaded);
        (await db.UploadStarts.CountAsync(u => u.TrackId == s.Uploaded.Id)).Should().Be(0);
        _publicBucket.PresignedKeys.Should().BeEmpty("a refused cover upload stages nothing");
        _publicBucket.Keys.Should().Contain(s.CoverKey, "the cover isn't removed");
        _audio.PresignedKeys.Should().BeEmpty("a refused audio upload stages nothing");
    }

    [Fact]
    public async Task Admin_CanStillEditATakenDownRelease_AndItsTracks()
    {
        Seeded s = await SeedAsync(takeDownRelease: true);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string admin = ApiTestHost.Token(Guid.NewGuid(), "admin");

        (await SendAsync(client, HttpMethod.Put, $"/api/v1/creator/releases/{s.Release.Id}", admin, new UpdateReleaseRequest("Fixed By Support")))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(client, HttpMethod.Put, $"/api/v1/creator/tracks/{s.Published.Id}", admin, new UpdateTrackRequest("Fixed Track", null, null)))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(client, HttpMethod.Delete, $"/api/v1/creator/releases/{s.Release.Id}/cover", admin))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        await using AppDbContext db = fixture.CreateDbContext();
        Release release = await db.Releases.SingleAsync(r => r.Id == s.Release.Id);
        release.Title.Should().Be("Fixed By Support");
        release.CoverObjectKey.Should().BeNull();
        release.Status.Should().Be(ReleaseStatus.TakenDown, "an admin edit doesn't lift the takedown");
        (await db.Tracks.SingleAsync(t => t.Id == s.Published.Id)).Title.Should().Be("Fixed Track");
    }

    [Fact]
    public async Task AnotherCreator_StillGets404_NotTheLockMessage()
    {
        Seeded s = await SeedAsync(takeDownRelease: true);
        Guid intruder = Guid.NewGuid();
        await CatalogSeed.ArtistAsync(fixture, intruder);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(intruder, "creator");

        foreach ((string name, Func<HttpClient, string, Task<HttpResponseMessage>> send) in OwnerWrites(s))
            (await send(client, token)).StatusCode.Should().Be(HttpStatusCode.NotFound, name);
    }

    [Fact]
    public async Task ATakenDownTrack_OnAPublishedRelease_IsLocked_ItsSiblingIsNot()
    {
        Seeded s = await SeedAsync();
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track t = await db.Tracks.SingleAsync(x => x.Id == s.Published.Id);
            t.TakeDown(Guid.NewGuid(), Now);
            await db.SaveChangesAsync();
        }
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string owner = ApiTestHost.Token(s.OwnerUserId, "creator");
        string lockedTrack = $"/api/v1/creator/tracks/{s.Published.Id}";

        (await SendAsync(client, HttpMethod.Put, lockedTrack, owner, new UpdateTrackRequest("Edited", null, null)))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await SendAsync(client, HttpMethod.Put, $"{lockedTrack}/provenance", owner, ProvenanceEndpointTests.Request()))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await SendAsync(client, HttpMethod.Post, $"{lockedTrack}/original-upload", owner))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        // The release itself and the other track aren't taken down, so they stay editable.
        (await SendAsync(client, HttpMethod.Put, $"/api/v1/creator/tracks/{s.Uploaded.Id}", owner, new UpdateTrackRequest("Sibling Edited", null, null)))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(client, HttpMethod.Put, $"/api/v1/creator/releases/{s.Release.Id}", owner, new UpdateReleaseRequest("Release Renamed")))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        await using AppDbContext check = fixture.CreateDbContext();
        (await check.Tracks.SingleAsync(t => t.Id == s.Published.Id)).Title.Should().Be("Seed Track");
        (await check.Tracks.SingleAsync(t => t.Id == s.Uploaded.Id)).Title.Should().Be("Sibling Edited");
    }

    [Fact]
    public async Task TheOwnersViews_FlagWhatIsLocked()
    {
        Seeded down = await SeedAsync(takeDownRelease: true);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string owner = ApiTestHost.Token(down.OwnerUserId, "creator");

        CreatorTrackResponse single = (await (await SendAsync(client, HttpMethod.Get, $"/api/v1/creator/tracks/{down.Published.Id}", owner))
            .Content.ReadFromJsonAsync<CreatorTrackResponse>())!;
        single.LockedByModeration.Should().BeTrue("its release is taken down");

        CreatorReleasePageResponse page = (await (await SendAsync(client, HttpMethod.Get, "/api/v1/creator/releases", owner))
            .Content.ReadFromJsonAsync<CreatorReleasePageResponse>())!;
        CreatorReleaseWithTracksResponse item = page.Items.Single(i => i.Release.Id == down.Release.Id);
        item.Release.Status.Should().Be("TakenDown");
        item.Tracks.Should().HaveCount(2).And.OnlyContain(t => t.LockedByModeration);

        Seeded open = await SeedAsync();
        string other = ApiTestHost.Token(open.OwnerUserId, "creator");
        (await (await SendAsync(client, HttpMethod.Get, $"/api/v1/creator/tracks/{open.Published.Id}", other))
            .Content.ReadFromJsonAsync<CreatorTrackResponse>())!.LockedByModeration.Should().BeFalse();
    }

    [Fact]
    public async Task AReleaseTheCreatorHid_StaysEditable()
    {
        Seeded s = await SeedAsync(hideRelease: true);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string owner = ApiTestHost.Token(s.OwnerUserId, "creator");

        (await SendAsync(client, HttpMethod.Put, $"/api/v1/creator/releases/{s.Release.Id}", owner, new UpdateReleaseRequest("Renamed While Hidden")))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(client, HttpMethod.Delete, $"/api/v1/creator/releases/{s.Release.Id}/cover", owner))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(client, HttpMethod.Post, "/api/v1/creator/tracks", owner, new CreateTrackRequest(s.Release.Id, "Added While Hidden", null, null)))
            .StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task AnUpheldAppeal_LiftsTheLock()
    {
        Seeded s = await SeedAsync();
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string owner = ApiTestHost.Token(s.OwnerUserId, "creator");
        string admin = ApiTestHost.Token(Guid.NewGuid(), "admin");
        string release = $"/api/v1/creator/releases/{s.Release.Id}";

        HttpResponseMessage decided = await SendAsync(client, HttpMethod.Post, "/api/v1/platform/moderation/decisions", admin,
            new ModerationDecisionRequest("TakeDown", "Spam", "Facts.", false, null, "Release", s.Release.Id));
        decided.StatusCode.Should().Be(HttpStatusCode.Created);
        ModerationDecisionResponse decision = (await decided.Content.ReadFromJsonAsync<ModerationDecisionResponse>())!;

        (await SendAsync(client, HttpMethod.Put, release, owner, new UpdateReleaseRequest("Too Early")))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await SendAsync(client, HttpMethod.Post, $"/api/v1/creator/moderation/{decision.Id}/appeal", owner,
            new SubmitAppealRequest("This release is mine; here is the session."))).StatusCode.Should().Be(HttpStatusCode.OK);
        List<ModerationAppealResponse> appeals = (await (await SendAsync(client, HttpMethod.Get,
            "/api/v1/platform/moderation/appeals?status=Pending", admin)).Content.ReadFromJsonAsync<List<ModerationAppealResponse>>())!;
        ModerationAppealResponse appeal = appeals.Single(a => a.DecisionId == decision.Id);
        (await SendAsync(client, HttpMethod.Post, $"/api/v1/platform/moderation/appeals/{appeal.Id}/decide", admin,
            new DecideAppealRequest(true, "Session files check out."))).StatusCode.Should().Be(HttpStatusCode.OK);

        (await SendAsync(client, HttpMethod.Put, release, owner, new UpdateReleaseRequest("After The Appeal")))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        await using AppDbContext db = fixture.CreateDbContext();
        Release restored = await db.Releases.SingleAsync(r => r.Id == s.Release.Id);
        restored.Status.Should().Be(ReleaseStatus.Published);
        restored.Title.Should().Be("After The Appeal");
    }
}
