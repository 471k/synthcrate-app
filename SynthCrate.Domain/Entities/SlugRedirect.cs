namespace SynthCrate.Domain.Entities;

/// <summary>What a public slug names (risk-areas P6.1).</summary>
public enum SeoTargetType
{
    Track,
    Release,
    Creator,
}

/// <summary>
/// An old public slug that now 301-redirects to its target's current slug (risk-areas P6.1). Written whenever a slug
/// changes; one row per (type, old slug). Slugs never change on a title edit unless the owner asks.
/// </summary>
public class SlugRedirect
{
    private SlugRedirect() { }

    public SlugRedirect(SeoTargetType targetType, string oldSlug, Guid targetId, DateTime createdAt)
    {
        TargetType = targetType;
        OldSlug = oldSlug;
        TargetId = targetId;
        CreatedAt = createdAt;
    }

    public Guid Id { get; init; } = Guid.NewGuid();
    public SeoTargetType TargetType { get; private set; }
    public string OldSlug { get; private set; } = string.Empty;
    public Guid TargetId { get; private set; }
    public DateTime CreatedAt { get; private set; }
}
