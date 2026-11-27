namespace SynthCrate.Domain.Constants;

/// <summary>
/// Stable, human-readable audit action identifiers — never the raw C# command type
/// name, which is an implementation detail that could be renamed/refactored.
/// </summary>
public static class AuditActions
{
    public const string StudioSuspended = "Studio.Suspended";
    public const string StudioTrialExtended = "Studio.TrialExtended";
    public const string SubscriptionCancelledByAdmin = "Subscription.CancelledByAdmin";
    public const string SubscriptionCancelledByOwner = "Subscription.CancelledByOwner";
    public const string SubscriptionActivatedManually = "Subscription.ActivatedManually";
    public const string SubscriptionDunningExclusionChanged = "Subscription.DunningExclusionChanged";

    /// <summary>Platform-wide bulk writes triggered by an admin (target: TargetType Platform, empty
    /// TargetId). Metadata carries counts only. Deliberately NOT under "Subscription." with
    /// TargetType Subscription — MrrInputLoader reads cancellation/suspension timestamps out of this
    /// table by action + target type, and a backfill must never be mistaken for one.</summary>
    public const string SubscriptionBilledAmountsBackfilled = "Platform.BilledAmountsBackfilled";
    public const string RevenueLedgerBackfilled = "Platform.RevenueLedgerBackfilled";
    public const string PlanCreated = "Plan.Created";
    public const string PlanUpdated = "Plan.Updated";
    /// <summary>Metadata carries the deleted plan's name, since the row is gone afterwards.</summary>
    public const string PlanDeleted = "Plan.Deleted";
    public const string ReferralCodeDeactivated = "ReferralCode.Deactivated";
    public const string ReferralCodeReactivated = "ReferralCode.Reactivated";
    public const string ReferralCodeDeleted = "ReferralCode.Deleted";
    /// <summary>An admin generated a code for a studio (which also deactivates its active codes). Never the code itself.</summary>
    public const string ReferralCodeGeneratedByAdmin = "ReferralCode.GeneratedByAdmin";

    /// <summary>An admin changed a feedback report's status or internal note. Metadata says WHETHER the
    /// note changed, never its text: that note is the field behind the AdminNote leak (#371), and its words
    /// must not be copied into a second, longer-lived place.</summary>
    public const string FeedbackStatusUpdated = "Feedback.StatusUpdated";
    public const string ConductReportStatusUpdated = "ConductReport.StatusUpdated";

    public const string PokAccountConnected = "Studio.PokAccountConnected";

    /// <summary>One-time creation of the platform's first admin account by AdminBootstrapper,
    /// never a MediatR command — see AdminBootstrapper.RunAsync.</summary>
    public const string AdminAccountBootstrapped = "Admin.AccountBootstrapped";


    /// <summary>Social/Instagram link changes on an artist or studio. Metadata carries only the
    /// platform — never the handle (PII). Verification is "Attempted" because the audit pipeline
    /// logs any non-throwing run, including a bio-code check that didn't find the code.</summary>
    public const string SocialHandleUpdated = "SocialLink.HandleUpdated";
    public const string SocialVerificationRequested = "SocialLink.VerificationRequested";
    public const string SocialVerificationAttempted = "SocialLink.VerificationAttempted";
    public const string SocialDisconnected = "SocialLink.Disconnected";
    public const string SocialConnectedViaOAuth = "SocialLink.ConnectedViaOAuth";
}

/// <summary>Entity kind the audited action targets — paired with AuditLogEntry.TargetId.</summary>
public static class AuditTargetTypes
{
    public const string Studio = "Studio";
    public const string Subscription = "Subscription";
    public const string Plan = "Plan";
    public const string ReferralCode = "ReferralCode";
    public const string ConductReport = "ConductReport";
    public const string User = "User";
    public const string Artist = "Artist";
    public const string FeedbackReport = "FeedbackReport";

    /// <summary>Actions with no single studio/entity target — TargetId is Guid.Empty.</summary>
    public const string Platform = "Platform";
}
