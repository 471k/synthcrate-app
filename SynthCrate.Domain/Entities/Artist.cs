namespace SynthCrate.Domain.Entities;

public class Artist : AuditedEntity
{
    public Guid? UserId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Slug { get; private set; }
    public string? Bio { get; set; }
    public string? ProfileImageUrl { get; set; }

    /// <summary>False for seed/test records that should not appear in client-facing dropdowns.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>URL of the artist's profile photo. Null when not set — show initials fallback in the UI.</summary>
    public string? AvatarUrl { get; set; }

    public void SetSlug(string slug) => Slug = slug;

    public ICollection<PortfolioImage> Portfolio { get; set; } = [];
}
