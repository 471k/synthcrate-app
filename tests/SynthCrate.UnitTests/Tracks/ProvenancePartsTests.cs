using System.Reflection;
using FluentAssertions;
using FluentValidation.Results;
using SynthCrate.Application.Tracks.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Provenance;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Tracks;

/// <summary>
/// Provenance v2 (D31): the per-part rules (PV2) in the entity and the validator with the same messages, the derived
/// v1 fields (PV3), the generator plan and download channel (PV5), and the history snapshot.
/// </summary>
public class ProvenancePartsTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);

    private static ProvenanceParts Parts(
        PartOrigin composition = PartOrigin.AiGenerated,
        PartOrigin lyrics = PartOrigin.AiGenerated,
        PartOrigin vocals = PartOrigin.AiGenerated,
        PartOrigin instrumentation = PartOrigin.AiGenerated,
        PartOrigin postProduction = PartOrigin.AiGenerated) =>
        new(new(composition), new(lyrics), new(vocals), new(instrumentation), new(postProduction));

    private static TrackProvenance Declared(ProvenanceParts parts)
    {
        TrackProvenance p = new(Guid.NewGuid(), Now);
        p.Declare(ProvenanceDomainTests.Details(Guid.NewGuid(), parts: parts), Now);
        return p;
    }

    private static SaveTrackProvenanceCommand Command(IReadOnlyList<ProvenancePartRequest> parts) =>
        new(Guid.NewGuid(), new SaveTrackProvenanceRequest(Guid.NewGuid(), "v5", null, parts, "Pro", "GeneratorApp", null, 0, true));

    private static IReadOnlyList<ProvenancePartRequest> Requests(ProvenanceParts parts) =>
        parts.All.Select(p => new ProvenancePartRequest(p.Part.ToString(), p.Declaration.Origin.ToString(), p.Declaration.ToolName)).ToList();

    public static TheoryData<ProvenanceParts, string> BrokenRules => new()
    {
        { Parts(composition: PartOrigin.NotApplicable), ProvenanceRules.CompositionRequiredMessage },
        { Parts(vocals: PartOrigin.NotApplicable), ProvenanceRules.LyricsNeedVocalsMessage },
        { Parts(lyrics: PartOrigin.NotApplicable, vocals: PartOrigin.NotApplicable, instrumentation: PartOrigin.NotApplicable),
            ProvenanceRules.InstrumentsOrVocalsMessage },
        { Parts(vocals: PartOrigin.Human) with { Vocals = new PartDeclaration(PartOrigin.Human, "Some tool") },
            ProvenanceRules.ToolNameOnlyForAiMessage },
        { Parts() with { Lyrics = new PartDeclaration(PartOrigin.NotApplicable, "Some tool"), Vocals = new PartDeclaration(PartOrigin.AiGenerated) },
            ProvenanceRules.ToolNameOnlyForAiMessage },
    };

    [Theory]
    [MemberData(nameof(BrokenRules))]
    public void EachRule_IsRefusedByTheEntity_AndTheValidator_WithTheSameMessage(ProvenanceParts parts, string message)
    {
        TrackProvenance p = new(Guid.NewGuid(), Now);
        p.Invoking(x => x.Declare(ProvenanceDomainTests.Details(Guid.NewGuid(), parts: parts), Now))
            .Should().Throw<BusinessRuleViolationException>().WithMessage(message);

        ValidationResult result = new SaveTrackProvenanceValidator().ShouldFailOn(Command(Requests(parts)), "Request.Parts");
        result.Errors.Select(e => e.ErrorMessage).Should().Contain(message);
    }

    [Fact]
    public void AValidDeclaration_PassesTheEntityAndTheValidator()
    {
        ProvenanceParts parts = Parts(lyrics: PartOrigin.Human, vocals: PartOrigin.AiGenerated, postProduction: PartOrigin.Human);
        Declared(parts).Parts.Should().Be(parts);
        new SaveTrackProvenanceValidator().ShouldBeValid(Command(Requests(parts)));
    }

    [Fact]
    public void AnInstrumental_WithNoLyricsOrVocals_IsValid()
    {
        TrackProvenance p = Declared(Parts(lyrics: PartOrigin.NotApplicable, vocals: PartOrigin.NotApplicable));
        p.VocalsMode.Should().Be(VocalsMode.Instrumental);
    }

    [Fact]
    public void AnAcapella_WithNoInstruments_IsValid()
    {
        Declared(Parts(instrumentation: PartOrigin.NotApplicable)).InstrumentationOrigin.Should().Be(PartOrigin.NotApplicable);
    }

    [Theory]
    [InlineData(PartOrigin.NotApplicable, VocalsMode.Instrumental)]
    [InlineData(PartOrigin.AiGenerated, VocalsMode.SyntheticVocals)]
    [InlineData(PartOrigin.Human, VocalsMode.HumanVocals)]
    [InlineData(PartOrigin.AiAssisted, VocalsMode.MixedVocals)]
    public void VocalsMode_IsDerivedFromTheVocalsPart(PartOrigin vocals, VocalsMode expected)
    {
        PartOrigin lyrics = vocals == PartOrigin.NotApplicable ? PartOrigin.NotApplicable : PartOrigin.AiGenerated;
        Declared(Parts(lyrics: lyrics, vocals: vocals)).VocalsMode.Should().Be(expected);
    }

    [Theory]
    [InlineData(PartOrigin.AiGenerated, PartOrigin.AiGenerated, HumanEditing.None)]
    [InlineData(PartOrigin.AiGenerated, PartOrigin.NotApplicable, HumanEditing.None)]
    [InlineData(PartOrigin.AiGenerated, PartOrigin.Human, HumanEditing.Edited)]
    [InlineData(PartOrigin.AiGenerated, PartOrigin.AiAssisted, HumanEditing.Edited)]
    [InlineData(PartOrigin.Human, PartOrigin.AiGenerated, HumanEditing.Arranged)]
    [InlineData(PartOrigin.AiAssisted, PartOrigin.AiGenerated, HumanEditing.Arranged)]
    [InlineData(PartOrigin.AiAssisted, PartOrigin.Human, HumanEditing.Edited | HumanEditing.Arranged)]
    public void HumanEditing_IsDerivedFromCompositionAndPostProduction(PartOrigin composition, PartOrigin postProduction, HumanEditing expected)
    {
        Declared(Parts(composition: composition, postProduction: postProduction)).HumanEditing.Should().Be(expected);
    }

    [Fact]
    public void TheV1Mapping_DerivesBackToTheSameV1Fields_ForEveryCombination()
    {
        foreach (VocalsMode vocals in Enum.GetValues<VocalsMode>())
            foreach (HumanEditing editing in new[] { HumanEditing.None, HumanEditing.Edited, HumanEditing.Arranged, HumanEditing.Edited | HumanEditing.Arranged })
            {
                ProvenanceParts parts = ProvenanceParts.FromV1(vocals, editing);
                ProvenanceRules.Problems(parts).Should().BeEmpty();
                parts.DerivedVocalsMode.Should().Be(vocals);
                parts.DerivedHumanEditing.Should().Be(editing);
            }
    }

    [Fact]
    public void ToolNames_AreTrimmed_AndBlankOnesDropped()
    {
        TrackProvenance p = Declared(Parts() with
        {
            Vocals = new PartDeclaration(PartOrigin.AiGenerated, "  ACE Studio "),
            Instrumentation = new PartDeclaration(PartOrigin.AiAssisted, "   "),
        });
        p.VocalsToolName.Should().Be("ACE Studio");
        p.InstrumentationToolName.Should().BeNull();
    }

    [Fact]
    public void AToolNameLongerThanTheColumn_IsRefusedByTheValidator()
    {
        List<ProvenancePartRequest> parts = Requests(Parts()).ToList();
        parts[2] = parts[2] with { ToolName = new string('x', ProvenanceRules.ToolNameMaxLength + 1) };
        new SaveTrackProvenanceValidator().ShouldFailOn(Command(parts), "Request.Parts[2].ToolName");
    }

    [Fact]
    public void APartTwice_OrAnUnknownPart_IsRefusedByTheValidator()
    {
        List<ProvenancePartRequest> twice = Requests(Parts()).ToList();
        twice[4] = twice[4] with { Part = "Composition" };
        new SaveTrackProvenanceValidator().ShouldFailOn(Command(twice), "Request.Parts")
            .Errors.Select(e => e.ErrorMessage).Should().Equal(ProvenanceParsing.EachPartOnceMessage);

        List<ProvenancePartRequest> unknown = Requests(Parts()).ToList();
        unknown[4] = unknown[4] with { Part = "Mastering" };
        new SaveTrackProvenanceValidator().ShouldFailOn(Command(unknown), "Request.Parts");
    }

    [Fact]
    public void PlanAndChannel_AreRequired_AndStored()
    {
        TrackProvenance p = new(Guid.NewGuid(), Now);
        ProvenanceDetails details = ProvenanceDomainTests.Details(Guid.NewGuid());
        p.Invoking(x => x.Declare(details with { GeneratorPlan = "  " }, Now))
            .Should().Throw<BusinessRuleViolationException>().WithMessage(ProvenanceRules.GeneratorPlanRequiredMessage);
        p.Invoking(x => x.Declare(details with { DownloadChannel = (DownloadChannel)42 }, Now))
            .Should().Throw<BusinessRuleViolationException>().WithMessage(ProvenanceRules.DownloadChannelRequiredMessage);

        p.Declare(details with { GeneratorPlan = " unknown ", DownloadChannel = DownloadChannel.ThirdPartyTool }, Now);
        p.GeneratorPlan.Should().Be("unknown");
        p.DownloadChannel.Should().Be(DownloadChannel.ThirdPartyTool);
    }

    [Fact]
    public void Snapshot_CopiesEveryDeclaredField()
    {
        TrackProvenance p = Declared(Parts(composition: PartOrigin.AiAssisted, lyrics: PartOrigin.Human,
            vocals: PartOrigin.AiAssisted, postProduction: PartOrigin.Human) with
        {
            Instrumentation = new PartDeclaration(PartOrigin.AiGenerated, "Stem tool"),
        });
        p.Attest(0, Guid.NewGuid(), Now);

        TrackProvenanceHistory h = p.Snapshot(Now);

        string[] notCopied = [nameof(TrackProvenanceHistory.Id), nameof(TrackProvenanceHistory.RecordedAt)];
        PropertyInfo[] copied = typeof(TrackProvenanceHistory).GetProperties().Where(x => !notCopied.Contains(x.Name)).ToArray();
        copied.Select(x => x.Name).Should().Contain(
        [
            nameof(TrackProvenance.GeneratorPlan), nameof(TrackProvenance.DownloadChannel),
            nameof(TrackProvenance.CompositionOrigin), nameof(TrackProvenance.LyricsOrigin), nameof(TrackProvenance.VocalsOrigin),
            nameof(TrackProvenance.InstrumentationOrigin), nameof(TrackProvenance.PostProductionOrigin),
            nameof(TrackProvenance.InstrumentationToolName),
        ]);
        foreach (PropertyInfo prop in copied)
            prop.GetValue(h).Should().Be(typeof(TrackProvenance).GetProperty(prop.Name)!.GetValue(p), prop.Name);
    }
}
