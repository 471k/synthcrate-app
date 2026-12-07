using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using SynthCrate.API.Endpoints;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Provenance;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Persistence.Configurations;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Endpoints;

/// <summary>
/// Risk-areas P2: provenance is owner-only (404 for another creator on read and write), an admin can correct it, the
/// public track page shows it only through the visibility rule, and the public generator list excludes inactive
/// entries. Runs against the seeded generator list and placeholder wording (migration AddTrackProvenance).
/// </summary>
[Collection("Database")]
public class ProvenanceEndpointTests(DatabaseFixture fixture)
{
    private Task<IHost> StartAsync() => ApiTestHost.StartAsync(fixture, e =>
    {
        e.MapCreatorCatalogEndpoints();
        e.MapCatalogEndpoints();
    });

    /// <summary>An instrumental arranged by a person (v1: Instrumental + Arranged), declared per part (D31).</summary>
    internal static SaveTrackProvenanceRequest Request() =>
        new(AiGeneratorSeed.Udio, "1.5", null,
        [
            new("Composition", "AiAssisted", null),
            new("Lyrics", "NotApplicable", null),
            new("Vocals", "NotApplicable", null),
            new("Instrumentation", "AiGenerated", null),
            new("PostProduction", "AiGenerated", null),
        ], "Pro", "GeneratorWebsite", null, 0, true);

    [Fact]
    public async Task AnotherCreator_Gets404_OnProvenanceReadAndWrite()
    {
        Artist owner = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, owner);
        Guid intruder = Guid.NewGuid();
        await CatalogSeed.ArtistAsync(fixture, intruder);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(intruder, "creator");

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/creator/tracks/{track.Id}/provenance", token))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Put, $"/api/v1/creator/tracks/{track.Id}/provenance", token, Request()))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/creator/tracks/{track.Id}/publish", token))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/creator/tracks/{track.Id}", token))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        await using AppDbContext db = fixture.CreateDbContext();
        (await db.TrackProvenances.SingleAsync(p => p.TrackId == track.Id)).GeneratorId.Should().Be(AiGeneratorSeed.Suno);
    }

    [Fact]
    public async Task Owner_SavesProvenance_ThenPublishes_AndThePublicPageShowsIt()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishRelease: false, publishTrack: false);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        string token = ApiTestHost.Token(userId, "creator");

        HttpResponseMessage saved = await ApiTestHost.SendAsync(client, HttpMethod.Put, $"/api/v1/creator/tracks/{track.Id}/provenance", token, Request());
        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        CreatorTrackProvenanceResponse body = (await saved.Content.ReadFromJsonAsync<CreatorTrackProvenanceResponse>())!;
        body.CurrentAttestation.IsPlaceholder.Should().BeTrue();
        body.AttestationIsCurrent.Should().BeTrue();
        body.Provenance!.Classification.Should().Be("AiAssisted");
        body.Provenance.Parts.Should().HaveCount(5).And.Contain(new ProvenancePartResponse("Composition", "AiAssisted", null));
        body.Provenance.GeneratorPlan.Should().Be("Pro");
        body.Provenance.DownloadChannel.Should().Be("GeneratorWebsite");

        CreatorTrackProvenanceResponse read = (await (await ApiTestHost.SendAsync(client, HttpMethod.Get,
            $"/api/v1/creator/tracks/{track.Id}/provenance", token)).Content.ReadFromJsonAsync<CreatorTrackProvenanceResponse>())!;
        read.Provenance!.Classification.Should().Be("AiAssisted");
        read.Provenance.Parts.Should().Equal(body.Provenance.Parts);

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, $"/api/v1/tracks/{track.Slug}", null))
            .StatusCode.Should().Be(HttpStatusCode.NotFound, "an unpublished track is not public");

        // D50 GS6: provenance alone no longer publishes; the track needs a genre too.
        HttpResponseMessage noGenre = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/creator/tracks/{track.Id}/publish", token);
        ((int)noGenre.StatusCode).Should().Be(422);
        (await ApiTestHost.ReadMessageAsync(noGenre)).Should().Be(Track.GenreRequiredToPublishMessage);
        await CatalogSeed.SetGenreAsync(fixture, track.Id, GenreSeed.Electronica);

        (await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/creator/tracks/{track.Id}/publish", token))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        PublicTrackResponse page = (await client.GetFromJsonAsync<PublicTrackResponse>($"/api/v1/tracks/{track.Slug}"))!;
        page.Provenance!.GeneratorName.Should().Be("Udio");
        page.Provenance.Summary.Should().Contain("Instrumental").And.Contain("Arranged by a person");
        page.Provenance.Summary.Should().StartWith("Made with AI: Udio (1.5). AI-assisted. ");
        page.Provenance.Classification.Should().Be("AiAssisted");
        page.Provenance.Parts.Should().Equal(body.Provenance.Parts);
        string raw = await client.GetStringAsync($"/api/v1/tracks/{track.Slug}");
        raw.Should().NotContain("generatorPlan").And.NotContain("downloadChannel", "plans and channels are not public (PV7)");

        await using AppDbContext db = fixture.CreateDbContext();
        (await db.TrackProvenanceHistory.CountAsync(h => h.TrackId == track.Id)).Should().Be(1);
    }

    [Fact]
    public async Task HiddenTrack_ProvenanceIsNotPublic()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track row = await db.Tracks.SingleAsync(t => t.Id == track.Id);
            row.Hide("review", DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await client.GetAsync($"/api/v1/tracks/{track.Slug}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Admin_CanEditAnotherCreatorsProvenance()
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Put, $"/api/v1/creator/tracks/{track.Id}/provenance",
            ApiTestHost.Token(Guid.NewGuid(), "admin"), Request())).StatusCode.Should().Be(HttpStatusCode.OK);

        await using AppDbContext db = fixture.CreateDbContext();
        TrackProvenance p = await db.TrackProvenances.SingleAsync(x => x.TrackId == track.Id);
        p.GeneratorId.Should().Be(AiGeneratorSeed.Udio);
        p.AttestedByUserId.Should().Be(artist.UserId!.Value, "the admin corrected details but the creator's attestation stands");
    }

    [Fact]
    public async Task GeneratorList_IsPublic_AndExcludesInactive()
    {
        string slug = CatalogSeed.Unique("retired-gen");
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            db.AiGenerators.Add(new AiGenerator("Retired", slug, 1, isActive: false));
            await db.SaveChangesAsync();
        }
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        List<AiGeneratorResponse> list = (await client.GetFromJsonAsync<List<AiGeneratorResponse>>("/api/v1/ai-generators"))!;
        list.Should().Contain(g => g.Slug == "suno").And.Contain(g => g.IsOther);
        list.Should().NotContain(g => g.Slug == slug);
    }

    [Fact]
    public async Task AdminProvenanceLists_AreAdminOnly()
    {
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/platform/ai-generators", null))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/platform/ai-generators", ApiTestHost.Token(Guid.NewGuid(), "creator")))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.SendAsync(client, HttpMethod.Post, "/api/v1/platform/attestation-wordings", ApiTestHost.Token(Guid.NewGuid(), "listener"),
            new CreateAttestationWordingRequest("x"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/platform/attestation-wordings", ApiTestHost.Token(Guid.NewGuid(), "admin")))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Save_WithoutAnAiGeneratedPart_IsRefused_WithThePd38Message()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishRelease: false, publishTrack: false);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();
        SaveTrackProvenanceRequest assistedOnly = Request() with
        {
            Parts = Request().Parts.Select(p => p with { Origin = p.Origin == "AiGenerated" ? "AiAssisted" : p.Origin }).ToList(),
        };

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Put,
            $"/api/v1/creator/tracks/{track.Id}/provenance", ApiTestHost.Token(userId, "creator"), assistedOnly);

        ((int)response.StatusCode).Should().Be(422);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Contain(ProvenanceRules.AiOnlyMessage);
        await using AppDbContext db = fixture.CreateDbContext();
        (await db.TrackProvenanceHistory.CountAsync(h => h.TrackId == track.Id)).Should().Be(0);
    }

    [Fact]
    public async Task Save_StoresTheParts_TheDerivedV1Fields_AndTheLabel()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishRelease: false, publishTrack: false);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Put, $"/api/v1/creator/tracks/{track.Id}/provenance",
            ApiTestHost.Token(userId, "creator"), Request())).StatusCode.Should().Be(HttpStatusCode.OK);

        await using AppDbContext db = fixture.CreateDbContext();
        TrackProvenance p = await db.TrackProvenances.SingleAsync(x => x.TrackId == track.Id);
        p.CompositionOrigin.Should().Be(PartOrigin.AiAssisted);
        p.VocalsMode.Should().Be(VocalsMode.Instrumental);
        p.HumanEditing.Should().Be(HumanEditing.Arranged);
        p.AiClassification.Should().Be(AiClassification.AiAssisted, "a person helped compose it");
        p.GeneratorPlan.Should().Be("Pro");
        p.DownloadChannel.Should().Be(DownloadChannel.GeneratorWebsite);
        TrackProvenanceHistory h = await db.TrackProvenanceHistory.SingleAsync(x => x.TrackId == track.Id);
        h.CompositionOrigin.Should().Be(PartOrigin.AiAssisted);
        h.GeneratorPlan.Should().Be("Pro");
    }

    [Fact]
    public async Task Publish_IsRefused_ForASavedRowWithNoAiGeneratedPart()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishRelease: false, publishTrack: false);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            // A row from before PD38 (or edited outside the app) with no AI-generated part.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE track_provenances SET CompositionOrigin = 'AiAssisted', LyricsOrigin = 'Human', VocalsOrigin = 'Human',
                    InstrumentationOrigin = 'AiAssisted', PostProductionOrigin = 'Human' WHERE TrackId = {track.Id}
                """);
        }
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/creator/tracks/{track.Id}/publish",
            ApiTestHost.Token(userId, "creator"));

        ((int)response.StatusCode).Should().Be(422);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Be(ProvenanceRules.AiOnlyMessage);
        await using AppDbContext check = fixture.CreateDbContext();
        (await check.Tracks.SingleAsync(t => t.Id == track.Id)).Status.Should().Be(TrackStatus.Processed);
    }

    [Fact]
    public async Task SuspendedOwner_Gets403_OnSave()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId, suspended: true);
        (_, Track track) = await CatalogSeed.PublishedTrackAsync(fixture, artist, publishRelease: false, publishTrack: false);
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        (await ApiTestHost.SendAsync(client, HttpMethod.Put, $"/api/v1/creator/tracks/{track.Id}/provenance",
            ApiTestHost.Token(userId, "creator"), Request())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Publish_WithoutProvenance_IsRefusedWithAPlainMessage()
    {
        Guid userId = Guid.NewGuid();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        Guid trackId;
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Release release = new(artist.Id, "R", CatalogSeed.Unique("rel"));
            Track t = new(release.Id, artist.Id, "T", CatalogSeed.Unique("trk"), null);
            t.BeginProcessing(DateTime.UtcNow);
            t.MarkProcessed(DateTime.UtcNow);
            db.Releases.Add(release);
            db.Tracks.Add(t);
            await db.SaveChangesAsync();
            trackId = t.Id;
        }
        using IHost host = await StartAsync();
        using HttpClient client = host.GetTestServer().CreateClient();

        HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Post, $"/api/v1/creator/tracks/{trackId}/publish",
            ApiTestHost.Token(userId, "creator"));
        ((int)response.StatusCode).Should().Be(422);
        (await ApiTestHost.ReadMessageAsync(response)).Should().Contain("declare how this track was made");

        await using AppDbContext check = fixture.CreateDbContext();
        (await check.Tracks.SingleAsync(t => t.Id == trackId)).Status.Should().Be(TrackStatus.Processed);
    }
}
