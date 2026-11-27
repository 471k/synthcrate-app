using SynthCrate.Domain.Exceptions;

namespace SynthCrate.Domain.Provenance;

/// <summary>The provenance details a creator declares, validated before they reach the entity.</summary>
public record ProvenanceDetails(
    Guid GeneratorId,
    bool GeneratorIsOther,
    string GeneratorVersion,
    string? OtherGeneratorName,
    VocalsMode VocalsMode,
    HumanEditing HumanEditing,
    string? DisclosureText);

/// <summary>
/// How a track was made, declared by its creator (risk-areas P2.1), 1:1 with the track. Required before publishing
/// (<see cref="Entities.Track.Publish"/>). Every save is also appended to <see cref="TrackProvenanceHistory"/>, so
/// re-attesting after a wording change never overwrites which text was accepted before.
/// <see cref="AiClassification"/> is never computed in this run (F15).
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
    public VocalsMode VocalsMode { get; private set; }
    public HumanEditing HumanEditing { get; private set; }
    public string? DisclosureText { get; private set; }
    public int AttestationVersion { get; private set; }
    public DateTime? AttestedAt { get; private set; }
    public Guid? AttestedByUserId { get; private set; }
    public AiClassification? AiClassification { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    /// <summary>
    /// Complete: a generator, its version and an attestation. <see cref="Declare"/> already refuses "Other" without
    /// the tool's name, so a declared row is always consistent on that point.
    /// </summary>
    public bool IsComplete =>
        GeneratorId != Guid.Empty
        && !string.IsNullOrWhiteSpace(GeneratorVersion)
        && AttestedAt is not null
        && AttestedByUserId is not null;

    /// <summary>Sets the declared details. "Other" needs the tool's name; any other generator drops it.</summary>
    public void Declare(ProvenanceDetails details, DateTime now)
    {
        if (details.GeneratorId == Guid.Empty)
            throw new BusinessRuleViolationException("Choose the AI generator you used.");
        if (string.IsNullOrWhiteSpace(details.GeneratorVersion))
            throw new BusinessRuleViolationException("Enter the generator's version, or \"unknown\" if you don't know it.");
        string? otherName = details.OtherGeneratorName?.Trim();
        if (details.GeneratorIsOther && string.IsNullOrEmpty(otherName))
            throw new BusinessRuleViolationException("You chose \"Other\", so enter the name of the tool you used.");

        GeneratorId = details.GeneratorId;
        GeneratorVersion = details.GeneratorVersion.Trim();
        OtherGeneratorName = details.GeneratorIsOther ? otherName : null;
        VocalsMode = details.VocalsMode;
        HumanEditing = details.HumanEditing;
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
    public VocalsMode VocalsMode { get; private set; }
    public HumanEditing HumanEditing { get; private set; }
    public string? DisclosureText { get; private set; }
    public int AttestationVersion { get; private set; }
    public DateTime? AttestedAt { get; private set; }
    public Guid? AttestedByUserId { get; private set; }
    public DateTime RecordedAt { get; private set; }
}
