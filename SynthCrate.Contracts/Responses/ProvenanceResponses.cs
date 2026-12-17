namespace SynthCrate.Contracts.Responses;

/// <summary>An AI generator a creator can choose (public list: active ones only).</summary>
public record AiGeneratorResponse(Guid Id, string Name, string Slug, bool IsOther);

/// <summary>Admin view of a generator, including inactive ones.</summary>
public record AdminAiGeneratorResponse(Guid Id, string Name, string Slug, bool IsActive, int SortOrder, bool IsOther);

/// <summary>One attestation wording version. <c>IsPlaceholder</c> means Legal has not provided the text yet.</summary>
public record AttestationWordingResponse(int Version, string Text, bool IsPlaceholder, DateTime EffectiveFrom);

/// <summary>How one part of a track was made (D31, PV7): Part, Origin (enum names) and an optional other tool.</summary>
public record ProvenancePartResponse(string Part, string Origin, string? ToolName);

/// <summary>
/// The declared provenance of a track, for its creator (enum values as names). <c>VocalsMode</c> and
/// <c>HumanEditing</c> are derived from <c>Parts</c> (D31, PV3). <c>Classification</c> is "FullyAi", "AiAssisted" or
/// null; <c>GeneratorPlan</c> and <c>DownloadChannel</c> (AS3) are null on rows declared before D31 and are never
/// public.
/// </summary>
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
    bool IsComplete,
    IReadOnlyList<ProvenancePartResponse> Parts,
    string? Classification,
    string? GeneratorPlan,
    string? DownloadChannel);

/// <summary>
/// What the creator's provenance form needs: the saved provenance (null before the first save), the wording to
/// accept now, and whether the saved attestation is at that version.
/// </summary>
public record CreatorTrackProvenanceResponse(
    Guid TrackId,
    TrackProvenanceResponse? Provenance,
    AttestationWordingResponse CurrentAttestation,
    bool AttestationIsCurrent);

/// <summary>
/// A publicly visible track (risk-areas P2.3), with its provenance shown to everyone. <c>GenreName</c> is the track's
/// family and <c>SubGenreName</c> its sub-genre when it has one (D50): the page shows "House › Deep House".
/// </summary>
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
    string? CoverUrl = null,
    string? SubGenreName = null,
    bool HasPreview = false); // D60 (PD149): the track page's play button, as on ChartTrackResponse

/// <summary>
/// Provenance as listeners see it: no attestation details beyond the fact it was given, and no generator plan or
/// download channel (D31, PV7). <c>Parts</c> and <c>Classification</c> ("FullyAi" / "AiAssisted" / null) since D31.
/// </summary>
public record PublicProvenanceResponse(
    string GeneratorName,
    string GeneratorVersion,
    string VocalsMode,
    IReadOnlyList<string> HumanEditing,
    string? DisclosureText,
    string Summary,
    IReadOnlyList<ProvenancePartResponse> Parts,
    string? Classification);
