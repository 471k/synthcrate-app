namespace SynthCrate.Contracts.Responses;

/// <summary>An AI generator a creator can choose (public list: active ones only).</summary>
public record AiGeneratorResponse(Guid Id, string Name, string Slug, bool IsOther);

/// <summary>Admin view of a generator, including inactive ones.</summary>
public record AdminAiGeneratorResponse(Guid Id, string Name, string Slug, bool IsActive, int SortOrder, bool IsOther);

/// <summary>One attestation wording version. <c>IsPlaceholder</c> means Legal has not provided the text yet.</summary>
public record AttestationWordingResponse(int Version, string Text, bool IsPlaceholder, DateTime EffectiveFrom);

/// <summary>The declared provenance of a track (enum values as names).</summary>
public record TrackProvenanceResponse(
    Guid GeneratorId,
    string GeneratorName,
    string GeneratorVersion,
    string? OtherGeneratorName,
    string VocalsMode,
    IReadOnlyList<string> HumanEditing,
    string? DisclosureText,
    int AttestationVersion,
    DateTime? AttestedAt,
    bool IsComplete);

/// <summary>
/// What the creator's provenance form needs: the saved provenance (null before the first save), the wording to
/// accept now, and whether the saved attestation is at that version.
/// </summary>
public record CreatorTrackProvenanceResponse(
    Guid TrackId,
    TrackProvenanceResponse? Provenance,
    AttestationWordingResponse CurrentAttestation,
    bool AttestationIsCurrent);

/// <summary>A publicly visible track (risk-areas P2.3), with its provenance shown to everyone.</summary>
public record PublicTrackResponse(
    Guid Id,
    string Title,
    string Slug,
    string CreatorName,
    string? CreatorSlug,
    string ReleaseTitle,
    string ReleaseSlug,
    string? GenreName,
    int? DurationMs,
    DateTime? PublishedAt,
    PublicProvenanceResponse? Provenance,
    PublicAiDetectionResponse AiDetection,
    string? CoverUrl = null);

/// <summary>Provenance as listeners see it: no attestation details beyond the fact it was given.</summary>
public record PublicProvenanceResponse(
    string GeneratorName,
    string GeneratorVersion,
    string VocalsMode,
    IReadOnlyList<string> HumanEditing,
    string? DisclosureText,
    string Summary);
