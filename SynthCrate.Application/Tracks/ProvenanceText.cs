using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Provenance;

namespace SynthCrate.Application.Tracks;

/// <summary>
/// Maps provenance rows to responses and writes the plain-language sentence shown on public pages and used as the
/// JSON-LD <c>description</c> (risk-areas P2.5, P6.3). The sentence states only what the creator declared, and, since
/// D31, the AS1 label that follows from it.
/// </summary>
public static class ProvenanceText
{
    public static IReadOnlyList<string> EditingNames(HumanEditing editing) =>
        Enum.GetValues<HumanEditing>()
            .Where(f => f != HumanEditing.None && editing.HasFlag(f))
            .Select(f => f.ToString())
            .ToList();

    public static string GeneratorLabel(TrackProvenance p, string generatorName) =>
        p.OtherGeneratorName ?? generatorName;

    public static string Summary(TrackProvenance p, string generatorName)
    {
        string vocals = p.VocalsMode switch
        {
            VocalsMode.Instrumental => "Instrumental.",
            VocalsMode.SyntheticVocals => "AI-generated vocals.",
            VocalsMode.HumanVocals => "Human vocals.",
            VocalsMode.MixedVocals => "A mix of human and AI-generated vocals.",
            _ => string.Empty,
        };
        string editing = p.HumanEditing switch
        {
            HumanEditing.None => "Not edited or arranged by a person.",
            HumanEditing.Edited => "Edited by a person.",
            HumanEditing.Arranged => "Arranged by a person.",
            _ => "Edited and arranged by a person.",
        };
        string label = p.AiClassification switch
        {
            AiClassification.FullyAi => " Fully AI.",
            AiClassification.AiAssisted => " AI-assisted.",
            _ => string.Empty,
        };
        return $"Made with AI: {GeneratorLabel(p, generatorName)} ({p.GeneratorVersion}).{label} {vocals} {editing}";
    }

    public static IReadOnlyList<ProvenancePartResponse> PartResponses(TrackProvenance p) =>
        p.Parts.All.Select(x => new ProvenancePartResponse(x.Part.ToString(), x.Declaration.Origin.ToString(), x.Declaration.ToolName))
            .ToList();

    public static TrackProvenanceResponse ToResponse(TrackProvenance p, string generatorName) =>
        new(p.GeneratorId, generatorName, p.GeneratorVersion, p.OtherGeneratorName, p.VocalsMode.ToString(),
            EditingNames(p.HumanEditing), p.DisclosureText, p.AttestationVersion, p.AttestedAt, p.IsComplete,
            PartResponses(p), p.AiClassification?.ToString(), p.GeneratorPlan, p.DownloadChannel?.ToString());

    public static PublicProvenanceResponse ToPublic(TrackProvenance p, string generatorName) =>
        new(GeneratorLabel(p, generatorName), p.GeneratorVersion, p.VocalsMode.ToString(),
            EditingNames(p.HumanEditing), p.DisclosureText, Summary(p, generatorName),
            PartResponses(p), p.AiClassification?.ToString());

    public static AttestationWordingResponse ToResponse(AttestationWording w) =>
        new(w.Version, w.Text, w.IsPlaceholder, w.EffectiveFrom);
}
