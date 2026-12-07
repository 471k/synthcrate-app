using System.Text.Json;
using SynthCrate.Application.Account.Commands;
using SynthCrate.Application.Artists.Images;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Application.Billing.Commands;
using SynthCrate.Application.Catalog.Commands;
using SynthCrate.Application.Catalog.Covers;
using SynthCrate.Application.Catalog.Delete;
using SynthCrate.Application.Catalog.Genres;
using SynthCrate.Application.Feedback.Commands;
using SynthCrate.Application.Plans.Commands;
using SynthCrate.Application.Platform.Commands;
using SynthCrate.Application.Social.Commands;

namespace SynthCrate.Application.Common;

/// <summary>
/// Builds the PII-scrubbed Metadata JSON for an audited command. Whitelists fields per
/// concrete command type — deliberately does NOT serialize the command wholesale, since
/// that is exactly how a name/email/note field could leak into the audit log by accident.
/// Only IDs, enum values, and structural before/after values belong here (CLAUDE.md rule #3).
/// </summary>
public static class AuditMetadataBuilder
{
    public static string Build(object command) => Serialize(command switch
    {
        ExtendTrialCommand c => new Dictionary<string, object?>
        {
            ["additionalDays"] = c.Request.AdditionalDays,
        },
        ActivateSubscriptionManuallyCommand c => new Dictionary<string, object?>
        {
            ["planId"] = c.PlanId,
        },
        // Yearly-cancellation-refund amounts/counts only — never names, never card data (rule #3).
        CancelSubscriptionCommand c => new Dictionary<string, object?>
        {
            ["rule"] = c.ComputedRule,
            ["amount"] = c.ComputedRefundAmount,
            ["monthsUsed"] = c.ComputedMonthsUsed,
            ["reason"] = c.OverrideReason,
        },
        CancelMySubscriptionCommand c => new Dictionary<string, object?>
        {
            ["amount"] = c.ComputedRefundAmount,
            ["monthsUsed"] = c.ComputedMonthsUsed,
        },
        // Backfill run counts only — no studio ids, no amounts (rule #3).
        BackfillSubscriptionBilledAmountsCommand c => new Dictionary<string, object?>
        {
            ["cardBilledUpdated"] = c.CardBilledUpdated,
            ["cardBilledSkipped"] = c.CardBilledSkipped,
            ["cashBilledSnapshotted"] = c.CashBilledSnapshotted,
        },
        BackfillRevenueLedgerCommand c => new Dictionary<string, object?>
        {
            ["created"] = c.Created,
            ["skippedAlreadyInLedger"] = c.SkippedAlreadyInLedger,
            ["skippedNotBilling"] = c.SkippedNotBilling,
        },
        UpdatePlanCommand c => new Dictionary<string, object?>
        {
            // Plan name is a studio-facing product label, not PII.
            ["planName"] = c.Request.Name,
        },
        CreatePlanCommand c => new Dictionary<string, object?> { ["planName"] = c.Request.Name },
        DeletePlanCommand c => new Dictionary<string, object?> { ["planName"] = c.DeletedPlanName },
        // Never the code itself: a live single-use code is worth a free month to whoever reads it.
        AdminGenerateReferralCodeCommand c => new Dictionary<string, object?>
        {
            ["expiresAt"] = c.ExpiresAt,
            ["deactivatedCount"] = c.DeactivatedCount,
        },
        // Status and the FACT of a note change only. The note's text never goes here (see the command).
        UpdateFeedbackStatusCommand c => new Dictionary<string, object?>
        {
            ["status"] = c.Request.Status,
            ["adminNoteChanged"] = c.AdminNoteChanged,
        },
        // Social link changes: the platform only. The handle is a person's public identity and never
        // goes in the audit log, nor does any verification code.
        UpdateSocialHandleCommand c => new Dictionary<string, object?> { ["platform"] = c.Platform.ToString() },
        RequestSocialVerificationCodeCommand c => new Dictionary<string, object?> { ["platform"] = c.Platform.ToString() },
        VerifySocialBioCodeCommand c => new Dictionary<string, object?> { ["platform"] = c.Platform.ToString() },
        DisconnectSocialAccountCommand c => new Dictionary<string, object?> { ["platform"] = c.Platform.ToString() },
        // Profile images (D16 CP8): the kind only. Never the URL, the key or the upload id.
        CompleteProfileImageUploadCommand c => new Dictionary<string, object?> { ["kind"] = c.Kind.ToString() },
        RemoveProfileImageCommand c => new Dictionary<string, object?>
        {
            ["kind"] = c.Kind.ToString(),
            ["hadImage"] = c.HadImage,
        },
        // The delete flow (D19 DL8): the previous status, and for a release how many tracks went with it.
        DeleteTrackCommand c => new Dictionary<string, object?> { ["previousStatus"] = c.PreviousStatus },
        DeleteReleaseCommand c => new Dictionary<string, object?> { ["previousStatus"] = c.PreviousStatus, ["trackCount"] = c.TrackCount },
        RestoreDeletedTrackCommand c => new Dictionary<string, object?> { ["status"] = c.RestoredStatus },
        RestoreDeletedReleaseCommand c => new Dictionary<string, object?> { ["status"] = c.RestoredStatus, ["trackCount"] = c.TrackCount },
        // Release covers (D18 CV8): whether there was a cover before. Never the key, the URL or the upload id.
        CompleteReleaseCoverUploadCommand c => new Dictionary<string, object?> { ["hadCover"] = c.HadCover },
        RemoveReleaseCoverCommand c => new Dictionary<string, object?> { ["hadCover"] = c.HadCover },
        // Genres (D50 GS9): the slug and the family of a new one; for a change, whether the name changed and the
        // active flag. The slug identifies the genre and never changes, so the name is not repeated here.
        CreateGenreCommand c => new Dictionary<string, object?> { ["slug"] = c.NewSlug, ["parentGenreId"] = c.Request.ParentGenreId },
        UpdateGenreCommand c => new Dictionary<string, object?> { ["renamed"] = c.Renamed, ["isActive"] = c.Request.IsActive },
        // A track edit (D50 GS9): the genre and sub-genre ids before and after. Never the title.
        UpdateTrackCommand c => new Dictionary<string, object?>
        {
            ["genreId"] = c.Request.GenreId,
            ["subGenreId"] = c.Request.SubGenreId,
            ["previousGenreId"] = c.PreviousGenreId,
            ["previousSubGenreId"] = c.PreviousSubGenreId,
            ["genreChanged"] = c.GenreChanged,
        },
        // Account actions (D51 AS9): how the person confirmed it was them (password, google, email-link). Never the
        // password, the ID token, the link token, a nonce or an email address.
        DeleteMyAccountCommand c => new Dictionary<string, object?> { ["method"] = c.Method },
        RequestChangeEmailCommand c => new Dictionary<string, object?> { ["method"] = c.Method },
        SetPasswordCommand c => new Dictionary<string, object?> { ["method"] = c.Method },
        _ => new Dictionary<string, object?>(),
    });

    private static string Serialize(Dictionary<string, object?> data) => JsonSerializer.Serialize(data);
}
