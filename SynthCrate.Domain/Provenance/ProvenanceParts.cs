namespace SynthCrate.Domain.Provenance;

/// <summary>
/// How one part of a track was made, and the tool used for it when that differs from the main generator (D31, PV1).
/// A tool name is allowed only for the AI origins.
/// </summary>
public readonly record struct PartDeclaration(PartOrigin Origin, string? ToolName = null)
{
    public bool IsAi => Origin is PartOrigin.AiGenerated or PartOrigin.AiAssisted;
}

/// <summary>
/// The five parts of a track's provenance (D31, PV1): composition, lyrics, vocals, instrumentation and
/// post-production, each with its origin. Derives the v1 fields (PV3) so their readers keep working.
/// </summary>
public sealed record ProvenanceParts(
    PartDeclaration Composition,
    PartDeclaration Lyrics,
    PartDeclaration Vocals,
    PartDeclaration Instrumentation,
    PartDeclaration PostProduction)
{
    /// <summary>The parts in a fixed order, the order forms and responses use.</summary>
    public IReadOnlyList<(ProvenancePart Part, PartDeclaration Declaration)> All =>
    [
        (ProvenancePart.Composition, Composition),
        (ProvenancePart.Lyrics, Lyrics),
        (ProvenancePart.Vocals, Vocals),
        (ProvenancePart.Instrumentation, Instrumentation),
        (ProvenancePart.PostProduction, PostProduction),
    ];

    /// <summary>Builds the parts from one declaration per part; every part must be present exactly once.</summary>
    public static ProvenanceParts From(IReadOnlyDictionary<ProvenancePart, PartDeclaration> parts) =>
        new(parts[ProvenancePart.Composition], parts[ProvenancePart.Lyrics], parts[ProvenancePart.Vocals],
            parts[ProvenancePart.Instrumentation], parts[ProvenancePart.PostProduction]);

    /// <summary>
    /// The v1 declaration as parts: the same mapping the AddProvenanceParts migration applies to existing rows (PV6).
    /// Deriving the v1 fields back from the result gives the same vocals mode and editing flags (PV3).
    /// </summary>
    public static ProvenanceParts FromV1(VocalsMode vocals, HumanEditing editing) => new(
        Composition: new(editing.HasFlag(HumanEditing.Arranged) ? PartOrigin.AiAssisted : PartOrigin.AiGenerated),
        Lyrics: new(vocals == VocalsMode.Instrumental ? PartOrigin.NotApplicable : PartOrigin.AiGenerated),
        Vocals: new(vocals switch
        {
            VocalsMode.Instrumental => PartOrigin.NotApplicable,
            VocalsMode.HumanVocals => PartOrigin.Human,
            VocalsMode.MixedVocals => PartOrigin.AiAssisted,
            _ => PartOrigin.AiGenerated,
        }),
        Instrumentation: new(PartOrigin.AiGenerated),
        PostProduction: new(editing.HasFlag(HumanEditing.Edited) ? PartOrigin.Human : PartOrigin.AiGenerated));

    /// <summary>PV3: the vocals mode readers of v1 expect, from the Vocals part.</summary>
    public VocalsMode DerivedVocalsMode => Vocals.Origin switch
    {
        PartOrigin.NotApplicable => VocalsMode.Instrumental,
        PartOrigin.Human => VocalsMode.HumanVocals,
        PartOrigin.AiAssisted => VocalsMode.MixedVocals,
        _ => VocalsMode.SyntheticVocals,
    };

    /// <summary>
    /// PV3: Edited when a person did (or helped with) the post-production, Arranged when a person did (or helped with)
    /// the composition.
    /// </summary>
    public HumanEditing DerivedHumanEditing =>
        (PostProduction.Origin is PartOrigin.Human or PartOrigin.AiAssisted ? HumanEditing.Edited : HumanEditing.None)
        | (Composition.Origin is PartOrigin.Human or PartOrigin.AiAssisted ? HumanEditing.Arranged : HumanEditing.None);

    /// <summary>The same parts with tool names trimmed, and blank names dropped.</summary>
    public ProvenanceParts Normalized() => new(
        Clean(Composition), Clean(Lyrics), Clean(Vocals), Clean(Instrumentation), Clean(PostProduction));

    private static PartDeclaration Clean(PartDeclaration d) =>
        d with { ToolName = string.IsNullOrWhiteSpace(d.ToolName) ? null : d.ToolName.Trim() };
}

/// <summary>
/// The rules a declaration of parts must meet (D31, PV2). The entity and the request validator both use
/// <see cref="Problems"/>, so a creator sees the same message from either.
/// </summary>
public static class ProvenanceRules
{
    public const int ToolNameMaxLength = 100;
    public const int GeneratorPlanMaxLength = 64;

    public const string CompositionRequiredMessage =
        "Every track has a composition: choose how the melody, chords and structure were made.";
    public const string LyricsNeedVocalsMessage =
        "A track with lyrics has vocals: set Vocals, or set Lyrics to \"None in this track\".";
    public const string InstrumentsOrVocalsMessage =
        "A track has instruments, vocals or both: they can't both be \"None in this track\".";
    public const string ToolNameOnlyForAiMessage =
        "Only a part made by AI, or with AI, can name a different tool.";
    public const string GeneratorPlanRequiredMessage =
        "Enter the plan you had when you made it, for example Free or Pro, or \"unknown\".";
    public const string DownloadChannelRequiredMessage = "Choose where you downloaded the track.";

    /// <summary>Every rule the parts break, in a stable order; empty when the declaration is valid.</summary>
    public static IReadOnlyList<string> Problems(ProvenanceParts parts)
    {
        List<string> problems = [];
        if (parts.Composition.Origin == PartOrigin.NotApplicable)
            problems.Add(CompositionRequiredMessage);
        if (parts.Lyrics.Origin != PartOrigin.NotApplicable && parts.Vocals.Origin == PartOrigin.NotApplicable)
            problems.Add(LyricsNeedVocalsMessage);
        if (parts.Instrumentation.Origin == PartOrigin.NotApplicable && parts.Vocals.Origin == PartOrigin.NotApplicable)
            problems.Add(InstrumentsOrVocalsMessage);
        if (parts.All.Any(p => !p.Declaration.IsAi && !string.IsNullOrWhiteSpace(p.Declaration.ToolName)))
            problems.Add(ToolNameOnlyForAiMessage);
        return problems;
    }
}
