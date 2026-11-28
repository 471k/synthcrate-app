import { Bell, Disc3, ShieldAlert, UserRound } from "lucide-react";
import type { NavItem, NavSection } from "@/shared/types/navItem";

interface ArtistNavOptions {
  noticesHref:   string;
  profileHref:   string | null;
  /** Standalone artists get a Notifications link; owners already have the header bell. */
  notifications?: boolean;
  /** Only ArtistLayout's onboarding tour targets these links. */
  tourIds?: boolean;
}

/**
 * The artist (creator) menu. The template's Today, Schedule, Clients, Messages, Waitlist, Designs, Forms,
 * Deposit Rules and Earnings entries were tattoo-studio surfaces removed in the extraction (2026-11-25);
 * the creator's real menu arrives with the risk-areas run.
 */
export function buildArtistSections(opts: ArtistNavOptions): NavSection[] {
  const tour = (id: string): string | undefined => (opts.tourIds ? id : undefined);
  const icon = "h-4 w-4";

  const me: NavItem[] = [
    { label: "My Tracks", href: "/creator/tracks", icon: <Disc3 className={icon} />, tourId: tour("creator-tracks-nav") },
    // "My profile" since UX5 (2026-11-28; it was "My Portfolio"). The tour id keeps its old name so tours and tests
    // keep their hook: it is now a misnomer.
    ...(opts.profileHref
      ? [{ label: "My profile", href: opts.profileHref, icon: <UserRound className={icon} />, tourId: tour("creator-portfolio-nav") }]
      : []),
    { label: "Moderation notices", href: opts.noticesHref, icon: <ShieldAlert className={icon} />, tourId: tour("creator-moderation-nav") },
    ...(opts.notifications
      ? [{ label: "Notifications", href: "/notifications", icon: <Bell className={icon} /> }]
      : []),
  ];

  return [{ id: "me", entries: me }];
}
