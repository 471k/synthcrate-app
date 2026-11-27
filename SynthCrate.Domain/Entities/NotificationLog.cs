using SynthCrate.Domain.Enums;

namespace SynthCrate.Domain.Entities;

public class NotificationLog : AuditedEntity
{
    public Guid? RecipientId { get; set; }
    public NotificationRecipientType RecipientType { get; set; }
    public NotificationChannel Channel { get; set; }
    public string? Subject { get; set; }
    public string Body { get; set; } = string.Empty;
    public DateTime? SentAt { get; set; }
    public bool IsSuccess { get; set; }
}
