using Microsoft.EntityFrameworkCore;
using SynthCrate.Application.Persistence;
using SynthCrate.Contracts.Responses.Public;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;

namespace SynthCrate.Application.Social;

/// <summary>
/// A creator's linked social accounts as the public pages show them: platform, handle, the Verified flag and a
/// server-built profile URL. Shared by the old public artist read and the creator page (UX3), so the two never drift.
/// </summary>
public static class PublicSocialLinks
{
    public static async Task<List<PublicSocialLinkResponse>> ForArtistAsync(IAppDbContext db, Guid artistId, CancellationToken ct)
    {
        // Approved: public portfolio query — see architecture.md AllowAnonymous Exceptions.
        List<SocialAccountLink> links = await db.SocialAccountLinks
            .Where(s => s.SubjectType == SocialLinkSubjectType.Artist && s.SubjectId == artistId)
            .OrderBy(s => s.Platform)
            .ToListAsync(ct);

        return links
            .Select(s => new PublicSocialLinkResponse(
                s.Platform.ToString(), s.Handle, s.IsVerified, SocialProfileUrlBuilder.Build(s.Platform, s.Handle)))
            .ToList();
    }
}
