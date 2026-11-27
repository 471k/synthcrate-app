namespace SynthCrate.Contracts.Requests;

/// <summary>
/// A track's AI provenance as its creator declares it (risk-areas P2.3). Enum fields are their names:
/// <c>VocalsMode</c> is Instrumental|SyntheticVocals|HumanVocals|MixedVocals; <c>HumanEditing</c> is a list of
/// Edited|Arranged (empty means none). <c>AttestationVersion</c> must be the current wording's version, and
/// <c>Attested</c> must be true.
/// </summary>
public record SaveTrackProvenanceRequest(
    Guid GeneratorId,
    string GeneratorVersion,
    string? OtherGeneratorName,
    string VocalsMode,
    IReadOnlyList<string> HumanEditing,
    string? DisclosureText,
    int AttestationVersion,
    bool Attested);

/// <summary>Admin: a new AI generator (risk-areas P2.3).</summary>
public record CreateAiGeneratorRequest(string Name, int SortOrder);

/// <summary>Admin: rename, reorder or (de)activate a generator.</summary>
public record UpdateAiGeneratorRequest(string Name, bool IsActive, int SortOrder);

/// <summary>Admin: a new attestation wording version; it becomes the current one.</summary>
public record CreateAttestationWordingRequest(string Text);
