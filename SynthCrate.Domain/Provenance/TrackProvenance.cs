using SynthCrate.Domain.Exceptions;

namespace SynthCrate.Domain.Provenance;

/// <summary>
/// The provenance details a creator declares, validated before they reach the entity. Since provenance v2 (D31) the
/// creator declares five parts (<see cref="ProvenanceParts"/>), the generator plan and the download channel (AS3);
/// the v1 vocals mode and editing flags are derived from the parts.
/// </summary>
public record ProvenanceDetails(
    Guid GeneratorId,
    bool GeneratorIsOther,
    string GeneratorVersion,
    string? OtherGeneratorName,
    ProvenanceParts Parts,
    string GeneratorPlan,
    DownloadChannel DownloadChannel,
    string? DisclosureText);

/// <summary>
/// How a track was made, declared by its creator (risk-areas P2.1; per part since D31), 1:1 with the track. Required
/// before publishing (<see cref="Entities.Track.Publish"/>). Every save is also appended to
/// <see cref="TrackProvenanceHistory"/>, so re-attesting after a wording change never overwrites which text was
/// accepted before.
/// </summary>
public class TrackProvenance
{
    private TrackProvenance() { }

    public TrackProvenance(Guid trackId, DateTime now)
    {
        TrackId = trackId;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid TrackId { get; private set; }
    public Guid GeneratorId { get; private set; }
    public AiGenerator? Generator { get; private set; }
    public string GeneratorVersion { get; private set; } = string.Empty;
    public string? OtherGeneratorName { get; private set; }

    /// <summary>The plan the creator had on the generator (AS3); null on rows declared before D31.</summary>
    public string? GeneratorPlan { get; private set; }

    /// <summary>Where the creator downloaded the track (AS3); null on rows declared before D31.</summary>
    public DownloadChannel? DownloadChannel { get; private set; }

    public PartOrigin CompositionOrigin { get; private set; }
    public string? CompositionToolName { get; private set; }
    public PartOrigin LyricsOrigin { get; private set; }
    public string? LyricsToolName { get; private set; }
    public PartOrigin VocalsOrigin { get; private set; }
    public string? VocalsToolName { get; private set; }
    public PartOrigin InstrumentationOrigin { get; private set; }
    public string? InstrumentationToolName { get; private set; }
    public PartOrigin PostProductionOrigin { get; private set; }
    public string? PostProductionToolName { get; private set; }

    /// <summary>Derived from the Vocals part (PV3); stored so v1 readers and filters keep querying it.</summary>
    public VocalsMode VocalsMode { get; private set; }

    /// <summary>Derived from the PostProduction and Composition parts (PV3).</summary>
    public HumanEditing HumanEditing { get; private set; }

    public string? DisclosureText { get; private set; }
    public int AttestationVersion { get; private set; }
    public DateTime? AttestedAt { get; private set; }
    public Guid? AttestedByUserId { get; private set; }
    /// <summary>The AS1 label (PV4), set by every <see cref="Declare"/>; backfilled by the migration on older rows.</summary>
    public AiClassification? AiClassification { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    /// <summary>The five declared parts, read from their columns.</summary>
    public ProvenanceParts Parts => new(
        new PartDeclaration(CompositionOrigin, CompositionToolName),
        new PartDeclaration(LyricsOrigin, LyricsToolName),
        new PartDeclaration(VocalsOrigin, VocalsToolName),
        new PartDeclaration(InstrumentationOrigin, InstrumentationToolName),
        new PartDeclaration(PostProductionOrigin, PostProductionToolName));

    /// <summary>PD38: at least one part is AI-generated. Checked again at publish, for rows saved before the rule.</summary>
    public bool MeetsAiOnlyRule => ProvenanceRules.MeetsAiOnlyRule(Parts);

    /// <summary>
    /// Complete: a generator, its version and an attestation. <see cref="Declare"/> already refuses "Other" without
    /// the tool's name, so a declared row is always consistent on that point.
    /// </summary>
    public bool IsComplete =>
        GeneratorId != Guid.Empty
        && !string.IsNullOrWhiteSpace(GeneratorVersion)
        && AttestedAt is not null
        && AttestedByUserId is not null;

    /// <summary>
    /// Sets the declared details. "Other" needs the tool's name; any other generator drops it. The parts must meet
    /// <see cref="ProvenanceRules"/>; the v1 fields are derived from them.
    /// </summary>
    public void Declare(ProvenanceDetails details, DateTime now)
    {
        if (details.GeneratorId == Guid.Empty)
            throw new BusinessRuleViolationException("Choose the AI generator you used.");
        if (string.IsNullOrWhiteSpace(details.GeneratorVersion))
            throw new BusinessRuleViolationException("Enter the generator's version, or \"unknown\" if you don't know it.");
        string? otherName = details.OtherGeneratorName?.Trim();
        if (details.GeneratorIsOther && string.IsNullOrEmpty(otherName))
            throw new BusinessRuleViolationException("You chose \"Other\", so enter the name of the tool you used.");
        if (string.IsNullOrWhiteSpace(details.GeneratorPlan))
            throw new BusinessRuleViolationException(ProvenanceRules.GeneratorPlanRequiredMessage);
        if (!Enum.IsDefined(details.DownloadChannel))
            throw new BusinessRuleViolationException(ProvenanceRules.DownloadChannelRequiredMessage);
        ProvenanceParts parts = details.Parts.Normalized();
        IReadOnlyList<string> problems = ProvenanceRules.Problems(parts);
        if (problems.Count > 0) throw new BusinessRuleViolationException(problems[0]);

        GeneratorId = details.GeneratorId;
        GeneratorVersion = details.GeneratorVersion.Trim();
        OtherGeneratorName = details.GeneratorIsOther ? otherName : null;
        GeneratorPlan = details.GeneratorPlan.Trim();
        DownloadChannel = details.DownloadChannel;
        SetParts(parts);
        DisclosureText = string.IsNullOrWhiteSpace(details.DisclosureText) ? null : details.DisclosureText.Trim();
        UpdatedAt = now;
    }

    /// <summary>Records which attestation wording version was accepted, by whom and when.</summary>
    public void Attest(int version, Guid userId, DateTime now)
    {
        if (userId == Guid.Empty) throw new BusinessRuleViolationException("An attestation needs the person accepting it.");
        AttestationVersion = version;
        AttestedByUserId = userId;
        AttestedAt = now;
        UpdatedAt = now;
    }

    public TrackProvenanceHistory Snapshot(DateTime now) => new(this, now);

    private void SetParts(ProvenanceParts parts)
    {
        (CompositionOrigin, CompositionToolName) = (parts.Composition.Origin, parts.Composition.ToolName);
        (LyricsOrigin, LyricsToolName) = (parts.Lyrics.Origin, parts.Lyrics.ToolName);
        (VocalsOrigin, VocalsToolName) = (parts.Vocals.Origin, parts.Vocals.ToolName);
        (InstrumentationOrigin, InstrumentationToolName) = (parts.Instrumentation.Origin, parts.Instrumentation.ToolName);
        (PostProductionOrigin, PostProductionToolName) = (parts.PostProduction.Origin, parts.PostProduction.ToolName);
        VocalsMode = parts.DerivedVocalsMode;
        HumanEditing = parts.DerivedHumanEditing;
        AiClassification = ProvenanceClassification.Classify(parts);
    }
}

/// <summary>An append-only copy of a track's provenance, written on every save (risk-areas P2.2).</summary>
public class TrackProvenanceHistory
{
    private TrackProvenanceHistory() { }

    internal TrackProvenanceHistory(TrackProvenance p, DateTime now)
    {
        TrackId = p.TrackId;
        GeneratorId = p.GeneratorId;
        GeneratorVersion = p.GeneratorVersion;
        OtherGeneratorName = p.OtherGeneratorName;
        GeneratorPlan = p.GeneratorPlan;
        DownloadChannel = p.DownloadChannel;
        CompositionOrigin = p.CompositionOrigin;
        CompositionToolName = p.CompositionToolName;
        LyricsOrigin = p.LyricsOrigin;
        LyricsToolName = p.LyricsToolName;
        VocalsOrigin = p.VocalsOrigin;
        VocalsToolName = p.VocalsToolName;
        InstrumentationOrigin = p.InstrumentationOrigin;
        InstrumentationToolName = p.InstrumentationToolName;
        PostProductionOrigin = p.PostProductionOrigin;
        PostProductionToolName = p.PostProductionToolName;
        VocalsMode = p.VocalsMode;
        HumanEditing = p.HumanEditing;
        DisclosureText = p.DisclosureText;
        AttestationVersion = p.AttestationVersion;
        AttestedAt = p.AttestedAt;
        AttestedByUserId = p.AttestedByUserId;
        RecordedAt = now;
    }

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid TrackId { get; private set; }
    public Guid GeneratorId { get; private set; }
    public string GeneratorVersion { get; private set; } = string.Empty;
    public string? OtherGeneratorName { get; private set; }
    public string? GeneratorPlan { get; private set; }
    public DownloadChannel? DownloadChannel { get; private set; }
    public PartOrigin CompositionOrigin { get; private set; }
    public string? CompositionToolName { get; private set; }
    public PartOrigin LyricsOrigin { get; private set; }
    public string? LyricsToolName { get; private set; }
    public PartOrigin VocalsOrigin { get; private set; }
    public string? VocalsToolName { get; private set; }
    public PartOrigin InstrumentationOrigin { get; private set; }
    public string? InstrumentationToolName { get; private set; }
    public PartOrigin PostProductionOrigin { get; private set; }
    public string? PostProductionToolName { get; private set; }
    public VocalsMode VocalsMode { get; private set; }
    public HumanEditing HumanEditing { get; private set; }
    public string? DisclosureText { get; private set; }
    public int AttestationVersion { get; private set; }
    public DateTime? AttestedAt { get; private set; }
    public Guid? AttestedByUserId { get; private set; }
    public DateTime RecordedAt { get; private set; }
}
