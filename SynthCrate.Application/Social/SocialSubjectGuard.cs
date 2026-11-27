using SynthCrate.Application.Common.Guards;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Application.Social;

/// <summary>
/// Every social-link handler calls this before reading or writing a subject's links. SocialAccountLink carries no
/// query filter, so this is the only thing between a caller and someone else's links. The subject is always an
/// Artist (the studio subject went with the studios, P2), and the caller must own it (Artist.UserId) or be an
/// admin; anyone else gets 404 (OwnershipGuard). The template resolved the subject's studio here and relied on the
/// tenant filter on Artists; neither exists any more.
/// </summary>
public static class SocialSubjectGuard
{
    public static Task EnsureCanActAsync(
        IAppDbContext db,
        ICurrentUser user,
        SocialLinkSubjectType subjectType,
        Guid subjectId,
        CancellationToken ct) =>
        subjectType switch
        {
            SocialLinkSubjectType.Artist => OwnershipGuard.EnsureOwnsArtistAsync(db, subjectId, user, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(subjectType), subjectType, "Unknown social subject."),
        };
}
