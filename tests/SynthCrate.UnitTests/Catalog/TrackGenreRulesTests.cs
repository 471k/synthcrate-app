using System.Text.Json;
using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Catalog;
using SynthCrate.Application.Catalog.Commands;
using SynthCrate.Application.Catalog.Genres;
using SynthCrate.Application.Common;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Catalog;

/// <summary>D50 P2: the genre rules on a track write (GS1, GS7, GS7b) and what the audit log keeps of them (GS9).</summary>
public class TrackGenreRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid House = Guid.NewGuid();
    private static readonly Guid Techno = Guid.NewGuid();
    private static readonly Guid DeepHouse = Guid.NewGuid();
    private static readonly Guid TechHouse = Guid.NewGuid();

    private static Track TrackWith(Guid? genreId, Guid? subGenreId, bool published)
    {
        Track track = new Track(Guid.NewGuid(), Guid.NewGuid(), "T", "t", genreId, subGenreId).WithAttestedProvenance(Now);
        track.BeginProcessing(Now);
        track.MarkProcessed(Now);
        if (published) track.PublishAsSeeded(Now);
        return track;
    }

    // ── GS7b: after the first publish ────────────────────────────────────────

    [Fact]
    public void BeforeTheFirstPublish_ACreatorChangesAnything()
    {
        Track track = TrackWith(House, DeepHouse, published: false);

        TrackGenreRules.EnsureAllowedAfterPublish(track, Techno, null, isAdmin: false);
        TrackGenreRules.EnsureAllowedAfterPublish(track, House, TechHouse, isAdmin: false);
        TrackGenreRules.EnsureAllowedAfterPublish(track, null, null, isAdmin: false);
    }

    [Fact]
    public void OncePublished_ACreatorMayFillAnEmptyGenre_AndAnEmptySubGenre()
    {
        Track noGenre = TrackWith(null, null, published: true);
        TrackGenreRules.EnsureAllowedAfterPublish(noGenre, House, null, isAdmin: false);
        TrackGenreRules.EnsureAllowedAfterPublish(noGenre, House, DeepHouse, isAdmin: false);
        TrackGenreRules.EnsureAllowedAfterPublish(noGenre, null, null, isAdmin: false);

        Track noSubGenre = TrackWith(House, null, published: true);
        TrackGenreRules.EnsureAllowedAfterPublish(noSubGenre, House, DeepHouse, isAdmin: false);
        TrackGenreRules.EnsureAllowedAfterPublish(noSubGenre, House, null, isAdmin: false);
    }

    [Fact]
    public void OncePublished_ACreatorCannotChangeOrClearAFilledGenreOrSubGenre()
    {
        Track track = TrackWith(House, DeepHouse, published: true);
        (Guid? Genre, Guid? SubGenre)[] changes =
        [
            (Techno, null),        // another genre
            (House, TechHouse),    // another sub-genre
            (House, null),         // the sub-genre cleared
            (null, null),          // both cleared
            (Techno, DeepHouse),   // another genre, the sub-genre kept
        ];

        foreach ((Guid? genre, Guid? subGenre) in changes)
        {
            track.Invoking(t => TrackGenreRules.EnsureAllowedAfterPublish(t, genre, subGenre, isAdmin: false))
                .Should().Throw<BusinessRuleViolationException>().WithMessage("To change the genre of a published track, contact us.");
        }

        TrackGenreRules.EnsureAllowedAfterPublish(track, House, DeepHouse, isAdmin: false); // sent back as it is

        Track noSubGenre = TrackWith(House, null, published: true);
        noSubGenre.Invoking(t => TrackGenreRules.EnsureAllowedAfterPublish(t, Techno, null, isAdmin: false))
            .Should().Throw<BusinessRuleViolationException>();
    }

    [Fact]
    public void OncePublished_TheRuleStillHolds_WhenTheTrackIsHiddenOrTakenDown()
    {
        Track hidden = TrackWith(House, null, published: true);
        hidden.Hide("review", Now);
        hidden.Invoking(t => TrackGenreRules.EnsureAllowedAfterPublish(t, Techno, null, isAdmin: false))
            .Should().Throw<BusinessRuleViolationException>();
    }

    [Fact]
    public void AnAdmin_ChangesAPublishedTracksGenre()
    {
        Track track = TrackWith(House, DeepHouse, published: true);

        TrackGenreRules.EnsureAllowedAfterPublish(track, Techno, null, isAdmin: true);
        TrackGenreRules.EnsureAllowedAfterPublish(track, House, TechHouse, isAdmin: true);
    }

    // ── PD110 (D51, AC2): a published track keeps a genre ────────────────────

    [Fact]
    public void AnAdmin_CannotRemoveAPublishedTracksGenre()
    {
        Track track = TrackWith(House, DeepHouse, published: true);
        Track noSubGenre = TrackWith(House, null, published: true);

        foreach (Track t in new[] { track, noSubGenre })
            t.Invoking(x => TrackGenreRules.EnsureAllowedAfterPublish(x, null, null, isAdmin: true))
                .Should().Throw<BusinessRuleViolationException>().WithMessage("A published track keeps a genre: choose another one.");
        TrackGenreRules.PublishedKeepsGenreMessage.Should().Be("A published track keeps a genre: choose another one.");
    }

    [Fact]
    public void AnAdmin_CannotRemoveTheGenre_WhileThePublishedTrackIsHidden()
    {
        Track hidden = TrackWith(House, null, published: true);
        hidden.Hide("review", Now);

        hidden.Invoking(t => TrackGenreRules.EnsureAllowedAfterPublish(t, null, null, isAdmin: true))
            .Should().Throw<BusinessRuleViolationException>().WithMessage(TrackGenreRules.PublishedKeepsGenreMessage);
    }

    [Fact]
    public void AnAdmin_RemovesAPublishedTracksSubGenre_AndKeepsTheGenre()
    {
        Track track = TrackWith(House, DeepHouse, published: true);

        TrackGenreRules.EnsureAllowedAfterPublish(track, House, null, isAdmin: true);
        TrackGenreRules.EnsureAllowedAfterPublish(track, Techno, null, isAdmin: true);
    }

    [Fact]
    public void AnAdmin_RemovesTheGenre_OfATrackThatWasNeverPublished()
    {
        Track draft = TrackWith(House, DeepHouse, published: false);

        TrackGenreRules.EnsureAllowedAfterPublish(draft, null, null, isAdmin: true);
    }

    [Fact]
    public void AnAdminsEdit_OfAPublishedTrackThatNeverHadAGenre_GoesThrough()
    {
        // Published before D50: there is no genre to keep, and the edit may be about the title only.
        Track noGenre = TrackWith(null, null, published: true);

        TrackGenreRules.EnsureAllowedAfterPublish(noGenre, null, null, isAdmin: true);
        TrackGenreRules.EnsureAllowedAfterPublish(noGenre, House, null, isAdmin: true);
    }

    [Fact]
    public void TheCreatorsRule_IsUnchanged_RemovingTheGenreStillReadsContactUs()
    {
        Track track = TrackWith(House, null, published: true);

        track.Invoking(t => TrackGenreRules.EnsureAllowedAfterPublish(t, null, null, isAdmin: false))
            .Should().Throw<BusinessRuleViolationException>().WithMessage(TrackGenreRules.ChangeAfterPublishMessage);
    }

    // ── GS1, GS7: what may be chosen ─────────────────────────────────────────

    private static async Task<(FakeDbContext Db, Genre House, Genre Techno, Genre DeepHouse, Genre Retired, Genre RetiredSub)> SeedGenresAsync()
    {
        FakeDbContext db = FakeDbContext.Create();
        Genre house = new("House", "house");
        Genre techno = new("Techno", "techno");
        Genre deepHouse = new("Deep House", "house-deep-house", house.Id);
        Genre retired = new("Retired", "retired");
        retired.SetActive(false);
        Genre retiredSub = new("Retired Sub", "house-retired-sub", house.Id);
        retiredSub.SetActive(false);
        db.Genres.AddRange(house, techno, deepHouse, retired, retiredSub);
        await db.SaveChangesAsync();
        return (db, house, techno, deepHouse, retired, retiredSub);
    }

    [Fact]
    public async Task AFamily_WithOneOfItsSubGenres_OrNone_IsAValidChoice()
    {
        (FakeDbContext db, Genre house, Genre techno, Genre deepHouse, _, _) = await SeedGenresAsync();

        await TrackGenreRules.EnsureValidChoiceAsync(db, house.Id, deepHouse.Id, null, null, default);
        await TrackGenreRules.EnsureValidChoiceAsync(db, techno.Id, null, null, null, default);
        await TrackGenreRules.EnsureValidChoiceAsync(db, null, null, house.Id, deepHouse.Id, default); // cleared
    }

    [Fact]
    public async Task ASubGenre_OfAnotherFamily_OrWithoutAGenre_OrAsTheGenre_IsRefused()
    {
        (FakeDbContext db, Genre house, Genre techno, Genre deepHouse, _, _) = await SeedGenresAsync();

        (await Refused(() => TrackGenreRules.EnsureValidChoiceAsync(db, techno.Id, deepHouse.Id, null, null, default)))
            .Should().Be(TrackGenreRules.UnknownSubGenreMessage);
        (await Refused(() => TrackGenreRules.EnsureValidChoiceAsync(db, null, deepHouse.Id, null, null, default)))
            .Should().Be(TrackGenreRules.SubGenreNeedsGenreMessage);
        (await Refused(() => TrackGenreRules.EnsureValidChoiceAsync(db, deepHouse.Id, null, null, null, default)))
            .Should().Be(TrackGenreRules.UnknownGenreMessage);
        (await Refused(() => TrackGenreRules.EnsureValidChoiceAsync(db, Guid.NewGuid(), null, null, null, default)))
            .Should().Be(TrackGenreRules.UnknownGenreMessage);
        (await Refused(() => TrackGenreRules.EnsureValidChoiceAsync(db, house.Id, techno.Id, null, null, default)))
            .Should().Be(TrackGenreRules.UnknownSubGenreMessage);
        (await Refused(() => TrackGenreRules.EnsureValidChoiceAsync(db, house.Id, Guid.NewGuid(), null, null, default)))
            .Should().Be(TrackGenreRules.UnknownSubGenreMessage);
    }

    [Fact]
    public async Task AnInactiveGenreOrSubGenre_IsRefusedWhenChosen_AndAcceptedWhenKept()
    {
        (FakeDbContext db, Genre house, _, Genre deepHouse, Genre retired, Genre retiredSub) = await SeedGenresAsync();

        (await Refused(() => TrackGenreRules.EnsureValidChoiceAsync(db, retired.Id, null, null, null, default)))
            .Should().Be(TrackGenreRules.InactiveGenreMessage);
        (await Refused(() => TrackGenreRules.EnsureValidChoiceAsync(db, house.Id, retiredSub.Id, house.Id, null, default)))
            .Should().Be(TrackGenreRules.InactiveSubGenreMessage);
        (await Refused(() => TrackGenreRules.EnsureValidChoiceAsync(db, house.Id, retiredSub.Id, house.Id, deepHouse.Id, default)))
            .Should().Be(TrackGenreRules.InactiveSubGenreMessage);

        // Kept: the pair the track already has, or its inactive genre with a sub-genre dropped.
        await TrackGenreRules.EnsureValidChoiceAsync(db, retired.Id, null, retired.Id, null, default);
        await TrackGenreRules.EnsureValidChoiceAsync(db, house.Id, retiredSub.Id, house.Id, retiredSub.Id, default);
        Genre retiredOwnSub = new("Own Sub", "retired-own-sub", retired.Id);
        db.Genres.Add(retiredOwnSub);
        await db.SaveChangesAsync();
        await TrackGenreRules.EnsureValidChoiceAsync(db, retired.Id, null, retired.Id, retiredOwnSub.Id, default);
        await TrackGenreRules.EnsureValidChoiceAsync(db, retired.Id, retiredOwnSub.Id, retired.Id, null, default);
    }

    private static async Task<string> Refused(Func<Task> act) =>
        (await act.Should().ThrowAsync<BusinessRuleViolationException>()).Which.Message;

    // ── The handler: GS7b, the admin pass, what the audit row keeps ───────────

    private static CatalogChangeEffects Effects(FakeDbContext db) =>
        new(db, Substitute.For<IJobScheduler>(), Substitute.For<ICatalogCache>());

    private static async Task<(FakeDbContext Db, Track Track, Genre House, Genre Techno, FakeCurrentUser Owner)> SeedPublishedTrackAsync()
    {
        FakeDbContext db = FakeDbContext.Create();
        FakeCurrentUser owner = FakeCurrentUser.Artist();
        Artist artist = new() { UserId = owner.UserId, FirstName = "Ana", LastName = "Kola", Email = $"{Guid.NewGuid():N}@test.local" };
        Release release = new(artist.Id, "Release", "release");
        release.Publish(Now);
        Genre house = new("House", "house");
        Genre techno = new("Techno", "techno");
        Track track = new Track(release.Id, artist.Id, "T", "t", house.Id).WithAttestedProvenance(Now);
        track.BeginProcessing(Now);
        track.MarkProcessed(Now);
        track.PublishAsSeeded(Now);
        db.Artists.Add(artist);
        db.Releases.Add(release);
        db.Genres.AddRange(house, techno);
        db.Tracks.Add(track);
        await db.SaveChangesAsync();
        return (db, track, house, techno, owner);
    }

    [Fact]
    public async Task UpdateTrack_ByItsCreator_RefusesAGenreChangeOnAPublishedTrack_AndLeavesTheRowAlone()
    {
        (FakeDbContext db, Track track, _, Genre techno, FakeCurrentUser owner) = await SeedPublishedTrackAsync();
        UpdateTrackCommand command = new(track.Id, new UpdateTrackRequest("Renamed", techno.Id, null));

        Func<Task> act = () => new UpdateTrackHandler(db, owner, TimeProvider.System, Effects(db)).Handle(command, default);

        (await act.Should().ThrowAsync<BusinessRuleViolationException>()).WithMessage(TrackGenreRules.ChangeAfterPublishMessage);
        Track row = db.Tracks.Single();
        (row.Title, row.GenreId).Should().Be(("T", track.GenreId));
    }

    [Fact]
    public async Task UpdateTrack_ByAnAdmin_ChangesAPublishedTracksGenre_AndRecordsTheIdsForTheAuditLog()
    {
        (FakeDbContext db, Track track, Genre house, Genre techno, _) = await SeedPublishedTrackAsync();
        UpdateTrackCommand command = new(track.Id, new UpdateTrackRequest("T", techno.Id, null));

        CreatorTrackResponse result = await new UpdateTrackHandler(db, FakeCurrentUser.Admin(), TimeProvider.System, Effects(db)).Handle(command, default);

        (result.GenreId, result.SubGenreId).Should().Be(((Guid?)techno.Id, (Guid?)null));
        (command.GenreChanged, command.PreviousGenreId, command.PreviousSubGenreId).Should().Be((true, (Guid?)house.Id, (Guid?)null));
        (command.AuditAction, command.AuditTargetType, command.AuditTargetId).Should().Be(("track.updated", nameof(Track), track.Id));

        using JsonDocument metadata = JsonDocument.Parse(AuditMetadataBuilder.Build(command));
        metadata.RootElement.GetProperty("genreId").GetGuid().Should().Be(techno.Id);
        metadata.RootElement.GetProperty("previousGenreId").GetGuid().Should().Be(house.Id);
        metadata.RootElement.GetProperty("genreChanged").GetBoolean().Should().BeTrue();
        metadata.RootElement.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(
            ["genreId", "subGenreId", "previousGenreId", "previousSubGenreId", "genreChanged"]);
    }

    [Fact]
    public async Task UpdateTrack_WithTheGenreSentBackAsItIs_ChangesTheTitleOnly()
    {
        (FakeDbContext db, Track track, Genre house, _, FakeCurrentUser owner) = await SeedPublishedTrackAsync();
        UpdateTrackCommand command = new(track.Id, new UpdateTrackRequest("  New title  ", house.Id, null));

        CreatorTrackResponse result = await new UpdateTrackHandler(db, owner, TimeProvider.System, Effects(db)).Handle(command, default);

        (result.Title, result.GenreId).Should().Be(("New title", (Guid?)house.Id));
        command.GenreChanged.Should().BeFalse();
    }

    // ── The audit metadata of the admin genre commands ───────────────────────

    [Fact]
    public void TheGenreCommands_KeepIdsSlugsAndFlagsInTheAuditLog_NeverMore()
    {
        Guid family = Guid.NewGuid();
        CreateGenreCommand create = new(new CreateGenreRequest("Deep House", family)) { NewId = Guid.NewGuid(), NewSlug = "house-deep-house" };
        UpdateGenreCommand update = new(Guid.NewGuid(), new UpdateGenreRequest("Deep House", false)) { Renamed = true };

        (create.AuditAction, create.AuditTargetType, create.AuditTargetId).Should().Be(("genre.created", nameof(Genre), create.NewId));
        (update.AuditAction, update.AuditTargetType, update.AuditTargetId).Should().Be(("genre.updated", nameof(Genre), update.Id));

        using JsonDocument created = JsonDocument.Parse(AuditMetadataBuilder.Build(create));
        created.RootElement.GetProperty("slug").GetString().Should().Be("house-deep-house");
        created.RootElement.GetProperty("parentGenreId").GetGuid().Should().Be(family);
        created.RootElement.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(["slug", "parentGenreId"]);

        using JsonDocument updated = JsonDocument.Parse(AuditMetadataBuilder.Build(update));
        (updated.RootElement.GetProperty("renamed").GetBoolean(), updated.RootElement.GetProperty("isActive").GetBoolean()).Should().Be((true, false));
        updated.RootElement.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo(["renamed", "isActive"]);
    }
}
