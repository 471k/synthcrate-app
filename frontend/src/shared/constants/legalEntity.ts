// Single source of truth for the platform's own legal-entity disclosure.
// Read by the Terms/Privacy page templates, and any future invoice/receipt template —
// never re-type the NIPT or address elsewhere.
//
// Who operates SynthCrate, and where, is not decided yet (Legal L0, jurisdiction). The template's operator
// details named a different business and were removed in the extraction (2026-11-25). While LEGAL_OPERATOR
// is null the Terms and Privacy pages say the details are pending.
//
// NOTE: frontend/index.html carries a literal copy of SITE_TAGLINE and
// SITE_META_DESCRIPTION in its static <title>/<meta> tags because a static HTML
// file cannot import a TS constant without a Vite templating plugin this repo
// does not have. If the two ever diverge, THIS FILE wins — update index.html to
// match, not the reverse.
export const LEGAL_OPERATOR: string | null = null;

/** How the legal pages name the operator: the decided identity, or a plain statement that it is pending. */
export function legalOperatorText(): string {
  return LEGAL_OPERATOR ?? "the operator named here before launch (pending legal review)";
}

// The one canonical public host. Every canonical link, sitemap URL and shared public link uses it. Defined
// in siteRoutes.ts (which Node scripts can import without aliases) from VITE_PUBLIC_URL; re-exported here.
export { SITE_URL } from "@/shared/seo/siteRoutes";

// Short brand line — used for <title> and og:title.
export const SITE_TAGLINE = "SynthCrate — charts and new music made with AI";

// Longer SEO copy — used for <meta name="description"> and og:description.
// Deliberately distinct from SITE_TAGLINE (search snippets want a benefit-led
// sentence, not the brand line).
export const SITE_META_DESCRIPTION =
  "Discover AI-generated music on SynthCrate: weekly charts, new tracks and genres, with how every track was made shown on its page.";
