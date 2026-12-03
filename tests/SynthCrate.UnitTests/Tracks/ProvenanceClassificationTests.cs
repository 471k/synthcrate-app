using FluentAssertions;
using SynthCrate.Application.Tracks.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Provenance;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Tracks;

/// <summary>
/// D31 P2: the Fully AI / AI-assisted label (AS1, PV4) and the AI-only rule (PD38, PV2) on save and at publish.
/// </summary>
public class ProvenanceClassificationTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);

    private static ProvenanceParts Parts(PartOrigin composition, PartOrigin lyrics, PartOrigin vocals,
        PartOrigin instrumentation, PartOrigin postProduction) =>
        new(new(composition), new(lyrics), new(vocals), new(instrumentation), new(postProduction));

    /// <summary>AS1 restated independently of the code under test.</summary>
    private static AiClassification Expected(PartOrigin composition, PartOrigin vocals, PartOrigin instrumentation)
    {
        bool aiOrAbsent(PartOrigin o) => o is PartOrigin.AiGenerated or PartOrigin.NotApplicable;
        return composition == PartOrigin.AiGenerated && aiOrAbsent(instrumentation) && aiOrAbsent(vocals)
            ? AiClassification.FullyAi
            : AiClassification.AiAssisted;
    }

    [Fact]
    public void Classify_FollowsAs1_ForEveryCombinationOfTheThreeCoreParts_WhateverLyricsAndPostProductionSay()
    {
        PartOrigin[] origins = Enum.GetValues<PartOrigin>();
        int checkedCount = 0;
        foreach (PartOrigin composition in origins)
            foreach (PartOrigin vocals in origins)
                foreach (PartOrigin instrumentation in origins)
                    foreach (PartOrigin lyrics in origins)
                        foreach (PartOrigin postProduction in origins)
                        {
                            ProvenanceClassification.Classify(Parts(composition, lyrics, vocals, instrumentation, postProduction))
                                .Should().Be(Expected(composition, vocals, instrumentation),
                                    $"composition {composition}, vocals {vocals}, instruments {instrumentation}, lyrics {lyrics}, post {postProduction}");
                            checkedCount++;
                        }
        checkedCount.Should().Be(1024);
    }

    [Theory]
    // The flagged reading (PV4): human-written lyrics sung by AI stay Fully AI.
    [InlineData(PartOrigin.AiGenerated, PartOrigin.Human, PartOrigin.AiGenerated, PartOrigin.AiGenerated, PartOrigin.AiGenerated, AiClassification.FullyAi)]
    // Human mixing and mastering doesn't change the label.
    [InlineData(PartOrigin.AiGenerated, PartOrigin.AiGenerated, PartOrigin.AiGenerated, PartOrigin.AiGenerated, PartOrigin.Human, AiClassification.FullyAi)]
    // An AI instrumental.
    [InlineData(PartOrigin.AiGenerated, PartOrigin.NotApplicable, PartOrigin.NotApplicable, PartOrigin.AiGenerated, PartOrigin.AiGenerated, AiClassification.FullyAi)]
    // Human vocals over AI music.
    [InlineData(PartOrigin.AiGenerated, PartOrigin.AiGenerated, PartOrigin.Human, PartOrigin.AiGenerated, PartOrigin.AiGenerated, AiClassification.AiAssisted)]
    // A person and AI composed together.
    [InlineData(PartOrigin.AiAssisted, PartOrigin.AiGenerated, PartOrigin.AiGenerated, PartOrigin.AiGenerated, PartOrigin.AiGenerated, AiClassification.AiAssisted)]
    // A person played the instruments.
    [InlineData(PartOrigin.AiGenerated, PartOrigin.NotApplicable, PartOrigin.NotApplicable, PartOrigin.Human, PartOrigin.AiGenerated, AiClassification.AiAssisted)]
    public void NamedCases(PartOrigin composition, PartOrigin lyrics, PartOrigin vocals, PartOrigin instrumentation,
        PartOrigin postProduction, AiClassification expected)
    {
        TrackProvenance p = new(Guid.NewGuid(), Now);
        p.Declare(ProvenanceDomainTests.Details(Guid.NewGuid(), parts: Parts(composition, lyrics, vocals, instrumentation, postProduction)), Now);
        p.AiClassification.Should().Be(expected, "every declaration sets the label");
    }

    [Fact]
    public void ADeclarationWithNoAiGeneratedPart_IsRefused_ByTheEntityAndTheValidator()
    {
        ProvenanceParts assistedOnly = Parts(PartOrigin.AiAssisted, PartOrigin.Human, PartOrigin.Human, PartOrigin.AiAssisted, PartOrigin.Human);

        TrackProvenance p = new(Guid.NewGuid(), Now);
        p.Invoking(x => x.Declare(ProvenanceDomainTests.Details(Guid.NewGuid(), parts: assistedOnly), Now))
            .Should().Throw<BusinessRuleViolationException>().WithMessage(ProvenanceRules.AiOnlyMessage);

        List<ProvenancePartRequest> parts = assistedOnly.All
            .Select(x => new ProvenancePartRequest(x.Part.ToString(), x.Declaration.Origin.ToString(), null)).ToList();
        SaveTrackProvenanceCommand command = new(Guid.NewGuid(),
            new SaveTrackProvenanceRequest(Guid.NewGuid(), "v5", null, parts, "Pro", "GeneratorWebsite", null, 0, true));
        new SaveTrackProvenanceValidator().ShouldFailOn(command, "Request.Parts")
            .Errors.Select(e => e.ErrorMessage).Should().Contain(ProvenanceRules.AiOnlyMessage);
    }

    [Fact]
    public void Publish_IsRefused_WhenTheSavedProvenanceHasNoAiGeneratedPart()
    {
        Track track = new(Guid.NewGuid(), Guid.NewGuid(), "T", "t", null);
        track.BeginProcessing(Now);
        track.MarkProcessed(Now);
        track.WithAttestedProvenance(Now);
        // A row saved before PD38 could hold such parts; set them past the entity's own check.
        TrackProvenance p = track.Provenance!;
        foreach (ProvenancePart part in Enum.GetValues<ProvenancePart>())
            typeof(TrackProvenance).GetProperty($"{part}Origin")!.SetValue(p, PartOrigin.AiAssisted);

        track.Invoking(t => t.Publish(Now, ProvenanceFakes.KnownVersions))
            .Should().Throw<BusinessRuleViolationException>().WithMessage(ProvenanceRules.AiOnlyMessage);
    }
}
