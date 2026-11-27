namespace SynthCrate.Domain.Entities;

/// <summary>
/// Base for rows with an id, timestamps and a soft-delete marker. Replaces the template's tenant base class, which also
/// carried a required, filtered studio key: SynthCrate has one global catalog, and access to an owned row is checked
/// by ownership (OwnershipGuard), never by a query filter. Dormant entities that still key on a studio declare their
/// own studio key (see the run report's "Studio-keyed code kept dormant" list).
/// </summary>
public abstract class AuditedEntity
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DeletedAt { get; set; }
}
