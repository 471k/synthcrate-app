using SynthCrate.Domain.Enums;

namespace SynthCrate.Domain.Entities;

/// <summary>
/// One creator's link to one social platform, with optional verification. The subject is always an Artist
/// (the studio subject went with the studio features). Only the soft-delete query filter applies: every handler
/// filters by (SubjectType, SubjectId) and checks that the caller owns the artist through OwnershipGuard.
/// </summary>
public class SocialAccountLink : AuditedEntity
{
    public SocialLinkSubjectType SubjectType { get; set; }
    public Guid SubjectId { get; set; }               // ArtistId
    public SocialPlatform Platform { get; set; }
    public string Handle { get; set; } = "";           // display handle, no leading '@'
    public bool IsVerified { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public SocialVerificationMethod? VerificationMethod { get; set; }

    // OAuth path only — null otherwise. Discarded immediately for Studio-subject rows
    // (no ongoing sync need — the OAuth handshake there is a one-time identity check);
    // kept + refreshed for Artist-subject rows via the periodic re-verification job.
    public string? ExternalUserId { get; set; }

    // Instagram only: the professional account ID, the second identifier Meta's deauthorize /
    // data-deletion callbacks may use (see InstagramConnection.InstagramAccountId). Cleared with
    // ExternalUserId.
    public string? AlternateExternalUserId { get; set; }
    public string? EncryptedToken { get; set; }
    public DateTime? TokenExpiresAt { get; set; }

    // Manual bio-code path only — null once verified or expired.
    public string? PendingVerificationCode { get; set; }
    public DateTime? PendingCodeExpiresAt { get; set; }
}
