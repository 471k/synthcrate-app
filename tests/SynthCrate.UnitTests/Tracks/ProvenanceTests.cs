using FluentAssertions;
using SynthCrate.Application.Tracks;
using SynthCrate.Application.Tracks.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Provenance;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Tracks;

/// <summary>Risk-areas P2: the publish gate, the provenance rules and the attestation history.</summary>
public class ProvenanceDomainTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

    internal static ProvenanceDetails Details(Guid generatorId, bool isOther = false, string? otherName = null,
        ProvenanceParts? parts = null) =>
        new(generatorId, isOther, "1", otherName, parts ?? ProvenanceParts.FromV1(VocalsMode.Instrumental, HumanEditing.None),
            "Free", DownloadChannel.GeneratorWebsite, null);

    private static Track Processed(bool withGenre = true)
    {
        Track t = new(Guid.NewGuid(), Guid.NewGuid(), "T", "t", withGenre ? Guid.NewGuid() : null);
        t.BeginProcessing(Now);
        t.MarkProcessed(Now);
        return t;
    }

    [Fact]
    public void Publish_WithoutProvenance_IsBlocked()
    {
        Track t = Processed();
        t.Invoking(x => x.Publish(Now, ProvenanceFakes.KnownVersions))
            .Should().Throw<BusinessRuleViolationException>().WithMessage("*declare how this track was made*");
        t.Status.Should().Be(TrackStatus.Processed);
    }

    [Fact]
    public void Publish_WithoutAttestation_IsBlocked()
    {
        Track t = Processed();
        t.EnsureProvenance(Now).Declare(Details(Guid.NewGuid()), Now);
        t.Invoking(x => x.Publish(Now, ProvenanceFakes.KnownVersions))
            .Should().Throw<BusinessRuleViolationException>().WithMessage("*accept the attestation*");
    }

    [Fact]
    public void Publish_WithAnUnknownWordingVersion_IsBlocked()
    {
        Track t = Processed().WithAttestedProvenance(Now);
        t.Invoking(x => x.Publish(Now, new HashSet<int> { 1, 2 }))
            .Should().Throw<BusinessRuleViolationException>().WithMessage("*not on record*");
    }

    [Fact]
    public void Publish_WithCompleteAttestedProvenance_Succeeds()
    {
        Track t = Processed().WithAttestedProvenance(Now);
        t.Publish(Now, ProvenanceFakes.KnownVersions);
        t.Status.Should().Be(TrackStatus.Published);
    }

    // D50 GS6 (PD101): a genre is needed to publish; the rule is checked after the provenance rules.
    [Fact]
    public void Publish_WithoutAGenre_IsBlocked_AndTheTrackStaysProcessed()
    {
        Track t = Processed(withGenre: false).WithAttestedProvenance(Now);
        t.Invoking(x => x.Publish(Now, ProvenanceFakes.KnownVersions))
            .Should().Throw<BusinessRuleViolationException>().WithMessage("Before publishing, choose a genre.");
        t.Status.Should().Be(TrackStatus.Processed);
        t.PublishedAt.Should().BeNull();

        t.Edit(t.Title, Guid.NewGuid(), null, Now);
        t.Publish(Now, ProvenanceFakes.KnownVersions);
        t.Status.Should().Be(TrackStatus.Published);
    }

    [Fact]
    public void Publish_WithoutAGenreOrProvenance_NamesTheProvenanceFirst()
    {
        Track t = Processed(withGenre: false);
        t.Invoking(x => x.Publish(Now, ProvenanceFakes.KnownVersions))
            .Should().Throw<BusinessRuleViolationException>().WithMessage("*declare how this track was made*");
    }

    // PD101: a track published before the rule keeps its place; hiding and restoring it never asks for a genre.
    [Fact]
    public void ATrackPublishedWithoutAGenre_SurvivesHideAndRestore()
    {
        Track t = Processed(withGenre: false).WithAttestedProvenance(Now);
        t.PublishAsSeeded(Now);
        t.GenreId.Should().BeNull();
        t.Status.Should().Be(TrackStatus.Published);

        t.Hide("review", Now);
        t.Restore(Now);
        t.Status.Should().Be(TrackStatus.Published);

        t.TakeDown(Guid.NewGuid(), Now);
        t.RestoreTo(TrackStatus.Published, null, Now);
        t.Status.Should().Be(TrackStatus.Published);
    }

    [Fact]
    public void Edit_SetsTheGenreAndTheSubGenre()
    {
        Track t = Processed(withGenre: false);
        Guid genre = Guid.NewGuid();
        Guid sub = Guid.NewGuid();
        t.Edit("Renamed", genre, sub, Now);
        t.Title.Should().Be("Renamed");
        t.GenreId.Should().Be(genre);
        t.SubGenreId.Should().Be(sub);
    }

    [Fact]
    public void Other_RequiresTheToolsName()
    {
        TrackProvenance p = new(Guid.NewGuid(), Now);
        p.Invoking(x => x.Declare(Details(Guid.NewGuid(), isOther: true, otherName: "  "), Now))
            .Should().Throw<BusinessRuleViolationException>().WithMessage("*Other*");

        p.Declare(Details(Guid.NewGuid(), isOther: true, otherName: " MyTool "), Now);
        p.OtherGeneratorName.Should().Be("MyTool");
    }

    [Fact]
    public void ANamedGenerator_DropsTheOtherName()
    {
        TrackProvenance p = new(Guid.NewGuid(), Now);
        p.Declare(Details(Guid.NewGuid(), otherName: "ignored"), Now);
        p.OtherGeneratorName.Should().BeNull();
    }

    [Fact]
    public void Summary_StatesOnlyWhatWasDeclared()
    {
        TrackProvenance p = new(Guid.NewGuid(), Now);
        p.Declare(Details(Guid.NewGuid(), parts: ProvenanceParts.FromV1(VocalsMode.SyntheticVocals,
            HumanEditing.Edited | HumanEditing.Arranged)) with
        { GeneratorVersion = "v5" }, Now);
        ProvenanceText.Summary(p, "Suno")
            .Should().Be("Made with AI: Suno (v5). AI-assisted. AI-generated vocals. Edited and arranged by a person.");
        ProvenanceText.EditingNames(p.HumanEditing).Should().Equal("Edited", "Arranged");
    }

    [Fact]
    public void Summary_NamesTheLabel_AfterTheGenerator()
    {
        TrackProvenance p = new(Guid.NewGuid(), Now);
        p.Declare(Details(Guid.NewGuid(), parts: ProvenanceParts.FromV1(VocalsMode.Instrumental, HumanEditing.Edited)) with
        {
            GeneratorVersion = "v5",
        }, Now);
        ProvenanceText.Summary(p, "Suno").Should().Be("Made with AI: Suno (v5). Fully AI. Instrumental. Edited by a person.");
    }

    [Fact]
    public void Responses_CarryTheParts_AndTheLabel_AndOnlyTheCreatorsCarryPlanAndChannel()
    {
        TrackProvenance p = new(Guid.NewGuid(), Now);
        p.Declare(Details(Guid.NewGuid(), parts: ProvenanceParts.FromV1(VocalsMode.HumanVocals, HumanEditing.None) with
        {
            Instrumentation = new PartDeclaration(PartOrigin.AiGenerated, "Stem tool"),
        }), Now);

        TrackProvenanceResponse creator = ProvenanceText.ToResponse(p, "Suno");
        creator.Parts.Select(x => x.Part).Should().Equal("Composition", "Lyrics", "Vocals", "Instrumentation", "PostProduction");
        creator.Parts.Should().Contain(new ProvenancePartResponse("Instrumentation", "AiGenerated", "Stem tool"));
        creator.Parts.Should().Contain(new ProvenancePartResponse("Vocals", "Human", null));
        creator.Classification.Should().Be("AiAssisted");
        creator.VocalsMode.Should().Be("HumanVocals");
        creator.GeneratorPlan.Should().Be("Free");
        creator.DownloadChannel.Should().Be("GeneratorWebsite");

        PublicProvenanceResponse listener = ProvenanceText.ToPublic(p, "Suno");
        listener.Parts.Should().Equal(creator.Parts);
        listener.Classification.Should().Be("AiAssisted");
        typeof(PublicProvenanceResponse).GetProperty("GeneratorPlan").Should().BeNull("plans are not public (PV7)");
        typeof(PublicProvenanceResponse).GetProperty("DownloadChannel").Should().BeNull("channels are not public (PV7)");
    }
}

public class SaveTrackProvenanceHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly FakeCurrentUser _creator = FakeCurrentUser.Artist();
    private readonly AiGenerator _suno = new("Suno", "suno", 10);
    private readonly AiGenerator _other = new("Other", AiGenerator.OtherSlug, 1000);
    private readonly AiGenerator _retired = new("Old", "old", 5, isActive: false);

    private async Task<Track> SeedAsync(Guid ownerUserId, bool suspended = false)
    {
        Artist artist = new() { UserId = ownerUserId, FirstName = "A", LastName = "B", Email = "a@test.local" };
        if (suspended) artist.Suspend("x", DateTime.UtcNow);
        Release release = new(artist.Id, "R", "r");
        Track track = new(release.Id, artist.Id, "T", "t", null);
        _db.Artists.Add(artist);
        _db.Releases.Add(release);
        _db.Tracks.Add(track);
        _db.AiGenerators.AddRange(_suno, _other, _retired);
        _db.AttestationWordings.Add(new AttestationWording(0, AttestationWording.PlaceholderText, true, DateTime.UtcNow));
        await _db.SaveChangesAsync();
        return track;
    }

    internal static IReadOnlyList<ProvenancePartRequest> Parts(string vocals = "AiGenerated", string lyrics = "AiGenerated",
        string composition = "AiGenerated", string instrumentation = "AiGenerated", string postProduction = "Human") =>
    [
        new("Composition", composition, null),
        new("Lyrics", lyrics, null),
        new("Vocals", vocals, null),
        new("Instrumentation", instrumentation, null),
        new("PostProduction", postProduction, null),
    ];

    private static SaveTrackProvenanceRequest Request(Guid generatorId, int version = 0, string? other = null) =>
        new(generatorId, "v5", other, Parts(), "Pro", "GeneratorWebsite", "Mastered by hand.", version, true);

    private SaveTrackProvenanceHandler Sut(FakeCurrentUser user) => new(_db, user, TimeProvider.System);

    [Fact]
    public async Task Owner_SavesAndAttests_AndHistoryIsAppended()
    {
        Track track = await SeedAsync(_creator.UserId);

        CreatorTrackProvenanceResponse first = await Sut(_creator).Handle(new SaveTrackProvenanceCommand(track.Id, Request(_suno.Id)), default);
        first.Provenance!.IsComplete.Should().BeTrue();
        first.AttestationIsCurrent.Should().BeTrue();

        _db.AttestationWordings.Add(new AttestationWording(1, "Real wording", false, DateTime.UtcNow));
        await _db.SaveChangesAsync();
        await Sut(_creator).Handle(new SaveTrackProvenanceCommand(track.Id, Request(_suno.Id, version: 1)), default);

        _db.TrackProvenances.Single().AttestationVersion.Should().Be(1);
        _db.TrackProvenanceHistory.Select(h => h.AttestationVersion).OrderBy(v => v).Should().Equal(0, 1);
    }

    [Fact]
    public async Task StaleWordingVersion_IsRefused()
    {
        Track track = await SeedAsync(_creator.UserId);
        _db.AttestationWordings.Add(new AttestationWording(1, "Real wording", false, DateTime.UtcNow));
        await _db.SaveChangesAsync();

        Func<Task> act = () => Sut(_creator).Handle(new SaveTrackProvenanceCommand(track.Id, Request(_suno.Id, version: 0)), default);
        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage(SaveTrackProvenanceHandler.StaleAttestationMessage);
        _db.TrackProvenances.Should().BeEmpty();
    }

    [Fact]
    public async Task InactiveGenerator_IsRefused()
    {
        Track track = await SeedAsync(_creator.UserId);
        Func<Task> act = () => Sut(_creator).Handle(new SaveTrackProvenanceCommand(track.Id, Request(_retired.Id)), default);
        await act.Should().ThrowAsync<BusinessRuleViolationException>();
    }

    [Fact]
    public async Task Other_WithoutAName_IsRefused()
    {
        Track track = await SeedAsync(_creator.UserId);
        Func<Task> act = () => Sut(_creator).Handle(new SaveTrackProvenanceCommand(track.Id, Request(_other.Id)), default);
        await act.Should().ThrowAsync<BusinessRuleViolationException>().WithMessage("*Other*");
    }

    [Fact]
    public async Task AnotherCreator_GetsNotFound()
    {
        Track track = await SeedAsync(Guid.NewGuid());
        Func<Task> act = () => Sut(_creator).Handle(new SaveTrackProvenanceCommand(track.Id, Request(_suno.Id)), default);
        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task SuspendedOwner_IsForbidden()
    {
        Track track = await SeedAsync(_creator.UserId, suspended: true);
        Func<Task> act = () => Sut(_creator).Handle(new SaveTrackProvenanceCommand(track.Id, Request(_suno.Id)), default);
        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Admin_CorrectsDetails_ButNeverAttestsForTheCreator()
    {
        Track track = await SeedAsync(Guid.NewGuid());
        CreatorTrackProvenanceResponse result = await Sut(FakeCurrentUser.Admin())
            .Handle(new SaveTrackProvenanceCommand(track.Id, Request(_suno.Id)), default);

        result.Provenance!.GeneratorName.Should().Be("Suno");
        result.Provenance.IsComplete.Should().BeFalse();
        _db.TrackProvenances.Single().AttestedByUserId.Should().BeNull();
    }

    [Fact]
    public void Command_IsAudited()
    {
        SaveTrackProvenanceCommand command = new(Guid.NewGuid(), Request(Guid.NewGuid()));
        command.AuditAction.Should().Be("track.provenance_saved");
        command.AuditTargetId.Should().Be(command.TrackId);
    }

    [Fact]
    public void Validator_RequiresAttestationAndKnownEnums()
    {
        SaveTrackProvenanceValidator validator = new();
        validator.ShouldFailOn(new SaveTrackProvenanceCommand(Guid.NewGuid(), Request(Guid.NewGuid()) with { Attested = false }), "Request.Attested");
        validator.ShouldFailOn(new SaveTrackProvenanceCommand(Guid.NewGuid(), Request(Guid.NewGuid()) with { Parts = Parts(vocals: "Robot") }), "Request.Parts");
        validator.ShouldFailOn(new SaveTrackProvenanceCommand(Guid.NewGuid(), Request(Guid.NewGuid()) with { Parts = Parts(vocals: "1") }), "Request.Parts");
        validator.ShouldFailOn(new SaveTrackProvenanceCommand(Guid.NewGuid(), Request(Guid.NewGuid()) with { Parts = Parts().Take(4).ToList() }), "Request.Parts");
        validator.ShouldFailOn(new SaveTrackProvenanceCommand(Guid.NewGuid(), Request(Guid.NewGuid()) with { GeneratorPlan = " " }), "Request.GeneratorPlan");
        validator.ShouldFailOn(new SaveTrackProvenanceCommand(Guid.NewGuid(), Request(Guid.NewGuid()) with { GeneratorPlan = new string('x', 65) }), "Request.GeneratorPlan");
        validator.ShouldFailOn(new SaveTrackProvenanceCommand(Guid.NewGuid(), Request(Guid.NewGuid()) with { DownloadChannel = "Torrent" }), "Request.DownloadChannel");
        validator.ShouldFailOn(new SaveTrackProvenanceCommand(Guid.NewGuid(), Request(Guid.NewGuid()) with { DownloadChannel = "0" }), "Request.DownloadChannel");
        validator.ShouldFailOn(new SaveTrackProvenanceCommand(Guid.NewGuid(), Request(Guid.NewGuid()) with { GeneratorVersion = new string('x', 65) }), "Request.GeneratorVersion");
        validator.ShouldBeValid(new SaveTrackProvenanceCommand(Guid.NewGuid(), Request(Guid.NewGuid())));
    }
}

public class PublishTrackHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly FakeCurrentUser _creator = FakeCurrentUser.Artist();

    [Fact]
    public async Task Publish_AlsoPublishesADraftRelease()
    {
        Artist artist = new() { UserId = _creator.UserId, FirstName = "A", LastName = "B", Email = "a@test.local" };
        Release release = new(artist.Id, "R", "r");
        Track track = new(release.Id, artist.Id, "T", "t", Guid.NewGuid());
        track.BeginProcessing(DateTime.UtcNow);
        track.MarkProcessed(DateTime.UtcNow);
        track.WithAttestedProvenance(DateTime.UtcNow);
        _db.Artists.Add(artist);
        _db.Releases.Add(release);
        _db.Tracks.Add(track);
        _db.AttestationWordings.Add(new AttestationWording(0, AttestationWording.PlaceholderText, true, DateTime.UtcNow));
        await _db.SaveChangesAsync();

        CreatorTrackResponse result = await new PublishTrackHandler(_db, _creator, TimeProvider.System)
            .Handle(new PublishTrackCommand(track.Id), default);

        result.Status.Should().Be(nameof(TrackStatus.Published));
        _db.Releases.Single().Status.Should().Be(ReleaseStatus.Published);
    }

    [Fact]
    public async Task Publish_WithoutAGenre_LeavesEverythingUnpublished()
    {
        Artist artist = new() { UserId = _creator.UserId, FirstName = "A", LastName = "B", Email = "a@test.local" };
        Release release = new(artist.Id, "R", "r");
        Track track = new(release.Id, artist.Id, "T", "t", null);
        track.BeginProcessing(DateTime.UtcNow);
        track.MarkProcessed(DateTime.UtcNow);
        track.WithAttestedProvenance(DateTime.UtcNow);
        _db.Artists.Add(artist);
        _db.Releases.Add(release);
        _db.Tracks.Add(track);
        _db.AttestationWordings.Add(new AttestationWording(0, AttestationWording.PlaceholderText, true, DateTime.UtcNow));
        await _db.SaveChangesAsync();

        Func<Task> act = () => new PublishTrackHandler(_db, _creator, TimeProvider.System).Handle(new PublishTrackCommand(track.Id), default);

        (await act.Should().ThrowAsync<BusinessRuleViolationException>()).WithMessage(Track.GenreRequiredToPublishMessage);
        _db.Tracks.Single().Status.Should().Be(TrackStatus.Processed);
        _db.Releases.Single().Status.Should().Be(ReleaseStatus.Draft);
    }

    [Fact]
    public async Task Publish_WithoutProvenance_LeavesEverythingUnpublished()
    {
        Artist artist = new() { UserId = _creator.UserId, FirstName = "A", LastName = "B", Email = "a@test.local" };
        Release release = new(artist.Id, "R", "r");
        Track track = new(release.Id, artist.Id, "T", "t", null);
        track.BeginProcessing(DateTime.UtcNow);
        track.MarkProcessed(DateTime.UtcNow);
        _db.Artists.Add(artist);
        _db.Releases.Add(release);
        _db.Tracks.Add(track);
        await _db.SaveChangesAsync();

        Func<Task> act = () => new PublishTrackHandler(_db, _creator, TimeProvider.System).Handle(new PublishTrackCommand(track.Id), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>();
        _db.Releases.Single().Status.Should().Be(ReleaseStatus.Draft);
    }
}

public class AiGeneratorAdminTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();

    [Fact]
    public async Task Create_SlugsTheName_AndRefusesADuplicate()
    {
        AdminAiGeneratorResponse created = await new CreateAiGeneratorHandler(_db)
            .Handle(new CreateAiGeneratorCommand(new CreateAiGeneratorRequest("Stable Audio", 70)), default);
        created.Slug.Should().Be("stable-audio");

        Func<Task> again = () => new CreateAiGeneratorHandler(_db)
            .Handle(new CreateAiGeneratorCommand(new CreateAiGeneratorRequest("Stable  Audio", 71)), default);
        await again.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Other_CannotBeDeactivated()
    {
        AiGenerator other = new("Other", AiGenerator.OtherSlug, 1000);
        _db.AiGenerators.Add(other);
        await _db.SaveChangesAsync();

        Func<Task> act = () => new UpdateAiGeneratorHandler(_db)
            .Handle(new UpdateAiGeneratorCommand(other.Id, new UpdateAiGeneratorRequest("Other", false, 1000)), default);
        await act.Should().ThrowAsync<BusinessRuleViolationException>();
    }

    [Fact]
    public async Task PublicList_ExcludesInactive_InOrder()
    {
        _db.AiGenerators.AddRange(new AiGenerator("B", "b", 20), new AiGenerator("A", "a", 10), new AiGenerator("Gone", "gone", 5, false));
        await _db.SaveChangesAsync();

        List<AiGeneratorResponse> list = await new GetAiGeneratorsHandler(_db).Handle(new GetAiGeneratorsQuery(), default);
        list.Select(g => g.Name).Should().Equal("A", "B");
    }

    [Fact]
    public async Task NewWording_GetsTheNextVersion_AndIsNotAPlaceholder()
    {
        _db.AttestationWordings.Add(new AttestationWording(0, AttestationWording.PlaceholderText, true, DateTime.UtcNow));
        await _db.SaveChangesAsync();

        AttestationWordingResponse w = await new CreateAttestationWordingHandler(_db, TimeProvider.System)
            .Handle(new CreateAttestationWordingCommand(new CreateAttestationWordingRequest("Final text")), default);

        w.Version.Should().Be(1);
        w.IsPlaceholder.Should().BeFalse();
    }
}
