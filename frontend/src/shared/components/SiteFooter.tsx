import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { useAppSelector } from "@/app/hooks";
import { CHART_TITLES, WEEKLY_CHARTS } from "@/features/plays/plays.types";
import { FEATURES } from "@/shared/config/features";
import { USER_MANUAL_HREF } from "@/shared/constants/help";
import { Wordmark } from "./Wordmark";

// The site-wide footer, on every public route: where to listen, how to publish, and Help with the policy pages (D64; it was
// one centred row of links before). Distinct from AuthShellFooter.tsx (a generic auth-card wrapper — "Already have an
// account? Sign in"). Entity-level trader disclosure (NIPT) lives on the Privacy/Terms pages instead of here —
// deliberately removed from the site-wide footer.

interface FooterLink { to: string; label: string }

const LISTEN_LINKS: readonly FooterLink[] = [
  { to: "/discover", label: "Discover" },
  ...WEEKLY_CHARTS.map((slug) => ({ to: `/charts/${slug}`, label: CHART_TITLES[slug] })),
  { to: "/search", label: "Search" },
];
const CREATE_LINKS: readonly FooterLink[] = [
  { to: "/creator-register", label: "Create a creator account" },
  { to: "/login", label: "Sign in" },
];
// The Refund Policy describes the dormant Billing module's subscriptions, so its page is routed, and linked here, only
// while that switch is on (UX9, 2026-11-28).
const POLICY_LINKS: readonly FooterLink[] = [
  { to: "/privacy", label: "Privacy Policy" },
  { to: "/terms", label: "Terms of Service" },
  ...(FEATURES.billing ? [{ to: "/refund-policy", label: "Refund Policy" }] : []),
  { to: "/contact", label: "Contact" },
];

/** At least 32 px tall, so neighbours in a column are easy to hit with a thumb. */
const LINK_CLASS =
  "inline-flex min-h-8 items-center rounded-sm underline-offset-2 transition-colors hover:text-foreground hover:underline focus-visible:outline-hidden focus-visible:ring-2 focus-visible:ring-ring";

/** One group of links under its title. `label` names the group where the title alone isn't its name. */
function FooterGroup({ id, title, label, links, first }: {
  id: string;
  title: string;
  label?: string;
  links: readonly FooterLink[];
  first?: ReactNode;
}) {
  return (
    <nav {...(label ? { "aria-label": label } : { "aria-labelledby": id })}>
      <p id={id} className="font-semibold text-foreground">{title}</p>
      <ul className="mt-1">
        {first && <li>{first}</li>}
        {links.map((link) => (
          <li key={link.to}><Link to={link.to} className={LINK_CLASS}>{link.label}</Link></li>
        ))}
      </ul>
    </nav>
  );
}

export function SiteFooter() {
  const currentYear: number = new Date().getFullYear();
  const signedIn = useAppSelector((s) => Boolean(s.auth.token));

  return (
    <footer aria-label="Site footer" className="surface-well relative text-sm text-muted-foreground">
      <div className="mx-auto grid w-full max-w-6xl grid-cols-2 gap-x-6 gap-y-8 px-4 py-10 page-md:grid-cols-[minmax(0,2fr)_repeat(3,minmax(0,1fr))]">
        <div className="space-y-2 max-page-md:col-span-2">
          <Wordmark className="text-lg text-foreground" />
          <p>© {currentYear} SynthCrate</p>
        </div>
        <FooterGroup id="footer-listen" title="Listen" links={LISTEN_LINKS} />
        {!signedIn && <FooterGroup id="footer-create" title="Create" links={CREATE_LINKS} />}
        {/* DA5 (D48): Help first, on every public page, signed in or out. The manual is a static page outside the SPA (its
            "Everyone" guides need no account), so a plain link, not a router Link. */}
        <FooterGroup id="footer-help" title="Help and policies" label="Help and policy links" links={POLICY_LINKS}
          first={<a href={USER_MANUAL_HREF} className={LINK_CLASS}>Help</a>} />
      </div>
    </footer>
  );
}
