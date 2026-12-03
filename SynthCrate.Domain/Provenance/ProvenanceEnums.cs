namespace SynthCrate.Domain.Provenance;

/// <summary>
/// How the vocals on a track were made (risk-areas P2.1). Since provenance v2 (D31, PV3) it is derived from the Vocals
/// part by <see cref="TrackProvenance.Declare"/>, never set by a request; readers (Discover's vocals filter, the row
/// payload, AI-detection flags) keep reading it unchanged.
/// </summary>
public enum VocalsMode
{
    Instrumental,
    SyntheticVocals,
    HumanVocals,
    MixedVocals,
}

/// <summary>
/// What a person did to the generated audio (risk-areas P2.1). Flags: a track can be edited and arranged. Since
/// provenance v2 (D31, PV3) it is derived: Edited from the PostProduction part, Arranged from the Composition part.
/// </summary>
[Flags]
public enum HumanEditing
{
    None = 0,
    Edited = 1,
    Arranged = 2,
}

/// <summary>
/// "Fully AI" against "AI-assisted" (decision AS1, 2026-12-03). Computed by <see cref="ProvenanceClassification"/> on
/// every declaration since provenance v2 (D31, PV4); a filter facet, not a quality badge.
/// </summary>
public enum AiClassification
{
    FullyAi,
    AiAssisted,
}

/// <summary>
/// The five areas of a track a creator declares separately (D31, PV1), as distributors and DDEX ERN 4.3.2 describe AI
/// involvement per contribution area.
/// </summary>
public enum ProvenancePart
{
    Composition,
    Lyrics,
    Vocals,
    Instrumentation,
    PostProduction,
}

/// <summary>How one part of a track was made (D31, PV1).</summary>
public enum PartOrigin
{
    AiGenerated,
    AiAssisted,
    Human,
    NotApplicable,
}

/// <summary>Where the creator downloaded the track from the generator (decision AS3; recorded, not enforced).</summary>
public enum DownloadChannel
{
    GeneratorWebsite,
    GeneratorApp,
    GeneratorApi,
    ThirdPartyTool,
    Other,
}
