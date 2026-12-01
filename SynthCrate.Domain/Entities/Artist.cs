using SynthCrate.Domain.Enums;

namespace SynthCrate.Domain.Entities;

/// <summary>
/// A creator profile (the risk-areas prompt's <c>CreatorProfile</c>; adapted in place rather than duplicated). Its
/// display name is <see cref="FirstName"/> and <see cref="LastName"/>. Suspension, the upload trust tier and the
/// detached state after account deletion change only through the methods below.
/// </summary>
public class Artist : AuditedEntity
{
    /// <summary>The owning account; null for seed rows and after the account is deleted (<see cref="DetachFromAccount"/>).</summary>
    public Guid? UserId { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Slug { get; private set; }
    /// <summary>Plain text, up to 2000 characters, line breaks kept as <c>\n</c> (D16 P2).</summary>
    public string? Bio { get; set; }

    /// <summary>
    /// The profile photo's public URL: the one profile-photo field (CP1, D16), read by the public payloads and SEO.
    /// Written only through the profile image upload (Application/Artists/Images).
    /// </summary>
    public string? ProfileImageUrl { get; set; }

    /// <summary>The header image's public URL, a wide 4:1 banner (CP2, D16). Same upload flow as the photo.</summary>
    public string? HeaderImageUrl { get; set; }

    /// <summary>False for seed/test records that should not appear in client-facing dropdowns.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Obsolete (CP1, D16): never written; <see cref="ProfileImageUrl"/> is the profile photo. Kept in the schema
    /// because <c>StoredObjectReferenceReader</c> still reads it; dropping the column is a later cleanup migration.
    /// </summary>
    public string? AvatarUrl { get; set; }

    /// <summary>Set while the creator is suspended: their work is not publicly visible and they cannot write.</summary>
    public DateTime? SuspendedAt { get; private set; }
    public string? SuspensionReason { get; private set; }

    public UploadTrustTier UploadTrustTier { get; private set; } = UploadTrustTier.New;

    /// <summary>When the owning account was deleted. The profile and its published work stay (instructions §7.4).</summary>
    public DateTime? AccountDeletedAt { get; private set; }

    public bool IsSuspended => SuspendedAt is not null;

    public void SetSlug(string slug) => Slug = slug;

    public void Suspend(string reason, DateTime now)
    {
        SuspendedAt ??= now;
        SuspensionReason = reason;
        UpdatedAt = now;
    }

    public void Unsuspend(DateTime now)
    {
        SuspendedAt = null;
        SuspensionReason = null;
        UpdatedAt = now;
    }

    public void SetUploadTrustTier(UploadTrustTier tier, DateTime now)
    {
        UploadTrustTier = tier;
        UpdatedAt = now;
    }

    /// <summary>
    /// The owning account was deleted: the profile no longer belongs to anyone (only an admin can edit it) and its
    /// private contact email is cleared. Status, suspension and soft delete are untouched, so published work stays
    /// exactly as visible as it was; the display name stays as published (F20).
    /// </summary>
    public void DetachFromAccount(DateTime now)
    {
        UserId = null;
        Email = string.Empty;
        AccountDeletedAt = now;
        UpdatedAt = now;
    }

}
