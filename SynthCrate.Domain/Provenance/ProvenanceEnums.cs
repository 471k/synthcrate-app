namespace SynthCrate.Domain.Provenance;

/// <summary>How the vocals on a track were made (risk-areas P2.1).</summary>
public enum VocalsMode
{
    Instrumental,
    SyntheticVocals,
    HumanVocals,
    MixedVocals,
}

/// <summary>What a person did to the generated audio (risk-areas P2.1). Flags: a track can be edited and arranged.</summary>
[Flags]
public enum HumanEditing
{
    None = 0,
    Edited = 1,
    Arranged = 2,
}

/// <summary>
/// "Fully AI" against "AI-assisted". The column exists and is nullable; this run never computes it (decision F15,
/// design choice D11d).
/// </summary>
public enum AiClassification
{
    FullyAi,
    AiAssisted,
}
