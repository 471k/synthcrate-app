using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Provenance;

namespace SynthCrate.Application.Tracks;

/// <summary>
/// Maps provenance rows to responses and writes the plain-language sentence shown on public pages and used as the
/// JSON-LD <c>description</c> (risk-areas P2.5, P6.3). The sentence states only what the creator declared.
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
        return $"Made with AI: {GeneratorLabel(p, generatorName)} ({p.GeneratorVersion}). {vocals} {editing}";
    }

    public static TrackProvenanceResponse ToResponse(TrackProvenance p, string generatorName) =>
        new(p.GeneratorId, generatorName, p.GeneratorVersion, p.OtherGeneratorName, p.VocalsMode.ToString(),
            EditingNames(p.HumanEditing), p.DisclosureText, p.AttestationVersion, p.AttestedAt, p.IsComplete);

    public static PublicProvenanceResponse ToPublic(TrackProvenance p, string generatorName) =>
        new(GeneratorLabel(p, generatorName), p.GeneratorVersion, p.VocalsMode.ToString(),
            EditingNames(p.HumanEditing), p.DisclosureText, Summary(p, generatorName));

    public static AttestationWordingResponse ToResponse(AttestationWording w) =>
        new(w.Version, w.Text, w.IsPlaceholder, w.EffectiveFrom);
}
