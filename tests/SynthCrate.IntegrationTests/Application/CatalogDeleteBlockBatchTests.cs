using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using SynthCrate.API.Endpoints;
using SynthCrate.Application.Catalog.Delete;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Moderation;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Application;

/// <summary>
/// SF5 (D29): the batched delete-block check for the My Tracks page gives exactly the per-release answer of
/// <see cref="CatalogDeleteRules.IsUnderModerationAsync"/> on a page that mixes every block, resolved items and clean
/// releases; the page shows the reason to the creator and none to an admin.
/// </summary>
[Collection("Database")]
public class CatalogDeleteBlockBatchTests(DatabaseFixture fixture)
{
    private static readonly DateTime Now = DateTime.UtcNow;

    private sealed record Page(Artist Artist, Dictionary<string, (Release Release, List<Track> Tracks)> Releases);

    private static ContentReport Report(ModerationTargetType type, Guid id) =>
        ContentReport.File(type, id, ReportReason.HatefulContent, null, null, null, true, "This is my work.", null, null, "iphash", "devhash", Now);

    /// <summary>One creator with nine releases: six blocked in different ways, three clean (one only by resolved items).</summary>
    private async Task<Page> SeedAsync(Guid userId)
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, userId);
        Dictionary<string, (Release, List<Track>)> releases = [];
        await using AppDbContext db = fixture.CreateDbContext();

        (Release, List<Track>) Add(string name, int trackCount)
        {
            Release release = new(artist.Id, name, CatalogSeed.Unique("release"));
            db.Releases.Add(release);
            List<Track> tracks = [];
            for (int i = 0; i < trackCount; i++)
            {
                Track track = new(release.Id, artist.Id, $"{name} {i}", CatalogSeed.Unique("track"), null);
                track.BeginProcessing(Now);
                track.MarkProcessed(Now);
                db.Tracks.Add(track);
                tracks.Add(track);
            }
            releases[name] = (release, tracks);
            return (release, tracks);
        }

        Add("clean", 2);
        Add("empty", 0);
        (Release takenDownRelease, _) = Add("release taken down", 1);
        takenDownRelease.TakeDown(Guid.NewGuid(), Now);
        (_, List<Track> takenDownTrack) = Add("track taken down", 2);
        takenDownTrack[1].TakeDown(Guid.NewGuid(), Now);
        (_, List<Track> reportedTrack) = Add("open track report", 2);
        db.ContentReports.Add(Report(ModerationTargetType.Track, reportedTrack[0].Id));
        (Release triagedRelease, _) = Add("triaged release report", 1);
        ContentReport triaged = Report(ModerationTargetType.Release, triagedRelease.Id);
        triaged.Assign(Guid.NewGuid());
        db.ContentReports.Add(triaged);
        (_, List<Track> flaggedTrack) = Add("open track flag", 1);
        db.ModerationFlags.Add(new ModerationFlag(ModerationFlagType.DuplicateAudio, ModerationTargetType.Track, flaggedTrack[0].Id, "dup", Now));
        (Release flaggedRelease, _) = Add("open release flag", 1);
        db.ModerationFlags.Add(new ModerationFlag(ModerationFlagType.DuplicateAudio, ModerationTargetType.Release, flaggedRelease.Id, "dup", Now));
        (Release resolvedRelease, List<Track> resolvedTrack) = Add("resolved only", 1);
        ModerationFlag resolved = new(ModerationFlagType.DuplicateAudio, ModerationTargetType.Track, resolvedTrack[0].Id, "dup", Now);
        resolved.Resolve();
        db.ModerationFlags.Add(resolved);
        ContentReport dismissed = Report(ModerationTargetType.Release, resolvedRelease.Id);
        dismissed.Close(ModerationAction.Dismiss, Now);
        db.ContentReports.Add(dismissed);
        ContentReport actioned = Report(ModerationTargetType.Track, resolvedTrack[0].Id);
        actioned.Close(ModerationAction.Warn, Now);
        db.ContentReports.Add(actioned);

        await db.SaveChangesAsync();
        return new Page(artist, releases);
    }

    private static readonly string[] BlockedNames =
        ["release taken down", "track taken down", "open track report", "triaged release report", "open track flag", "open release flag"];

    [Fact]
    public async Task BatchedCheck_EqualsThePerReleaseRule_ForEveryKindOfBlock()
    {
        Page page = await SeedAsync(Guid.NewGuid());
        Dictionary<Guid, IReadOnlyCollection<Guid>> input = page.Releases.Values.ToDictionary(
            r => r.Release.Id, r => (IReadOnlyCollection<Guid>)r.Tracks.Select(t => t.Id).ToList());

        await using AppDbContext db = fixture.CreateDbContext();
        IReadOnlySet<Guid> batched = await CatalogDeleteRules.BlockedReleaseIdsAsync(db, input, CancellationToken.None);

        HashSet<Guid> perRelease = [];
        foreach ((Guid releaseId, IReadOnlyCollection<Guid> trackIds) in input)
            if (await CatalogDeleteRules.IsUnderModerationAsync(db, releaseId, trackIds, CancellationToken.None))
                perRelease.Add(releaseId);

        batched.Should().BeEquivalentTo(perRelease);
        batched.Should().BeEquivalentTo(BlockedNames.Select(n => page.Releases[n].Release.Id));
    }

    [Fact]
    public async Task BatchedCheck_OnAnEmptyPage_IsEmpty()
    {
        await using AppDbContext db = fixture.CreateDbContext();
        (await CatalogDeleteRules.BlockedReleaseIdsAsync(db, new Dictionary<Guid, IReadOnlyCollection<Guid>>(), CancellationToken.None))
            .Should().BeEmpty();
    }

    [Fact]
    public async Task MyTracksPage_ShowsTheReasonToTheCreator_AndNoneToAnAdmin()
    {
        Guid userId = Guid.NewGuid();
        Page page = await SeedAsync(userId);
        using IHost host = await ApiTestHost.StartAsync(fixture, e => e.MapCreatorCatalogEndpoints());
        using HttpClient client = host.GetTestServer().CreateClient();

        async Task<Dictionary<string, string?>> ReasonsAsync(string role)
        {
            HttpResponseMessage response = await ApiTestHost.SendAsync(client, HttpMethod.Get, "/api/v1/creator/releases?pageSize=100", ApiTestHost.Token(userId, role));
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            CreatorReleasePageResponse body = (await response.Content.ReadFromJsonAsync<CreatorReleasePageResponse>())!;
            return body.Items.ToDictionary(i => i.Release.Title, i => i.Release.DeleteBlockedReason);
        }

        Dictionary<string, string?> creator = await ReasonsAsync("creator");
        creator.Should().HaveCount(page.Releases.Count);
        foreach ((string name, string? reason) in creator)
            reason.Should().Be(BlockedNames.Contains(name) ? CatalogDeleteMessages.ReleaseBlocked : null, name);

        (await ReasonsAsync("admin")).Values.Should().AllSatisfy(reason => reason.Should().BeNull());
    }
}
