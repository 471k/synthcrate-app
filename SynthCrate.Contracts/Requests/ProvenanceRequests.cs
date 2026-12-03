namespace SynthCrate.Contracts.Requests;

/// <summary>
/// A track's AI provenance as its creator declares it (risk-areas P2.3; per part since provenance v2, D31 PV7). Enum
/// fields are their names. <c>Parts</c> holds exactly the five parts, each once: <c>Part</c> is
/// Composition|Lyrics|Vocals|Instrumentation|PostProduction, <c>Origin</c> is
/// AiGenerated|AiAssisted|Human|NotApplicable, and <c>ToolName</c> (optional) names a tool other than the main
/// generator, for AI origins only. <c>GeneratorPlan</c> is the plan the creator had ("unknown" is accepted);
/// <c>DownloadChannel</c> is GeneratorWebsite|GeneratorApp|GeneratorApi|ThirdPartyTool|Other (AS3).
/// The vocals mode and editing flags of v1 are derived from the parts, never sent.
/// <c>AttestationVersion</c> must be the current wording's version, and <c>Attested</c> must be true.
/// </summary>
public record SaveTrackProvenanceRequest(
    Guid GeneratorId,
    string GeneratorVersion,
    string? OtherGeneratorName,
    IReadOnlyList<ProvenancePartRequest> Parts,
    string GeneratorPlan,
    string DownloadChannel,
    string? DisclosureText,
    int AttestationVersion,
    bool Attested);

/// <summary>How one part of a track was made (D31, PV7).</summary>
public record ProvenancePartRequest(string Part, string Origin, string? ToolName);

/// <summary>Admin: a new AI generator (risk-areas P2.3).</summary>
public record CreateAiGeneratorRequest(string Name, int SortOrder);

/// <summary>Admin: rename, reorder or (de)activate a generator.</summary>
public record UpdateAiGeneratorRequest(string Name, bool IsActive, int SortOrder);

/// <summary>Admin: a new attestation wording version; it becomes the current one.</summary>
public record CreateAttestationWordingRequest(string Text);
