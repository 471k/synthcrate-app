# Public copy: placeholders and tattoo-era text to replace (2026-11-28)

**Owner of the words:** Marketing (product copy) and Legal (policy pages). **Owner of this list:** Engineering
Consultation. Decision **UX8** (Decisions Log, 2026-11-28): engineering ships neutral, accurate placeholders and keeps
them here so they can be replaced in one pass. Nothing in this file is final copy.

**How to use it.** Replace the text, then tell an implementation session which rows changed; each row names the file
that holds the string. A row is "shipped" once the run that introduces it is merged (the run is named in the row).

## 1. Placeholders engineering will ship

| # | Where it shows | Placeholder text | File | Run |
|---|---|---|---|---|
| 1 | Browser tab title, search result title, social share title (whole site) | SynthCrate — charts and new music made with AI | `frontend/src/shared/constants/legalEntity.ts` `SITE_TAGLINE`, plus the literal copies in `frontend/index.html` (`<title>`, `og:title`, `twitter:title`) | UX1–UX3, P2 |
| 2 | Search result snippet, social share description (whole site) | Discover AI-generated music on SynthCrate: weekly charts, new tracks and genres, with how every track was made shown on its page. | `legalEntity.ts` `SITE_META_DESCRIPTION`, plus `index.html` (`description`, `og:description`, `twitter:description`) | UX1–UX3, P2 |
| 3 | Home page intro under the logo | New music made with AI, charted every week. Every track shows how it was made. | `frontend/src/features/public/components/HomePage.tsx` | UX1–UX3, P2 |
| 4 | Home page, catalog empty | Heading "No music yet", body "New tracks appear here as creators publish them.", link "Upload your music" | `HomePage.tsx` | UX1–UX3, P2 |
| 5 | Home page section headings and links | "Top 10 this week" / "View the Top 100"; "Hype 10" / "View Hype"; "Staff picks" / "View all staff picks"; "New tracks"; "Genres" | `HomePage.tsx` | UX1–UX3, P2 |
| 6 | Header button for signed-out visitors | For creators | `frontend/src/features/public/components/PublicPageHeader.tsx` | UX1–UX3, P2 |
| 7 | Creator page, no tracks | Heading "No tracks yet", body "{name} hasn't published any tracks yet." | `frontend/src/features/public/components/PublicCreatorPage.tsx` | UX1–UX3, P3 |
| 8 | Creator page, not found | Heading "Creator not found", body "The page may have moved, or the creator's profile isn't public." | `PublicCreatorPage.tsx` | UX1–UX3, P3 |
| 9 | Discover intro | Every track on SynthCrate, newest first. Filter by genre, by the AI that made it, or by its vocals. | `frontend/src/features/public/components/DiscoverPage.tsx` | browse run, P2 |
| 10 | Discover search snippet | Browse every track on SynthCrate: filter by genre, AI generator or vocals. | `frontend/src/shared/seo/siteRoutes.ts` `ROUTE_META["/discover"]` | browse run, P2 |
| 11 | Discover empty and no-match states | "No tracks yet" / "New tracks appear here as creators publish them."; "No tracks match these filters"; "That filter doesn't exist" | `DiscoverPage.tsx` | browse run, P2 |
| 12 | Listener tour, first step | Browse every track here, newest first, and filter by genre, the AI that made it, or vocals. | `frontend/src/features/help/tours/listenerTour.ts` | browse run, P2 |
| 13 | Creator tour, first step | Your public profile and your linked social accounts live here. | `frontend/src/features/help/tours/creatorTour.ts` | browse run, P3 |
| 14 | Help articles and user manual sections `catalog-home`, `creator-page`, `discover-browse` | Plain functional wording, specified in the two prompts | `frontend/src/features/help/helpContent.ts`, `frontend/public/user-manual/index.html` | both runs |
| 15 | Sign-in page line under the logo | Charts and new music made with AI. | `frontend/src/features/auth/components/LoginPage.tsx` | tattoo-remnant run, P2 |
| 16 | Listener sign-up heading line and card description | "Create a free listener account." / "Your plays count toward the charts while you're signed in." | `ClientRegisterPage.tsx` | tattoo-remnant run, P2 |
| 17 | 404 page second button | Browse music | `NotFoundPage.tsx` | tattoo-remnant run, P2 |
| 18 | Read-only and plan-limit banners and API fallbacks | "Changes can't be saved right now. Please try again later."; "This account has reached a plan limit."; "This account is in read-only mode."; "This account's plan limit was reached." | `ReadOnlyBanner.tsx`, `PlanLimitBanner.tsx`, `shared/api/baseQuery.ts` | tattoo-remnant run, P2 |
| 19 | Installed-app description | Same text as row 2 | `frontend/public/manifest.json` | tattoo-remnant run, P2 |
| 20 | Social-share image | "SynthCrate" / "Charts and new music made with AI" / "Weekly charts · New tracks · How every track was made" | `frontend/public/og-image.png` via `frontend/scripts/generate-og-image.mjs` | tattoo-remnant run, P3 |
| 21 | App icons and favicon | Bodoni "S" monogram, green on charcoal (D63) | `frontend/public/icons/*`, `favicon.svg`, `scripts/generate-app-icons.mjs` | tattoo-remnant run, P3 |
| 22 | Creator menu item and Help steps that name it | My profile (was "My Portfolio") | `frontend/src/layouts/artistNavSections.tsx`, `helpContent.ts`, `user-manual/index.html` | browse run, P3 |
| 23 | Help and FAQ sentences rewritten when saving, reviews and the portfolio went | Listener sign-up: "A listener account makes your plays count toward the charts."; creator sign-up: "A creator account comes with a public profile and lets you upload and publish tracks."; FAQ "What is SynthCrate?", "Do I need an account?", "Listener or creator?" answers; manual intro and role list | `helpContent.ts`, `user-manual/index.html` | browse run, P3 |
| 24 | Admin Plans and Help insights labels | "N subscriber(s)" (title, aria-label "N subscriber(s) on {plan}", delete warning); "Create your first plan."; "What users searched for in the in-app Help menu…" | `PlanManagementPage.tsx`, `HelpInsightsPage.tsx` | tattoo-remnant run, P2 |
| 25 | Legal pages, emptied sections (Legal's, not Marketing's) | Privacy §1 and §2: "[Pending legal review.]"; Terms §1: "[Pending legal review: a description of the SynthCrate music catalog service.]" | `PrivacyPolicyPage.tsx`, `TermsOfServicePage.tsx` | tattoo-remnant run, P4 |
| 26 | Home page title (replaces the wordmark and the line under it) | New music made with AI, charted every week. | `frontend/src/features/public/components/HomePage.tsx` | D64 |
| 27 | Home page, the featured track | "No. 1 this week", "Staff pick", "New"; button "Open track" | `HomePage.tsx` | D64 |
| 28 | Home page section titles | "How it was made" (link "What the five parts are"), "Upload your music" | `HomePage.tsx` | D64 |
| 29 | Home page, the upload box | "Say how each part was made, choose a genre and publish. Your track then shows its five lines wherever it is listed."; button "Create a creator account" | `HomePage.tsx` | D64 |
| 30 | Footer groups | "Listen", "Create", "Help and policies" | `frontend/src/shared/components/SiteFooter.tsx` | D64 |
| 31 | Track page fact names | "Release", "Genre", "Released", "Length" | `frontend/src/features/tracks/components/PublicTrackPage.tsx` | D64 |
| 32 | Email: password changed | Subject "Your SynthCrate password was changed"; heading "Your password was changed" | `AccountNotices.cs`, `SynthCrate.Infrastructure/Services/MailKit/EmailRenderer.cs` | D68 |
| 33 | Email: account taken over by a first Google or Apple sign-in | Subject "Your SynthCrate account is now yours alone"; heading "Your account is now yours alone" | the same files | D68 |
| 34 | Email: Google or Apple added | Subject "Google was added to your SynthCrate account"; heading "Google was added to your account" (or Apple) | the same files | D68 |
| 35 | Email: too many wrong passwords | Subject "Too many wrong passwords for your SynthCrate account"; heading "Too many wrong passwords" | the same files | D68 |
| 36 | Email: confirm your address | New sentence: "This link works for 1 hour. If you did not create an account, you can ignore this email." | `SynthCrate.Infrastructure/Services/MailKit/EmailRenderer.cs` | D68 |
| 37 | Notice for an unconfirmed email | "Confirm your email to upload and publish."; button "Send the link again" | `frontend/src/features/account/useEmailUnconfirmed.ts`, `components/ConfirmEmailNotice.tsx`, `components/SendConfirmationLink.tsx` | D68 |
| 38 | Sign-in page: no account yet | "There is no SynthCrate account for {address} yet. Create a listener account?"; buttons "Create account", "Cancel" | `frontend/src/features/auth/components/CreateAccountQuestion.tsx` | D68 |
| 39 | Sign-in page: too many tries | "Too many wrong tries. Wait {minutes} minutes, or reset your password." | `LoginPage.tsx` | D68 |
| 40 | Account page: Your devices | Card title "Your devices"; "This device"; buttons "Sign out", "Sign out everywhere else" | `frontend/src/features/account/components/YourDevicesCard.tsx` | D68 |

Help text (row 14) is product documentation, not marketing copy. It can stay functional; Marketing may still edit tone.

## 2. Tattoo-era pages (verified in source on 2026-11-28; handled by the tattoo-remnant run)

These pages describe the old tattoo-studio product: booking, deposits, consent forms, studios. **Decided (UX9,
2026-11-28):** the tattoo-remnant run unpublishes `/features` and `/faq` (301 to `/`, out of the sitemap), routes
`/pricing` and `/refund-policy` only when billing is switched on, and strips tattoo-specific statements from the privacy
policy and terms, marking emptied sections "[Pending legal review]". **Marketing:** new features/FAQ pages are yours to
write when wanted. **Legal:** the privacy policy and terms need real text for the music catalog; the run report lists
every removed sentence. Spec: `overnight-prompt-tattoo-remnant-removal-2026-11-28.md`.

| Page | What was wrong (examples) | File | Owner | What happened (tattoo-remnant run, 2026-11-28) |
|---|---|---|---|---|
| `/features` | "Online booking & deposits", "Digital consent forms", design approvals, client tattoo history, "Studio & artist pages … portfolio, reviews and a booking link" | `FeaturesPage.tsx` | Marketing | **Deleted**; `/features` → 301 `/` (nginx) and SPA redirect; out of the sitemap |
| `/faq` | "SynthCrate is booking and studio-management software for tattoo studios…", commission on bookings, deposits, consent forms, "Register your studio" | `FaqPage.tsx` | Marketing | **Deleted**; `/faq` → 301 `/`; out of the sitemap |
| Marketing CTA row (on marketing pages) | "Register your studio" | `MarketingCtaRow.tsx` | Marketing | Kept unchanged: only `/pricing` renders it, and `/pricing` is routed only with Billing on |
| 404 page | "Discover studios" link label | `NotFoundPage.tsx` | Marketing | Now "Browse music" (row 17) |
| `/pricing` | Not checked line by line; it renders plan data from the dormant billing module. Review before promoting the page | `PricingPage.tsx` | Marketing (Finance for prices) | Routed, prerendered and in the sitemap only with Billing on; copy unchanged (still studio wording) until monetization is designed |
| `/privacy` | Mentions "uploaded designs and portfolio images, and signed consent records", photos on "the artist's public portfolio" | `PrivacyPolicyPage.tsx` | **Legal** | Tattoo statements removed, §1–2 "[Pending legal review.]"; removed text verbatim in `run-report-tattoo-remnant-removal-2026-11-28.md`, "For Legal" |
| `/terms` | Written for the tattoo SaaS | `TermsOfServicePage.tsx` | **Legal** | §1 pending marker, "Bookings, deposits and payments" removed, renumbered; "For Legal" lists it |
| `/refund-policy` | Written for the tattoo SaaS (deposits, bookings) | `RefundPolicyPage.tsx` | **Legal** | Routed and linked only with Billing on; text unchanged |

## 3. Brand

The header's tattoo-pen icon is replaced by a plain "S" monogram placeholder in the browse run (UX6). The social-share
image (still "TattooOS … tattoo shops") and the "T" app icons are replaced by placeholders in the tattoo-remnant run
(UX9, rows 20–21). A real logo and any change to the wordmark are a design task, outside this list.
