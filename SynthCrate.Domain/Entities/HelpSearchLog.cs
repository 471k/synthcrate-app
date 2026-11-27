namespace SynthCrate.Domain.Entities;

public class HelpSearchLog : AuditedEntity
{
    public Guid UserId { get; private set; }
    public string Role { get; private set; } = string.Empty;
    public string Query { get; private set; } = string.Empty;
    public int ResultCount { get; private set; }

    private HelpSearchLog() { }

    public static HelpSearchLog Create(Guid userId, string role, string query, int resultCount) =>
        new()
        {
            UserId = userId,
            Role = role,
            Query = query.Trim().ToLowerInvariant(),
            ResultCount = resultCount,
        };
}
