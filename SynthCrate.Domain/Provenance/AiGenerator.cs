using SynthCrate.Domain.Exceptions;

namespace SynthCrate.Domain.Provenance;

/// <summary>
/// An AI music generator a creator can name in a track's provenance (risk-areas P2.1). The list is data an admin
/// maintains; <see cref="OtherSlug"/> is the catch-all whose provenance must also name the tool.
/// </summary>
public class AiGenerator
{
    public const string OtherSlug = "other";

    private AiGenerator() { }

    public AiGenerator(string name, string slug, int sortOrder, bool isActive = true)
    {
        Name = name;
        Slug = slug;
        SortOrder = sortOrder;
        IsActive = isActive;
    }

    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public int SortOrder { get; private set; }

    public bool IsOther => Slug == OtherSlug;

    /// <summary>Renames, reorders or (de)activates. The slug never changes, so the "Other" rule keeps working.</summary>
    public void Update(string name, bool isActive, int sortOrder)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new BusinessRuleViolationException("A generator needs a name.");
        Name = name.Trim();
        IsActive = isActive;
        SortOrder = sortOrder;
    }
}
