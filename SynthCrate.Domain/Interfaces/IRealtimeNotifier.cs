namespace SynthCrate.Domain.Interfaces;

public interface IRealtimeNotifier
{
    /// <summary>
    /// Dormant: sends to the "studio:{studioId}" group. Since P2 no client joins a studio group (the hubs' JoinStudio
    /// went with the tenant claim), so only the dormant billing and referral code calls this and it reaches nobody
    /// until monetization rekeys those modules to users.
    /// </summary>
    Task NotifyStudioAsync(Guid studioId, string eventName, object payload, CancellationToken ct = default);
    Task NotifyTicketAsync(Guid feedbackReportId, string eventName, object payload, CancellationToken ct = default);

    /// <summary>
    /// Broadcasts to every connected admin (platform-wide, not per-studio) — see
    /// NotificationHub's conditional auto-join into "platform:admin-notifications".
    /// </summary>
    Task NotifyAdminsAsync(string eventName, object payload, CancellationToken ct = default);

    /// <summary>
    /// Sends to one signed-in user's connections (the "user:{id}" group every NotificationHub connection joins).
    /// Payloads carry ids only (risk-areas P5: ModerationDecisionIssued, ModerationAppealDecided, ReportResolved).
    /// </summary>
    Task NotifyUserAsync(Guid userId, string eventName, object payload, CancellationToken ct = default);
}
