namespace SynthCrate.Domain.Enums;

/// <summary>Who a NotificationLog row is addressed to. Stored as a string. The template's Client and ExternalContact
/// recipients went with the tattoo clients and manual reminders (P1).</summary>
public enum NotificationRecipientType
{
    // Dormant: a studio, written only by the dormant billing and referral code. RecipientId is the studio's Id.
    Studio,
    Artist,
    // A platform-level notice concerning a studio (not addressed to a specific admin user) —
    // RecipientId is the studio's own Id, mirroring the Studio case's semantics. See
    // SendStudioRegisteredNotificationCommand.
    Admin,

    // Risk-areas P5: the person who filed a content report. RecipientId is the report's Id (the reporter may be anonymous).
    Reporter,
}
