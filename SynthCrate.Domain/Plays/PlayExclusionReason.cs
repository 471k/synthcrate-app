namespace SynthCrate.Domain.Plays;

/// <summary>
/// Why a play event does not count (P4.4). Every exclusion is recorded with one of these, so a dispute can be
/// answered. Created in P1 so moderation and plays share one vocabulary.
/// </summary>
public enum PlayExclusionReason
{
    BelowThreshold,
    ImplausibleTiming,
    TokenReplay,
    BotUserAgent,
    HeadlessClient,
    DuplicateWithinWindow,
    VelocityAccount,
    VelocityIpRange,
    VelocityDevice,
    SelfPlay,
    TrackNotVisible,
    AnonymousNotCounted,
    EmbedNotCounted,
}
