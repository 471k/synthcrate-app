import { Bell, Disc3, ImagePlus, ShieldAlert } from "lucide-react";
import type { NavItem, NavSection } from "@/shared/types/navItem";

interface ArtistNavOptions {
  reportsHref:   string;
  portfolioHref: string | null;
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
    ...(opts.portfolioHref
      ? [{ label: "My Portfolio", href: opts.portfolioHref, icon: <ImagePlus className={icon} />, tourId: tour("creator-portfolio-nav") }]
      : []),
    { label: "Conduct Reports", href: opts.reportsHref, icon: <ShieldAlert className={icon} />, tourId: tour("creator-conduct-reports-nav") },
    ...(opts.notifications
      ? [{ label: "Notifications", href: "/notifications", icon: <Bell className={icon} /> }]
      : []),
  ];

  return [{ id: "me", entries: me }];
}
