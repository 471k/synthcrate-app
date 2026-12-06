import { Link } from "react-router-dom";
import { FEATURES } from "@/shared/config/features";
import { USER_MANUAL_HREF } from "@/shared/constants/help";

// Site-wide legal footer. Distinct from AuthShellFooter.tsx (which is a generic
// auth-card wrapper — "Already have an account? Sign in"). This one carries
// links to the policy pages and is rendered on every public route.
// Entity-level trader disclosure (NIPT) lives on the Privacy/Terms
// pages instead of here — deliberately removed from the site-wide footer.

// The Refund Policy describes the dormant Billing module's subscriptions, so its page is routed, and linked here, only
// while that switch is on (UX9, 2026-11-28).
const POLICY_LINKS: ReadonlyArray<{ to: string; label: string }> = [
  { to: "/privacy", label: "Privacy Policy" },
  { to: "/terms", label: "Terms of Service" },
  ...(FEATURES.billing ? [{ to: "/refund-policy", label: "Refund Policy" }] : []),
  { to: "/contact", label: "Contact" },
];

export function SiteFooter() {
  const currentYear: number = new Date().getFullYear();

  return (
    <footer
      className="border-t border-border/40 bg-background/95 px-4 py-6 text-center text-xs text-muted-foreground"
      aria-label="Site footer"
    >
      <nav
        aria-label="Help and policy links"
        className="mb-3 flex flex-wrap items-center justify-center gap-x-4 gap-y-1.5"
      >
        {/* DA5 (D48): Help first, on every public page, signed in or out. The manual is a static page outside the SPA
            (its "Everyone" guides need no account), so a plain link, not a router Link. */}
        <a
          href={USER_MANUAL_HREF}
          className="underline-offset-2 transition-colors hover:text-foreground hover:underline"
        >
          Help
        </a>
        {POLICY_LINKS.map((link) => (
          <Link
            key={link.to}
            to={link.to}
            className="underline-offset-2 transition-colors hover:text-foreground hover:underline"
          >
            {link.label}
          </Link>
        ))}
      </nav>
      <p className="leading-relaxed">© {currentYear} SynthCrate</p>
    </footer>
  );
}
