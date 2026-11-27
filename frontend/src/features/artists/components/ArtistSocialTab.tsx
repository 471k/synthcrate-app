import { ExternalLink } from "lucide-react";
import { Alert } from "@/shared/components/ui/alert";
import { Button } from "@/shared/components/ui/button";
import { Skeleton } from "@/shared/components/ui/skeleton";
import { SocialLinkRows } from "@/features/social/components/SocialLinkRows";
import { useGetSocialLinksQuery } from "@/features/social/socialApi";
import { SITE_URL } from "@/shared/constants/legalEntity";

interface ArtistSocialTabProps {
  artistId: string;
  firstName: string;
  slug: string | null;
  /** Admin: may act on any creator's accounts. */
  canManage: boolean;
  /** The viewer is looking at their own artist profile. */
  isOwnProfile: boolean;
}

const OTHER_PLATFORMS = ["TikTok", "Facebook", "X", "YouTube"] as const;

/**
 * The artist profile's Social tab: one list of connection rows for the four verification-only platforms
 * (Instagram, which had its own photo-sync panel, was removed in the extraction, 2026-11-25) under a single loading / error / read-only
 * treatment — a row is always either actionable or explained, never a dead-end button. The artist
 * connects and verifies their own accounts (OAuth consent belongs to the account holder).
 */
export function ArtistSocialTab({ artistId, firstName, slug, canManage, isOwnProfile }: ArtistSocialTabProps) {
  const linksQuery = useGetSocialLinksQuery({ subjectType: "Artist", subjectId: artistId });

  // Who may connect / verify / edit / disconnect: an admin, or the creator on their own profile. Matches the
  // backend (CreatorAndAbove plus SocialSubjectGuard, which answers 404 to anyone else), so a button shown here
  // never fails for lack of permission.
  const canManageSocial = canManage || isOwnProfile;

  const possessive = isOwnProfile ? "your" : `${firstName}'s`;

  if (linksQuery.isLoading) {
    return (
      <div className="space-y-3" aria-busy="true" aria-label="Loading connected accounts">
        {Array.from({ length: 4 }).map((_, i) => <Skeleton key={i} className="h-[74px] w-full" />)}
      </div>
    );
  }

  if (linksQuery.isError) {
    return (
      <Alert variant="destructive" className="flex items-center justify-between gap-3">
        <span>We couldn't load {possessive} connected accounts.</span>
        <Button
          size="sm"
          variant="outline"
          onClick={() => void linksQuery.refetch()}
        >
          Try again
        </Button>
      </Alert>
    );
  }

  // The read-only branch is reached by a signed-in user looking at someone else's profile.
  const helper = canManageSocial
    ? isOwnProfile
      ? "Link your accounts so people can find you and see a Verified badge on your public profile."
      : `Link ${firstName}'s accounts so people can find them and see a Verified badge on their public profile.`
    : "Only this creator manages the connections on their profile.";

  const publicProfileUrl =
    isOwnProfile && slug
      ? `${SITE_URL}/artist/${slug}`
      : null;

  return (
    <section aria-labelledby="social-heading" className="space-y-3">
      <div className="space-y-1">
        <h2 id="social-heading" className="text-sm font-semibold">Connected accounts</h2>
        <p className="text-sm text-muted-foreground">{helper}</p>
      </div>

      <ul aria-label="Connected accounts" className="space-y-3">
        <SocialLinkRows
          subjectType="Artist"
          subjectId={artistId}
          platforms={OTHER_PLATFORMS}
          links={linksQuery.data ?? []}
          canManage={canManageSocial}
          isSelf={isOwnProfile}
        />
      </ul>

      {publicProfileUrl && (
        <a
          href={publicProfileUrl}
          target="_blank"
          rel="noopener noreferrer"
          className="inline-flex items-center gap-1 text-sm text-muted-foreground hover:text-foreground"
        >
          View public profile
          <ExternalLink className="h-3 w-3" aria-hidden="true" />
        </a>
      )}
    </section>
  );
}
