namespace SynthCrate.Domain.Entities;

public class PromoCode : AuditedEntity
{
    /// <summary>Dormant studio key (2.1 item 7): no tenant filter; monetization rekeys it.</summary>
    public Guid StudioId { get; set; }
    public string Code { get; set; } = string.Empty;
    public decimal? AmountFixed { get; set; }
    public decimal? AmountPercent { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public int? MaxRedemptions { get; set; }
    public int RedemptionCount { get; set; }
    public bool IsActive { get; set; }
}
